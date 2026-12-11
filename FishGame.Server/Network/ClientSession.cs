using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using FishGame.Game;
using FishGame.Logging;
using FishGame.Protocol;
using FishGame.Storage;
using Newtonsoft.Json;

namespace FishGame.Network
{
    /// <summary>
    /// 개별 클라이언트와의 1:1 TCP 연결 및 라이프사이클을 전담하는 세션 클래스
    /// </summary>
    public class ClientSession
    {
        private readonly Socket _socket;
        private bool _isConnected = true;

        // 세션 식별 및 계정 정보
        public int PlayerId { get; }
        public int? DbUserId { get; set; }
        public string Nickname { get; set; } = "Guest";

        // 인게임 실시간 상태
        public float X { get; set; }
        public float Y { get; set; }
        public float Angle { get; set; } = 0f;
        public int Score { get; set; } = 1;
        public float Scale { get; set; } = 1.0f;
        public bool IsAlive { get; set; } = true;

        // 리스폰 무적 상태 (초 단위 만료)
        public DateTime InvulnerableUntilUtc { get; set; } = DateTime.MinValue;
        public bool IsInvulnerable => DateTime.UtcNow < InvulnerableUntilUtc;

        // 인게임 통계 (매치 기록용)
        public int Kills { get; set; }
        public int Deaths { get; set; }
        public int ItemsEaten { get; set; }
        public int MaxScore { get; set; } = 1;

        // UDP 위치 동기화 관련
        public EndPoint? UdpEndPoint { get; set; }
        public int LastSeq { get; set; }

        // 현재 참가 중인 룸 ID
        public int? CurrentRoomId { get; set; }

        public EndPoint? RemoteEndPoint => _socket.Connected ? _socket.RemoteEndPoint : null;

        public ClientSession(Socket socket, int playerId)
        {
            _socket = socket;
            PlayerId = playerId;
        }

        // ============================================================
        // 1. TCP 수신 루프 (Receive Loop)
        // ============================================================
        public async Task RunAsync()
        {
            Logger.Info($"[TCP 접속] PlayerId: {PlayerId} ({RemoteEndPoint})");

            try
            {
                while (_isConnected)
                {
                    string? json = await PacketHelper.ReceiveAsync(_socket);
                    if (json == null)
                    {
                        // 클라이언트 연결 종료
                        break;
                    }

                    await HandlePacketAsync(json);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"[TCP 에러] PlayerId: {PlayerId} - {ex.Message}", ex);
            }
            finally
            {
                Disconnect();
            }
        }

        // ============================================================
        // 2. 패킷 디스패처 (Packet Dispatcher)
        // ============================================================
        private async Task HandlePacketAsync(string json)
        {
            PacketId packetId = PacketHelper.PeekPacketId(json);

            switch (packetId)
            {
                case PacketId.C2S_LoginReq:
                    await HandleLoginAsync(json);
                    break;

                case PacketId.C2S_RegisterReq:
                    await HandleRegisterAsync(json);
                    break;

                case PacketId.C2S_CheckNicknameReq:
                    await HandleCheckNicknameAsync(json);
                    break;

                case PacketId.C2S_MatchMakingReq:
                    await HandleMatchMakingAsync(json);
                    break;

                case PacketId.C2S_DropInReq:
                    await HandleDropInAsync(json);
                    break;

                case PacketId.C2S_TotalHistoryReq:
                    await HandleTotalHistoryAsync(json);
                    break;

                case PacketId.C2S_RankingReq:
                    await HandleRankingAsync();
                    break;

                case PacketId.C2S_LeaveRoomReq:
                    await HandleLeaveRoomAsync();
                    break;

                case PacketId.C2S_RoomListReq:
                    await HandleRoomListAsync();
                    break;

                default:
                    Logger.Warn($"[TCP 수신 경고] 처리할 수 없는 패킷: {packetId} ({json})");
                    break;
            }
        }

        // ============================================================
        // 3. 개별 패킷 핸들러 (Handler Implementations)
        // ============================================================

        private async Task HandleLoginAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_LoginReq>(json);
            if (req == null) return;

            Logger.Info($"[로그인 요청] PlayerId:{PlayerId}, ID:{req.Id}");

