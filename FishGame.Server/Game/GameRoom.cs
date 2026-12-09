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
    public enum RoomState
    {
        Waiting,    // 인원 대기 중
        Countdown,  // 3초 카운트다운
        Playing,    // 게임 진행 중 (3분 타이머 및 틱 루프 구동)
        Finished    // 게임 종료
    }

    /// <summary>
    /// 개별 게임방의 라이프사이클 및 30fps 독립 틱 루프를 담당하는 클래스
    /// </summary>
    public class GameRoom
    {
        public const int MAX_PLAYERS = 10;
        public const int TARGET_SCORE = 300;
        public const int TIME_LIMIT_SECONDS = 180; // 3분
        private const int TICK_MS = 33; // 30fps

        public int RoomId { get; }
        public RoomState State { get; private set; } = RoomState.Waiting;

        private readonly ConcurrentDictionary<int, ClientSession> _players = new();
        private readonly Random _rand = new();

        private CancellationTokenSource? _roomCts;
        private DateTime _gameStartTime;
        private long _currentTick = 0;

        // 사망한 플레이어의 리스폰 예약 큐 (PlayerId, RespawnTick)
        private readonly List<(int PlayerId, long RespawnTick)> _respawnQueue = new();

        public GameRoom(int roomId)
        {
            RoomId = roomId;
        }

        // ============================================================
        // 1. 방 입장 및 퇴장 관리
        // ============================================================

        public bool TryJoin(ClientSession session, out string failReason)
        {
            failReason = string.Empty;

            if (State == RoomState.Finished)
            {
                failReason = "이미 종료된 게임입니다.";
                return false;
            }

            if (_players.Count >= MAX_PLAYERS)
            {
                failReason = "방 인원이 가득 찼습니다.";
                return false;
            }

            if (_players.TryAdd(session.PlayerId, session))
            {
                session.CurrentRoomId = RoomId;
                session.Score = 1;
                session.Scale = 1.0f;
                session.IsAlive = true;
                session.X = (float)(_rand.NextDouble() * 16.0 - 8.0);
                session.Y = (float)(_rand.NextDouble() * 10.0 - 5.0);

                Console.WriteLine($"[GameRoom {RoomId}] {session.Nickname} (ID:{session.PlayerId}) 입장 (현재 {_players.Count}/{MAX_PLAYERS}명)");
                return true;
            }

            failReason = "입장에 실패했습니다.";
            return false;
        }

        public void Leave(ClientSession session)
        {
            if (_players.TryRemove(session.PlayerId, out _))
            {
                session.CurrentRoomId = null;
                Console.WriteLine($"[GameRoom {RoomId}] {session.Nickname} (ID:{session.PlayerId}) 퇴장 (남은 인원: {_players.Count}명)");

                // 플레이 중 인원이 모두 나가면 방 정리
                if (_players.Count == 0 && State != RoomState.Finished)
                {
                    StopGame();
                }
            }
        }

        public List<ClientSession> GetPlayers()
        {
            return _players.Values.ToList();
        }

        public List<TcpPacket.PlayerInfo> GetPlayerInfos()
        {
            return _players.Values.Select(p => new TcpPacket.PlayerInfo
            {
                PlayerId = p.PlayerId,
                Nickname = p.Nickname,
                X = p.X,
                Y = p.Y,
                Score = p.Score,
                Scale = p.Scale
            }).ToList();
        }

        // ============================================================
        // 2. 게임 라이프사이클 (카운트다운 ➔ 틱 루프 ➔ 종료)
        // ============================================================

        /// <summary>게임 시작 카운트다운(3초) 후 틱 루프 진입</summary>
        public async Task StartCountdownAsync()
        {
            if (State != RoomState.Waiting) return;
            State = RoomState.Countdown;
            _roomCts = new CancellationTokenSource();

            Console.WriteLine($"[GameRoom {RoomId}] 게임 카운트다운 시작 (3초 후 게임 시작)");

            // 모든 플레이어에게 매칭 완료 및 시작 예고 통지
            var matchNoti = new TcpPacket.S2C_MatchNoti
            {
                RoomId = this.RoomId,
                Players = GetPlayerInfos()
            };
            await BroadcastAsync(matchNoti);

            // 3초 대기 시간 통지
            var startNoti = new TcpPacket.S2C_GameStartNoti
            {
                StartUtcTicks = DateTime.UtcNow.AddSeconds(3).Ticks,
                LimitSeconds = TIME_LIMIT_SECONDS
            };
            await BroadcastAsync(startNoti);

            try
            {
                await Task.Delay(3000, _roomCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // 인게임 플레이 시작
            State = RoomState.Playing;
            _gameStartTime = DateTime.UtcNow;
            Console.WriteLine($"[GameRoom {RoomId}] 🏁 인게임 시작! (제한시간: {TIME_LIMIT_SECONDS}초)");

            _ = Task.Run(() => TickLoopAsync(_roomCts.Token), _roomCts.Token);
        }

        /// <summary>룸 전용 30fps 틱 루프</summary>
        private async Task TickLoopAsync(CancellationToken ct)
        {
            while (State == RoomState.Playing && !ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TICK_MS, ct);
                    _currentTick++;

                    // 1. 제한 시간 만료 체크 (3분)
                    double elapsedSeconds = (DateTime.UtcNow - _gameStartTime).TotalSeconds;
                    if (elapsedSeconds >= TIME_LIMIT_SECONDS)
                    {
                        await EndGameAsync("시간 종료 (3분 경과)");
                        break;
                    }

                    // 2. 목표 점수(300점) 달성 체크
                    var winner = _players.Values.FirstOrDefault(p => p.Score >= TARGET_SCORE);
                    if (winner != null)
                    {
                        await EndGameAsync($"300점 달성 (승자: {winner.Nickname})", winner);
                        break;
                    }

                    // 3. 사망자 리스폰 처리 (5초 = 약 150틱)
                    ProcessRespawns();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[GameRoom {RoomId} 틱 에러] {ex.Message}");
                }
            }
        }

        // ============================================================
        // 3. 리스폰 및 인게임 상태 제어
        // ============================================================

        public void RegisterDeath(int deadPlayerId)
        {
            if (_players.TryGetValue(deadPlayerId, out var player))
            {
                player.IsAlive = false;
                player.Score = 1;
                player.Scale = 1.0f;

                // 5초(약 150틱) 뒤 리스폰 예약
                long respawnTick = _currentTick + 150;
                lock (_respawnQueue)
                {
                    _respawnQueue.Add((deadPlayerId, respawnTick));
                }
            }
        }

        private void ProcessRespawns()
        {
            lock (_respawnQueue)
            {
                for (int i = _respawnQueue.Count - 1; i >= 0; i--)
                {
                    var item = _respawnQueue[i];
                    if (_currentTick >= item.RespawnTick)
                    {
                        _respawnQueue.RemoveAt(i);

                        if (_players.TryGetValue(item.PlayerId, out var player))
                        {
                            player.IsAlive = true;
                            player.X = (float)(_rand.NextDouble() * 16.0 - 8.0);
                            player.Y = (float)(_rand.NextDouble() * 10.0 - 5.0);

                            var respawnNoti = new TcpPacket.S2C_RespawnPlayerNoti
                            {
                                PlayerId = player.PlayerId,
                                X = player.X,
                                Y = player.Y
                            };

                            _ = BroadcastAsync(respawnNoti);
                            Console.WriteLine($"[GameRoom {RoomId}] {player.Nickname} (ID:{player.PlayerId}) 리스폰 완료 ({player.X:F1}, {player.Y:F1})");
                        }
                    }
                }
            }
        }

        // ============================================================
        // 4. 게임 종료 및 순위 처리
        // ============================================================

        public async Task EndGameAsync(string reason, ClientSession? winner = null)
        {
            if (State == RoomState.Finished) return;
            State = RoomState.Finished;

            Console.WriteLine($"[GameRoom {RoomId}] 🏆 게임 종료! 사유: {reason}");

            // 점수 기준 내림차순 정렬하여 순위표 생성
            var sortedRankings = _players.Values
                .OrderByDescending(p => p.Score)
                .Select(p => new TcpPacket.PlayerInfo
                {
                    PlayerId = p.PlayerId,
                    Nickname = p.Nickname,
                    Score = p.Score,
                    Scale = p.Scale,
                    X = p.X,
                    Y = p.Y
                }).ToList();

            winner ??= _players.Values.OrderByDescending(p => p.Score).FirstOrDefault();

            var endNoti = new TcpPacket.S2C_GameEndNoti
            {
                WinnerId = winner?.PlayerId ?? 0,
                WinnerNickname = winner?.Nickname ?? "None",
                FinalScore = winner?.Score ?? 0,
                FinalRankings = sortedRankings
            };

            await BroadcastAsync(endNoti);

            // TODO: Storage 계층(MySQL match_records, Mongo game_logs, Redis ZSET) 저장 트리거
        }

        public void StopGame()
        {
            State = RoomState.Finished;
            _roomCts?.Cancel();
        }

        // ============================================================
        // 5. 룸 내 브로드캐스트 유틸
        // ============================================================

        public async Task BroadcastAsync(object packet)
        {
            var players = _players.Values.ToList();
            foreach (var p in players)
            {
                await p.SendAsync(packet);
            }
        }

        public async Task BroadcastExceptAsync(int exceptPlayerId, object packet)
        {
            var players = _players.Values.ToList();
            foreach (var p in players)
            {
                if (p.PlayerId == exceptPlayerId) continue;
                await p.SendAsync(packet);
            }
        }
    }
}
