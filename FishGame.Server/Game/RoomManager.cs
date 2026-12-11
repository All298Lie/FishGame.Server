using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Network;
using FishGame.Protocol;

namespace FishGame.Game
{
    /// <summary>
    /// 게임방(GameRoom) 생성, 매칭 대기열, 난입(Drop-in)을 총괄하는 싱글톤 매니저
    /// </summary>
    public class RoomManager
    {
        private static readonly Lazy<RoomManager> _instance = new(() => new RoomManager());
        public static RoomManager Instance => _instance.Value;

        private readonly ConcurrentDictionary<int, GameRoom> _rooms = new();
        private readonly ConcurrentQueue<ClientSession> _matchQueue = new();
        private int _roomIdCounter = 0;
        private readonly object _matchLock = new();

        private RoomManager() { }

        /// <summary>새로운 방 생성</summary>
        public GameRoom CreateRoom()
        {
            int roomId = Interlocked.Increment(ref _roomIdCounter);
            var room = new GameRoom(roomId);
            _rooms[roomId] = room;
            Console.WriteLine($"[RoomManager] 새 게임방 생성 완료 - RoomId: {roomId}");
            return room;
        }

        public GameRoom? FindRoom(int roomId)
        {
            _rooms.TryGetValue(roomId, out var room);
            return room;
        }

        public void RemoveRoom(int roomId)
        {
            if (_rooms.TryRemove(roomId, out var room))
            {
                room.StopGame();
                Console.WriteLine($"[RoomManager] 게임방 제거 완료 - RoomId: {roomId}");
            }
        }

        public List<GameRoom> GetAllRooms()
        {
            return _rooms.Values.ToList();
        }

        /// <summary>현재 활성화된 방 요약 목록 조회</summary>
        public List<TcpPacket.RoomSummary> GetRoomSummaries()
        {
            return _rooms.Values
                .Where(r => r.State != RoomState.Finished)
                .Select(r => new TcpPacket.RoomSummary
                {
                    RoomId = r.RoomId,
                    State = r.State.ToString(),
                    PlayerCount = r.GetPlayers().Count,
                    MaxPlayers = GameRoom.MAX_PLAYERS,
                    PlayerNames = r.GetPlayers().Select(p => p.Nickname).ToList()
                }).ToList();
        }

        // ============================================================
        // 1. 스마트 매치메이킹 (빈자리 방 우선 자동 배정, 없을 시 2인 신규 방 생성)
        // ============================================================

        public async Task EnqueueMatchingAsync(ClientSession session)
        {
            // 이미 방에 참여 중인 경우
            if (session.CurrentRoomId.HasValue)
            {
                await session.SendAsync(new TcpPacket.S2C_MatchMakingRes
                {
                    Success = false,
                    RoomId = session.CurrentRoomId.Value,
                    Message = "이미 게임방에 참여 중입니다."
                });
                return;
            }

            // [스마트 매칭 1단계] 현재 진행 중 또는 대기 중인 방 중 빈자리(< MAX_PLAYERS)가 있는 방 탐색
            var availableRoom = _rooms.Values
                .FirstOrDefault(r => (r.State == RoomState.Playing || r.State == RoomState.Waiting || r.State == RoomState.Countdown)
                                  && r.GetPlayers().Count < GameRoom.MAX_PLAYERS);

            if (availableRoom != null)
            {
                if (availableRoom.TryJoin(session, out _))
                {
                    Console.WriteLine($"[RoomManager] {session.Nickname} -> 기존 방 #{availableRoom.RoomId} 스마트 자동 배정 완료 ({availableRoom.GetPlayers().Count}/{GameRoom.MAX_PLAYERS}명)");

                    await session.SendAsync(new TcpPacket.S2C_MatchMakingRes
                    {
                        Success = true,
                        RoomId = availableRoom.RoomId,
                        Message = $"방 #{availableRoom.RoomId}에 자동 참여했습니다."
                    });

                    await session.SendAsync(new TcpPacket.S2C_MatchNoti
                    {
                        RoomId = availableRoom.RoomId,
                        Players = availableRoom.GetPlayerInfos()
                    });

                    await availableRoom.BroadcastExceptAsync(session.PlayerId, new TcpPacket.S2C_MatchNoti
                    {
                        RoomId = availableRoom.RoomId,
                        Players = availableRoom.GetPlayerInfos()
                    });

                    if (availableRoom.State == RoomState.Playing)
                    {
                        await session.SendAsync(new TcpPacket.S2C_GameStartNoti
                        {
                            LimitSeconds = GameRoom.TIME_LIMIT_SECONDS
                        });
                    }

                    return;
                }
            }

            // [스마트 매칭 2단계] 참여 가능한 기존 방이 없으면 대기열 등록 후 2인 시 새 방 생성
            // 이미 대기열에 등록된 세션이거나 동일 닉네임인 경우 방어
            if (_matchQueue.Any(s => s.PlayerId == session.PlayerId || s.Nickname.Equals(session.Nickname, StringComparison.OrdinalIgnoreCase)))
            {
                await session.SendAsync(new TcpPacket.S2C_MatchMakingRes
                {
                    Success = false,
                    RoomId = 0,
                    Message = "이미 매칭 대기열에 등록되어 있습니다."
                });
                return;
            }

            _matchQueue.Enqueue(session);
            Console.WriteLine($"[RoomManager] 매칭 큐 등록 - {session.Nickname} (대기열: {_matchQueue.Count}명)");

            await session.SendAsync(new TcpPacket.S2C_MatchMakingRes
            {
                Success = true,
                RoomId = 0,
                Message = "매칭 대기열에 등록되었습니다. 상대를 찾는 중..."
            });

            // 매칭 검사 실행
            TryMakeMatch();
        }