            // 1. MySQL DB가 활성화된 경우 실제 계정 인증 수행
            if (MySqlManager.IsAvailable)
            {
                var (success, user, msg) = await MySqlManager.AuthenticateUserAsync(req.Id, req.Password);
                if (success && user != null)
                {
                    // [중복 로그인 방어] 이미 접속 중인 동일 DB 계정인지 확인
                    var existingSession = SessionManager.Instance.FindByDbUserId(user.Id);
                    if (existingSession != null && existingSession.PlayerId != this.PlayerId)
                    {
                        Logger.Warn($"[로그인 거부] 이미 접속 중인 계정 (UserId:{user.Id}, Nickname:{user.Nickname})");
                        var duplicateRes = new TcpPacket.S2C_LoginRes
                        {
                            Success = false,
                            PlayerId = this.PlayerId,
                            Nickname = string.Empty,
                            Message = "이미 접속 중인 계정입니다. (중복 로그인 불가)"
                        };
                        await SendAsync(duplicateRes);
                        return;
                    }

                    DbUserId = user.Id;
                    Nickname = user.Nickname;

                    var res = new TcpPacket.S2C_LoginRes
                    {
                        Success = true,
                        PlayerId = this.PlayerId,
                        Nickname = this.Nickname,
                        Message = "로그인 성공"
                    };
                    await SendAsync(res);
                    return;
                }
                else
                {
                    var res = new TcpPacket.S2C_LoginRes
                    {
                        Success = false,
                        PlayerId = this.PlayerId,
                        Nickname = string.Empty,
                        Message = msg
                    };
                    await SendAsync(res);
                    return;
                }
            }

            // 2. DB 미연동 시 기본 게스트 로그인 폴백
            string guestNick = string.IsNullOrWhiteSpace(req.Id) ? $"Player_{PlayerId}" : req.Id;
            var existingGuest = SessionManager.Instance.FindByNickname(guestNick);
            if (existingGuest != null && existingGuest.PlayerId != this.PlayerId)
            {
                Logger.Warn($"[로그인 거부] 이미 접속 중인 닉네임 (Nickname:{guestNick})");
                var duplicateRes = new TcpPacket.S2C_LoginRes
                {
                    Success = false,
                    PlayerId = this.PlayerId,
                    Nickname = string.Empty,
                    Message = "이미 접속 중인 아이디/닉네임입니다."
                };
                await SendAsync(duplicateRes);
                return;
            }

            Nickname = guestNick;
            var guestRes = new TcpPacket.S2C_LoginRes
            {
                Success = true,
                PlayerId = this.PlayerId,
                Nickname = this.Nickname,
                Message = "게스트 모드 로그인 성공 (DB 미연결)"
            };

            await SendAsync(guestRes);
        }

        private async Task HandleRegisterAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_RegisterReq>(json);
            if (req == null) return;

            Logger.Info($"[회원가입 요청] ID:{req.Id}, Nickname:{req.Nickname}");

