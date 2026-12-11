using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FishGame.Logging;
using StackExchange.Redis;

namespace FishGame.Storage
{
    public class RedisRankingEntry
    {
        public int Rank { get; set; }
        public string Nickname { get; set; } = string.Empty;
        public int Score { get; set; }
    }

    /// <summary>
    /// Redis 인메모리 캐시 및 실시간 랭킹 순위표 관리자
    /// (Sorted Set 기반 실시간 ZADD, ZREVRANGE)
    /// </summary>
    public static class RedisManager
    {
        public const string RANKING_KEY = "fishgame:rank:score";
        private static ConnectionMultiplexer? _mux;
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _fallbackRankings = new();

        public static bool IsAvailable => _mux != null && _mux.IsConnected;
        public static IDatabase? Database => _mux?.GetDatabase();

        public static async Task<bool> ConnectAsync()
        {
            if (!DbConfig.IsLoaded)
            {
                DbConfig.LoadSettings();
            }

            try
            {
                string config = $"{DbConfig.RedisConfig},connectTimeout=3000,abortConnect=false";
                var mux = await ConnectionMultiplexer.ConnectAsync(config);

                if (!mux.IsConnected)
                {
                    Logger.Warn($"[Redis] 연결 실패 ({DbConfig.RedisConfig}) — Redis 없이 인게임 순위표만 로컬로 표시됩니다.");
                    _mux = mux;
                    return false;
                }

                var ping = await mux.GetDatabase().PingAsync();
                Logger.Info($"[Redis] 연결 성공 — PING: {ping.TotalMilliseconds:0.0}ms");

                _mux = mux;
                return true;
            }
            catch (Exception ex)
            {
                Logger.Warn($"[Redis] 연결 실패 ({ex.Message}) — Redis 없이 구동됩니다.", ex);
                return false;
            }
        }

        /// <summary>
        /// 최고 점수 갱신 (기존 점수보다 높을 때만 ZADD)
        /// </summary>
        public static async Task<bool> UpdateScoreAsync(string nickname, int score)
        {
            // 인메모리 폴백 항상 최신화
            _fallbackRankings.AddOrUpdate(nickname, score, (_, oldScore) => Math.Max(oldScore, score));

            if (!IsAvailable || Database == null) return false;

            try
            {
                double? current = await Database.SortedSetScoreAsync(RANKING_KEY, nickname);
                if (current == null || score > current.Value)
                {
                    await Database.SortedSetAddAsync(RANKING_KEY, nickname, score);
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Logger.Error($"[Redis ZADD 에러] {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 상위 N명 순위표 조회 (ZREVRANGE)
        /// </summary>
        public static async Task<List<RedisRankingEntry>> GetTopRankingsAsync(int count = 10)
        {
            var results = new List<RedisRankingEntry>();

            if (IsAvailable && Database != null)
            {
                try
                {
                    var entries = await Database.SortedSetRangeByRankWithScoresAsync(
                        RANKING_KEY, 0, count - 1, Order.Descending);

                    int rank = 1;
                    foreach (var entry in entries)
                    {
                        results.Add(new RedisRankingEntry
                        {
                            Rank = rank++,
                            Nickname = entry.Element.ToString(),
                            Score = (int)entry.Score
                        });
                    }
                    if (results.Count > 0) return results;
                }
                catch (Exception ex)
                {
                    Logger.Error($"[Redis ZREVRANGE 에러] {ex.Message}", ex);
                }
            }

            // 폴백: 인메모리 랭킹에서 조회
            var sortedFallback = _fallbackRankings
                .OrderByDescending(kv => kv.Value)
                .Take(count)
                .Select((kv, idx) => new RedisRankingEntry
                {
                    Rank = idx + 1,
                    Nickname = kv.Key,
                    Score = kv.Value
                }).ToList();

            return sortedFallback;
        }

        /// <summary>
        /// 특정 유저의 순위 및 최고 점수 조회
        /// </summary>
        public static async Task<(int Rank, int Score)?> GetUserRankAsync(string nickname)
        {
            if (!IsAvailable || Database == null) return null;

            try
            {
                long? rank0 = await Database.SortedSetRankAsync(RANKING_KEY, nickname, Order.Descending);
                double? score = await Database.SortedSetScoreAsync(RANKING_KEY, nickname);

                if (rank0 != null && score != null)
                {
                    return ((int)rank0.Value + 1, (int)score.Value);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"[Redis ZRANK 에러] {ex.Message}", ex);
            }

            return null;
        }

        /// <summary>
        /// 특정 룸의 실시간 순위표 갱신 (Sorted Set: room:{roomId}:scores)
        /// </summary>
        public static async Task UpdateRoomScoreAsync(int roomId, string nickname, int score)
        {
            if (string.IsNullOrWhiteSpace(nickname)) return;

            string roomKey = $"room:{roomId}:scores";
            if (IsAvailable && Database != null)
            {
                try
                {
                    await Database.SortedSetAddAsync(roomKey, nickname, score);
                }
                catch (Exception ex)
                {
                    Logger.Error($"[Redis Room ZADD 에러] {ex.Message}", ex);
                }
            }
        }

        /// <summary>
        /// 특정 룸의 상위 실시간 순위표 조회 (ZREVRANGE room:{roomId}:scores 0 -1 WITHSCORES)
        /// </summary>
        public static async Task<List<RedisRankingEntry>> GetRoomRankingsAsync(int roomId, int count = 10)
        {
            var results = new List<RedisRankingEntry>();
            string roomKey = $"room:{roomId}:scores";

            if (IsAvailable && Database != null)
            {
                try
                {
                    var entries = await Database.SortedSetRangeByRankWithScoresAsync(
                        roomKey, 0, count - 1, Order.Descending);

                    int rank = 1;
                    foreach (var entry in entries)
                    {
                        results.Add(new RedisRankingEntry
                        {
                            Rank = rank++,
                            Nickname = entry.Element.ToString(),
                            Score = (int)entry.Score
                        });
                    }
                    if (results.Count > 0) return results;
                }
                catch (Exception ex)
                {
                    Logger.Error($"[Redis Room ZREVRANGE 에러] {ex.Message}", ex);
                }
            }

            return results;
        }

        /// <summary>
        /// 게임방 종료 시 Redis의 해당 룸 키 정리
        /// </summary>
        public static async Task RemoveRoomScoresAsync(int roomId)
        {
            string roomKey = $"room:{roomId}:scores";
            if (IsAvailable && Database != null)
            {
                try
                {
                    await Database.KeyDeleteAsync(roomKey);
                }
                catch { }
            }
        }
    }
}