        private void TryMakeMatch()
        {
            lock (_matchLock)
            {
                var matchedPlayers = new List<ClientSession>();

                // 연결이 유효하고 아직 방에 들어가지 않은 플레이어 2명 추출
                while (_matchQueue.TryDequeue(out var session))
                {
                    if (session.CurrentRoomId == null)
                    {
                        matchedPlayers.Add(session);
                    }

                    if (matchedPlayers.Count >= 2)
                    {
                        break;
                    }
                }

                // 2명이 모였으면 새로운 방 생성 및 입장
                if (matchedPlayers.Count >= 2)
                {
                    var room = CreateRoom();

                    foreach (var player in matchedPlayers)
                    {
                        room.TryJoin(player, out _);
                    }

                    // 3초 카운트다운 및 인게임 시작
                    _ = Task.Run(() => room.StartCountdownAsync());
                }
                else
                {
                    // 1명만 꺼내졌다면 다시 큐의 앞쪽으로 복귀
                    foreach (var player in matchedPlayers)
                    {
                        _matchQueue.Enqueue(player);
                    }
                }
            }
        }

        // ============================================================
        // 2. 특정 유저 방으로 난입 (Drop-in)
        // ============================================================

        public async Task TryDropInAsync(ClientSession session, string targetNicknameOrRoomId)
        {
            if (session.CurrentRoomId.HasValue)
            {
                await session.SendAsync(new TcpPacket.S2C_DropInRes
                {
                    Success = false,
                    Message = "이미 게임방에 참여 중입니다."
                });
                return;
            }

            GameRoom? room = null;

            // 1. 방 번호로 직접 검색 시도
            if (int.TryParse(targetNicknameOrRoomId, out int targetRoomId))
            {
                room = FindRoom(targetRoomId);
            }

            // 2. 닉네임으로 검색 시도
            if (room == null)
            {
                var targetSession = SessionManager.Instance.FindByNickname(targetNicknameOrRoomId);
                if (targetSession != null && targetSession.CurrentRoomId.HasValue)
                {
                    room = FindRoom(targetSession.CurrentRoomId.Value);
                }
            }

            if (room == null || (room.State != RoomState.Playing && room.State != RoomState.Waiting))
            {
                await session.SendAsync(new TcpPacket.S2C_DropInRes
                {
                    Success = false,
                    Message = "해당 유저 또는 방을 찾을 수 없거나 난입할 수 없는 상태입니다."
                });
                return;
            }

            // 3. 방에 난입 시도
            if (!room.TryJoin(session, out string failReason))
            {
                await session.SendAsync(new TcpPacket.S2C_DropInRes
                {
                    Success = false,
                    Message = failReason
                });
                return;
            }

            // 난입 성공 응답
            await session.SendAsync(new TcpPacket.S2C_DropInRes
            {
                Success = true,
                RoomId = room.RoomId,
                Message = $"방 {room.RoomId}번에 난입 성공"
            });

            // 난입 유저에게 현재 방의 참가자 목록 전달
            await session.SendAsync(new TcpPacket.S2C_MatchNoti
            {
                RoomId = room.RoomId,
                Players = room.GetPlayerInfos()
            });

            // 기존 방 참가자들에게 새 유저 난입 통지
            var newPlayerInfo = new TcpPacket.PlayerInfo
            {
                PlayerId = session.PlayerId,
                Nickname = session.Nickname,
                X = session.X,
                Y = session.Y,
                Score = session.Score,
                Scale = session.Scale
            };

            await room.BroadcastExceptAsync(session.PlayerId, new TcpPacket.S2C_MatchNoti
            {
                RoomId = room.RoomId,
                Players = room.GetPlayerInfos()
            });

            Console.WriteLine($"[RoomManager] {session.Nickname} -> 방 {room.RoomId}번 난입 성공!");
        }
    }
}