            if (MySqlManager.IsAvailable)
            {
                var (success, userId, message) = await MySqlManager.RegisterUserAsync(req.Id, req.Password, req.Nickname);
                var res = new TcpPacket.S2C_RegisterRes
                {
                    Success = success,
                    Message = message
                };
                await SendAsync(res);
            }
            else
            {
                var res = new TcpPacket.S2C_RegisterRes
                {
                    Success = false,
                    Message = "DB 연결이 활성화되어 있지 않아 회원가입을 처리할 수 없습니다."
                };
                await SendAsync(res);
            }
        }

        private async Task HandleCheckNicknameAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_CheckNicknameReq>(json);
            if (req == null) return;

            // 1. 현재 접속 중인 세션 중복 검사
            bool isOnline = SessionManager.Instance.FindByNickname(req.Nickname) != null;
            if (isOnline)
            {
                await SendAsync(new TcpPacket.S2C_CheckNicknameRes
                {
                    Available = false,
                    Message = "현재 게임에 접속 중인 닉네임입니다."
                });
                return;
            }

            // 2. MySQL DB 닉네임 중복 검사
            if (MySqlManager.IsAvailable)
            {
                var (available, msg) = await MySqlManager.CheckNicknameAsync(req.Nickname);
                await SendAsync(new TcpPacket.S2C_CheckNicknameRes
                {
                    Available = available,
                    Message = msg
                });
            }
            else
            {
                await SendAsync(new TcpPacket.S2C_CheckNicknameRes
                {
                    Available = true,
                    Message = "사용 가능한 닉네임입니다. (DB 미연동)"
                });
            }
        }

        private async Task HandleMatchMakingAsync(string json)
        {
            Logger.Info($"[매칭 요청] PlayerId:{PlayerId}, Nickname:{Nickname}");
            await RoomManager.Instance.EnqueueMatchingAsync(this);
        }

        private async Task HandleDropInAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_DropInReq>(json);
            if (req == null) return;

            Logger.Info($"[난입 요청] PlayerId:{PlayerId} -> Target:{req.TargetPlayerName}");
            await RoomManager.Instance.TryDropInAsync(this, req.TargetPlayerName);
        }

        private async Task HandleTotalHistoryAsync(string json)
        {
            Logger.Info($"[전적 조회 요청] PlayerId:{PlayerId}");

            var histories = new System.Collections.Generic.List<TcpPacket.GameHistory>();

            if (DbUserId.HasValue && MySqlManager.IsAvailable)
            {
                histories = await MySqlManager.GetUserHistoryAsync(DbUserId.Value);
            }

            var res = new TcpPacket.S2C_TotalHistoryRes
            {
                Histories = histories
            };

            await SendAsync(res);
        }

        private async Task HandleRankingAsync()
        {
            Logger.Info($"[실시간 랭킹 요청] PlayerId:{PlayerId}");

            var topRankings = await RedisManager.GetTopRankingsAsync(10);
            var res = new TcpPacket.S2C_RankingRes
            {
                Rankings = topRankings.Select(r => new TcpPacket.RankingEntry
                {
                    Rank = r.Rank,
                    Nickname = r.Nickname,
                    Score = r.Score
                }).ToList()
            };

            await SendAsync(res);
        }

        private async Task HandleLeaveRoomAsync()
        {
            Logger.Info($"[방 나가기 요청] PlayerId:{PlayerId}, Nickname:{Nickname}");

            if (CurrentRoomId.HasValue)
            {
                var room = RoomManager.Instance.FindRoom(CurrentRoomId.Value);
                if (room != null)
                {
                    await room.LeaveAsync(this, "자발적 기권/퇴장", false);
                }
                CurrentRoomId = null;
            }

            await SendAsync(new TcpPacket.S2C_LeaveRoomRes
            {
                Success = true,
                Message = "방에서 성공적으로 퇴장했습니다."
            });
        }

        private async Task HandleRoomListAsync()
        {
            var summaries = RoomManager.Instance.GetRoomSummaries();
            var res = new TcpPacket.S2C_RoomListRes
            {
                Rooms = summaries
            };
            await SendAsync(res);
        }

        // ============================================================
        // 4. 송신 및 세션 종료
        // ============================================================

        /// <summary>이 세션에 TCP 패킷 전송</summary>
        public async Task SendAsync(object packet)
        {
            if (!_isConnected || !_socket.Connected) return;

            try
            {
                await PacketHelper.SendAsync(_socket, packet);
            }
            catch (Exception ex)
            {
                Logger.Error($"[TCP 송신 에러] PlayerId: {PlayerId} - {ex.Message}", ex);
                Disconnect();
            }
        }

        /// <summary>세션 안전 종료</summary>
        public void Disconnect()
        {
            if (!_isConnected) return;
            _isConnected = false;

            // 현재 속한 방에서 퇴장 처리
            if (CurrentRoomId.HasValue)
            {
                var room = RoomManager.Instance.FindRoom(CurrentRoomId.Value);
                room?.Leave(this);
            }

            try
            {
                if (_socket.Connected)
                {
                    _socket.Shutdown(SocketShutdown.Both);
                }
                _socket.Close();
            }
            catch { }

            SessionManager.Instance.Unregister(PlayerId);
            Logger.Info($"[TCP 퇴장] PlayerId: {PlayerId} ({Nickname}) 연결 종료");
        }
    }
}
