using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Logging;
using FishGame.Network;
using FishGame.Protocol;
using FishGame.Storage;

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
    /// (서버 권위 판정: 아이템 스폰/습득, 30% 겹침 포식, 리스폰 큐)
    /// </summary>
    public class GameRoom
    {
        public const int MAX_PLAYERS = 10;
        public const int TARGET_SCORE = 300;
        public const int TIME_LIMIT_SECONDS = 180; // 3분
        private const int TICK_MS = 33; // 30fps (약 33ms)

        // 맵 및 아이템 설정
        public const int INITIAL_ITEMS = 15; // 맵 초기 스폰 수량
        public const int MAX_ITEMS = 20;     // 맵 동시 최대 유지 수량
        public const float INVULNERABLE_DURATION_SECONDS = 3.0f; // 리스폰 후 무적 시간(초)
        public const float MAP_MIN_X = -9.0f;
        public const float MAP_MAX_X = 9.0f;
        public const float MAP_MIN_Y = -5.5f;
        public const float MAP_MAX_Y = 5.5f;

        public int RoomId { get; }
        public RoomState State { get; private set; } = RoomState.Waiting;

        private readonly ConcurrentDictionary<int, ClientSession> _players = new();
        private readonly List<PlayerMatchEntry> _leftPlayers = new();
        private readonly ConcurrentDictionary<int, Item> _items = new();
        private readonly List<MatchEventItem> _matchEvents = new();
        private readonly Random _rand = new();

        private CancellationTokenSource? _roomCts;
        private DateTime _gameStartTime;
        private long _currentTick = 0;
        private int _nextItemId = 1;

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
                session.InvulnerableUntilUtc = DateTime.UtcNow.AddSeconds(INVULNERABLE_DURATION_SECONDS);
                session.X = (float)(_rand.NextDouble() * (MAP_MAX_X - MAP_MIN_X) + MAP_MIN_X);
                session.Y = (float)(_rand.NextDouble() * (MAP_MAX_Y - MAP_MIN_Y) + MAP_MIN_Y);

                // [재난입 처리] 이전에 해당 방에서 나갔던 기권(Surrendered) 기록 및 리스폰 큐가 있다면 취소하고 제거
                lock (_leftPlayers)
                {
                    _leftPlayers.RemoveAll(lp =>
                        (session.DbUserId.HasValue && session.DbUserId.Value > 0 && lp.UserId == session.DbUserId.Value) ||
                        lp.Nickname.Equals(session.Nickname, StringComparison.OrdinalIgnoreCase));
                }

                lock (_respawnQueue)
                {
                    _respawnQueue.RemoveAll(q => q.PlayerId == session.PlayerId);
                }

                Logger.Info($"[GameRoom {RoomId}] {session.Nickname} (ID:{session.PlayerId}) 입장 (현재 {_players.Count}/{MAX_PLAYERS}명, 3초 무적)");

                // 게임 진행 중 난입(Drop-in)한 경우 현재 활성 아이템 목록 동기화
                if (State == RoomState.Playing)
                {
                    _ = SyncActiveItemsToPlayerAsync(session);
                }

                return true;
            }

            failReason = "입장에 실패했습니다.";
            return false;
        }

        public void Leave(ClientSession session)
        {
            _ = LeaveAsync(session, "연결 종료", true);
        }

        public async Task LeaveAsync(ClientSession session, string reason = "퇴장", bool isDisconnect = false)
        {
            if (_players.TryRemove(session.PlayerId, out _))
            {
                session.CurrentRoomId = null;

                // 사망 상태에서 퇴장 시 리스폰 대기 큐에서 제거
                lock (_respawnQueue)
                {
                    _respawnQueue.RemoveAll(q => q.PlayerId == session.PlayerId);
                }

                Logger.Info($"[GameRoom {RoomId}] {session.Nickname} (ID:{session.PlayerId}) 퇴장 - 사유: {reason} (남은 인원: {_players.Count}명)");

                // 게임 진행 중 탈주한 경우 탈주자 전적 기록 보관
                if (State == RoomState.Playing || State == RoomState.Countdown)
                {
                    lock (_leftPlayers)
                    {
                        _leftPlayers.Add(new PlayerMatchEntry
                        {
                            UserId = session.DbUserId ?? 0,
                            SessionPlayerId = session.PlayerId,
                            Nickname = session.Nickname,
                            Kills = session.Kills,
                            Deaths = session.Deaths,
                            ItemsEaten = session.ItemsEaten,
                            FinalScore = session.Score,
                            MaxScore = session.MaxScore,
                            RankInRoom = _players.Count + _leftPlayers.Count + 1,
                            IsWinner = false,
                            Status = "Surrendered" // 탈주 / 기권 상태
                        });
                    }

                    lock (_matchEvents)
                    {
                        _matchEvents.Add(new MatchEventItem
                        {
                            ElapsedSeconds = (DateTime.UtcNow - _gameStartTime).TotalSeconds,
                            EventType = "leave",
                            Actor = session.Nickname,
                            Target = reason
                        });
                    }
                }

                // 남아있는 다른 플레이어들에게 퇴장 통지
                await BroadcastAsync(new TcpPacket.S2C_PlayerLeftNoti
                {
                    PlayerId = session.PlayerId,
                    Nickname = session.Nickname,
                    Reason = reason
                });

                // 게임 진행 중 남아있는 인원이 1명이면 상대방 기권으로 승리 판정
                if (State == RoomState.Playing && _players.Count == 1)
                {
                    var lastPlayer = _players.Values.FirstOrDefault();
                    if (lastPlayer != null)
                    {
                        Logger.Info($"[GameRoom {RoomId}] 🏆 상대방 퇴장으로 {lastPlayer.Nickname} 부전승 처리");
                        _ = EndGameAsync("상대방 기권으로 부전승", lastPlayer);
                        return;
                    }
                }

                // 방에 아무도 없으면 방 종료 및 정리
                if (_players.Count == 0 && State != RoomState.Finished)
                {
                    StopGame();
                    RoomManager.Instance.RemoveRoom(RoomId);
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

        /// <summary>현재 진행 중인 게임의 남은 시간(초) 반환</summary>
        public int GetRemainSeconds()
        {
            if (State != RoomState.Playing) return TIME_LIMIT_SECONDS;
            double elapsed = (DateTime.UtcNow - _gameStartTime).TotalSeconds;
            return Math.Max(1, (int)(TIME_LIMIT_SECONDS - elapsed));
        }

        /// <summary>난입자에게 현재 스폰된 활성 아이템 목록 전송</summary>
        public async Task SyncActiveItemsToPlayerAsync(ClientSession session)
        {
            var activeItems = _items.Values.Where(i => i.IsActive).ToList();
            foreach (var item in activeItems)
            {
                var setItemNoti = new TcpPacket.S2C_SetItemNoti
                {
                    ItemId = item.ItemId,
                    X = item.X,
                    Y = item.Y,
                    ScoreValue = item.ScoreValue
                };
                await session.SendAsync(setItemNoti);
            }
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

            Logger.Info($"[GameRoom {RoomId}] 게임 카운트다운 시작 (3초 후 게임 시작)");

            // 모든 플레이어에게 매칭 완료 및 시작 예고 통지 (클라이언트는 Countdown 상태 진입)
            var matchNoti = new TcpPacket.S2C_MatchNoti
            {
                RoomId = this.RoomId,
                Players = GetPlayerInfos()
            };
            await BroadcastAsync(matchNoti);

            try
            {
                await Task.Delay(3000, _roomCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            // 인게임 플레이 시작 (정확히 이 시점부터 180초 타이머 시작)
            State = RoomState.Playing;
            _gameStartTime = DateTime.UtcNow;
            Logger.Info($"[GameRoom {RoomId}] 🏁 인게임 시작! (제한시간: {TIME_LIMIT_SECONDS}초)");

            // 시작 직후 3초 무적 부여
            foreach (var p in _players.Values)
            {
                p.InvulnerableUntilUtc = DateTime.UtcNow.AddSeconds(INVULNERABLE_DURATION_SECONDS);
            }

            // 초기 먹이 아이템 일괄 스폰
            SpawnInitialItems();

            // 인게임 시작 및 180초 타이머 시작 패킷 브로드캐스트
            var startNoti = new TcpPacket.S2C_GameStartNoti
            {
                StartUtcTicks = _gameStartTime.Ticks,
                LimitSeconds = TIME_LIMIT_SECONDS
            };
            await BroadcastAsync(startNoti);

            _ = Task.Run(() => TickLoopAsync(_roomCts.Token), _roomCts.Token);
        }

        /// <summary>맵 초기 아이템 일괄 생성 및 브로드캐스트</summary>
        private void SpawnInitialItems()
        {
            _items.Clear();
            for (int i = 0; i < INITIAL_ITEMS; i++)
            {
                float x = (float)(_rand.NextDouble() * (MAP_MAX_X - MAP_MIN_X) + MAP_MIN_X);
                float y = (float)(_rand.NextDouble() * (MAP_MAX_Y - MAP_MIN_Y) + MAP_MIN_Y);
                int itemId = _nextItemId++;

                var item = new Item(itemId, x, y);
                _items[itemId] = item;

                var setItemNoti = new TcpPacket.S2C_SetItemNoti
                {
                    ItemId = item.ItemId,
                    X = item.X,
                    Y = item.Y,
                    ScoreValue = item.ScoreValue
                };
                _ = BroadcastAsync(setItemNoti);
            }

            Logger.Info($"[GameRoom {RoomId}] 🍎 초기 먹이 아이템 {INITIAL_ITEMS}개 스폰 완료 (최대 유지: {MAX_ITEMS}개)");
        }

        /// <summary>룸 전용 30fps 서버 권위 틱 루프</summary>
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

                    // 4. [서버 권위 판정] 먹이 아이템 습득 판정
                    ProcessItemCollisions();

                    // 5. [서버 권위 판정] 먹이 아이템 주기적 리스폰 (약 3초 뒤 새 좌표 생성)
                    ProcessItemRespawns();

                    // 6. [서버 권위 판정] 플레이어 간 30% 겹침 포식(PK) 판정
                    ProcessPlayerEats();

                    // 7. [Redis 실시간 순위표] 초당 1회(약 30틱 주기) 룸 랭킹 Redis 갱신 및 브로드캐스트
                    if (_currentTick % 30 == 0)
                    {
                        _ = BroadcastRoomRankingsAsync();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Error($"[GameRoom {RoomId} 틱 에러] {ex.Message}", ex);
                }
            }
        }

        /// <summary>Redis Sorted Set 기반 실시간 인게임 순위표 갱신 및 브로드캐스트</summary>
        private async Task BroadcastRoomRankingsAsync()
        {
            if (State != RoomState.Playing) return;

            try
            {
                // 1. 각 플레이어의 최신 점수를 Redis 룸 키에 반영 (ZADD)
                foreach (var p in _players.Values)
                {
                    await RedisManager.UpdateRoomScoreAsync(RoomId, p.Nickname, p.Score);
                }

                // 2. Redis에서 실시간 상위 순위표 조회 (ZREVRANGE)
                var redisRankings = await RedisManager.GetRoomRankingsAsync(RoomId, 5);

                List<TcpPacket.RankingEntry> list;
                if (redisRankings.Count > 0)
                {
                    list = redisRankings.Select(r => new TcpPacket.RankingEntry
                    {
                        Rank = r.Rank,
                        Nickname = r.Nickname,
                        Score = r.Score
                    }).ToList();
                }
                else
                {
                    // Redis 미연결 시 로컬 메모리 기준 폴백
                    list = _players.Values
                        .OrderByDescending(p => p.Score)
                        .Take(5)
                        .Select((p, idx) => new TcpPacket.RankingEntry
                        {
                            Rank = idx + 1,
                            Nickname = p.Nickname,
                            Score = p.Score
                        }).ToList();
                }

                var res = new TcpPacket.S2C_RankingRes { Rankings = list };
                await BroadcastAsync(res);
            }
            catch (Exception ex)
            {
                Logger.Error($"[GameRoom {RoomId}] 랭킹 브로드캐스트 에러: {ex.Message}", ex);
            }
        }

        // ============================================================
        // 3. 서버 권위 판정 (아이템 습득, 아이템 리스폰, 플레이어 포식)
        // ============================================================

        /// <summary>
        /// 서버 권위 아이템 습득 판정
        /// 클라이언트가 보낸 위치를 기반으로 서버에서 충돌을 검증하고 GetItemNoti 브로드캐스트
        /// </summary>
        private void ProcessItemCollisions()
        {
            var alivePlayers = _players.Values.Where(p => p.IsAlive).ToList();
            var activeItems = _items.Values.Where(i => i.IsActive).ToList();

            foreach (var player in alivePlayers)
            {
                foreach (var item in activeItems)
                {
                    if (!item.IsActive) continue;

                    if (PhysicsJudge.CheckItemCollision(player.X, player.Y, player.Scale, item.X, item.Y, item.Radius))
                    {
                        // 아이템 비활성화 및 3초(약 90틱) 뒤 리스폰 예약
                        item.IsActive = false;
                        item.RespawnTick = _currentTick + 90;

                        // 플레이어 점수 및 크기 성장
                        player.Score += item.ScoreValue;
                        player.ItemsEaten++;
                        player.MaxScore = Math.Max(player.MaxScore, player.Score);
                        player.Scale = PhysicsJudge.CalculateScale(player.Score);

                        lock (_matchEvents)
                        {
                            _matchEvents.Add(new MatchEventItem
                            {
                                ElapsedSeconds = (DateTime.UtcNow - _gameStartTime).TotalSeconds,
                                EventType = "pickup",
                                Actor = player.Nickname,
                                ScoreValue = item.ScoreValue,
                                CurrentScore = player.Score
                            });
                        }

                        var getItemNoti = new TcpPacket.S2C_GetItemNoti
                        {
                            ItemId = item.ItemId,
                            PlayerId = player.PlayerId,
                            CurrentScore = player.Score,
                            Scale = player.Scale
                        };

                        _ = BroadcastAsync(getItemNoti);
                    }
                }
            }
        }

        /// <summary>
        /// 먹힌 아이템을 맵 내 새로운 랜덤 위치로 리스폰
        /// </summary>
        private void ProcessItemRespawns()
        {
            foreach (var item in _items.Values)
            {
                if (!item.IsActive && _currentTick >= item.RespawnTick)
                {
                    item.X = (float)(_rand.NextDouble() * (MAP_MAX_X - MAP_MIN_X) + MAP_MIN_X);
                    item.Y = (float)(_rand.NextDouble() * (MAP_MAX_Y - MAP_MIN_Y) + MAP_MIN_Y);
                    item.IsActive = true;

                    var setItemNoti = new TcpPacket.S2C_SetItemNoti
                    {
                        ItemId = item.ItemId,
                        X = item.X,
                        Y = item.Y,
                        ScoreValue = item.ScoreValue
                    };

                    _ = BroadcastAsync(setItemNoti);
                }
            }
        }

        /// <summary>
        /// 서버 권위 플레이어 간 포식(PK) 판정
        /// 점수가 더 높은 플레이어가 낮은 플레이어의 면적을 30% 이상 덮쳤을 때 포식 성립
        /// </summary>
        private void ProcessPlayerEats()
        {
            var alivePlayers = _players.Values.Where(p => p.IsAlive).ToList();
            int count = alivePlayers.Count;
            if (count < 2) return;

            for (int i = 0; i < count; i++)
            {
                var p1 = alivePlayers[i];
                if (!p1.IsAlive) continue;

                for (int j = 0; j < count; j++)
                {
                    if (i == j) continue;
                    var p2 = alivePlayers[j];
                    if (!p2.IsAlive) continue;

                    // 무적 상태인 플레이어는 포식 판정 제외 (공격 및 피격 불가)
                    if (p1.IsInvulnerable || p2.IsInvulnerable) continue;

                    // p1이 p2를 포식 가능한지 검사 (p1.Score > p2.Score 및 30% 이상 겹침)
                    if (PhysicsJudge.CanEatPlayer(p1, p2, out float overlapRatio))
                    {
                        int gainedScore = p2.Score;

                        // 피식자(p2) 사망 및 초기화
                        p2.Deaths++;
                        RegisterDeath(p2.PlayerId);

                        // 포식자(p1) 점수 흡수 및 크기 확장
                        p1.Score += gainedScore;
                        p1.Kills++;
                        p1.MaxScore = Math.Max(p1.MaxScore, p1.Score);
                        p1.Scale = PhysicsJudge.CalculateScale(p1.Score);

                        Logger.Info($"[GameRoom {RoomId}] 🐟 포식 발생! {p1.Nickname}(+{gainedScore}점) -> {p2.Nickname} (피식자 겹침비율: {overlapRatio * 100:F0}%)");

                        lock (_matchEvents)
                        {
                            _matchEvents.Add(new MatchEventItem
                            {
                                ElapsedSeconds = (DateTime.UtcNow - _gameStartTime).TotalSeconds,
                                EventType = "kill",
                                Actor = p1.Nickname,
                                Target = p2.Nickname,
                                ScoreValue = gainedScore,
                                CurrentScore = p1.Score
                            });
                        }

                        // 1. 킬 이벤트 통지
                        var killNoti = new TcpPacket.S2C_KillPlayerNoti
                        {
                            MurdererId = p1.PlayerId,
                            DeadPlayerId = p2.PlayerId,
                            GainedScore = gainedScore
                        };
                        _ = BroadcastAsync(killNoti);

                        // 2. 포식자 점수/크기 갱신 통지
                        var predatorScoreNoti = new TcpPacket.S2C_ScoreUpdateNoti
                        {
                            PlayerId = p1.PlayerId,
                            Score = p1.Score,
                            Scale = p1.Scale
                        };
                        _ = BroadcastAsync(predatorScoreNoti);

                        // 3. 피식자 점수(1점)/크기(1.0) 초기화 통지
                        var preyScoreNoti = new TcpPacket.S2C_ScoreUpdateNoti
                        {
                            PlayerId = p2.PlayerId,
                            Score = p2.Score,
                            Scale = p2.Scale
                        };
                        _ = BroadcastAsync(preyScoreNoti);

                        break; // 한 틱에 여러 물고기를 동시 포식하는 현상 방지
                    }
                }
            }
        }

        // ============================================================
        // 4. 리스폰 및 인게임 상태 제어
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
                            player.InvulnerableUntilUtc = DateTime.UtcNow.AddSeconds(INVULNERABLE_DURATION_SECONDS);
                            player.X = (float)(_rand.NextDouble() * (MAP_MAX_X - MAP_MIN_X) + MAP_MIN_X);
                            player.Y = (float)(_rand.NextDouble() * (MAP_MAX_Y - MAP_MIN_Y) + MAP_MIN_Y);

                            var respawnNoti = new TcpPacket.S2C_RespawnPlayerNoti
                            {
                                PlayerId = player.PlayerId,
                                X = player.X,
                                Y = player.Y,
                                InvulnerableSeconds = INVULNERABLE_DURATION_SECONDS
                            };

                            lock (_matchEvents)
                            {
                                _matchEvents.Add(new MatchEventItem
                                {
                                    ElapsedSeconds = (DateTime.UtcNow - _gameStartTime).TotalSeconds,
                                    EventType = "respawn",
                                    Actor = player.Nickname
                                });
                            }

                            _ = BroadcastAsync(respawnNoti);
                            Logger.Info($"[GameRoom {RoomId}] {player.Nickname} (ID:{player.PlayerId}) 리스폰 완료 ({player.X:F1}, {player.Y:F1}, 무적 {INVULNERABLE_DURATION_SECONDS}초)");
                        }
                    }
                }
            }
        }

        // ============================================================
        // 5. 게임 종료 및 순위 처리
        // ============================================================

        public async Task EndGameAsync(string reason, ClientSession? winner = null)
        {
            if (State == RoomState.Finished) return;
            State = RoomState.Finished;

            Logger.Info($"[GameRoom {RoomId}] 🏆 게임 종료! 사유: {reason}");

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

            _items.Clear();

            // Storage 계층(MySQL match_records, Mongo game_logs, Redis ZSET) 비동기 저장 큐에 전송
            try
            {
                var allPlayerEntries = new List<PlayerMatchEntry>();

                // 1. 현재 잔류 플레이어 기록
                bool isOpponentLeft = reason.Contains("상대방 기권");
                foreach (var p in _players.Values)
                {
                    bool isWin = winner != null && p.PlayerId == winner.PlayerId;
                    string status = isOpponentLeft && isWin ? "OpponentLeft" : "Normal";

                    allPlayerEntries.Add(new PlayerMatchEntry
                    {
                        UserId = p.DbUserId ?? 0,
                        SessionPlayerId = p.PlayerId,
                        Nickname = p.Nickname,
                        Kills = p.Kills,
                        Deaths = p.Deaths,
                        ItemsEaten = p.ItemsEaten,
                        FinalScore = p.Score,
                        MaxScore = p.MaxScore,
                        RankInRoom = sortedRankings.FindIndex(r => r.PlayerId == p.PlayerId) + 1,
                        IsWinner = isWin,
                        Status = status
                    });
                }

                // 2. 도중 탈주한 플레이어 기록 병합 (현재 잔류 중인 플레이어와 중복 방지)
                lock (_leftPlayers)
                {
                    foreach (var lp in _leftPlayers)
                    {
                        bool alreadyInGame = allPlayerEntries.Any(p =>
                            (p.UserId > 0 && p.UserId == lp.UserId) ||
                            p.Nickname.Equals(lp.Nickname, StringComparison.OrdinalIgnoreCase));

                        if (!alreadyInGame)
                        {
                            allPlayerEntries.Add(lp);
                        }
                    }
                }

                var matchSaveData = new MatchSaveData
                {
                    RoomId = this.RoomId,
                    StartedAt = _gameStartTime,
                    EndedAt = DateTime.UtcNow,
                    Players = allPlayerEntries,
                    Events = new List<MatchEventItem>(_matchEvents)
                };

                SaveQueue.Enqueue(matchSaveData);
            }
            catch (Exception ex)
            {
                Logger.Error($"[GameRoom {RoomId}] 전적 Enqueue 실패: {ex.Message}", ex);
            }

            // 게임 종료 후 세션들의 CurrentRoomId 초기화 및 룸 매니저에서 방 제거
            foreach (var p in _players.Values)
            {
                p.CurrentRoomId = null;
            }
            _ = RedisManager.RemoveRoomScoresAsync(RoomId);
            RoomManager.Instance.RemoveRoom(RoomId);
        }

        public void StopGame()
        {
            State = RoomState.Finished;
            _roomCts?.Cancel();
            _items.Clear();
        }

        // ============================================================
        // 6. 룸 내 브로드캐스트 유틸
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
