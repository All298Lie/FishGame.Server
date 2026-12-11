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
    /// Redis 인메모리 캐시 및 인게임 실시간 랭킹 순위표 관리자
    /// (Sorted Set 기반 실시간 ZADD, ZREVRANGE: room:{roomId}:scores)
    /// </summary>
    public static class RedisManager
    {
        private static ConnectionMultiplexer? _mux;

        // Redis 미연결 시 룸별 인메모리 폴백 순위표: [RoomId -> [Nickname -> Score]]
        private static readonly ConcurrentDictionary<int, ConcurrentDictionary<string, int>> _roomFallbackRankings = new();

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
                    Logger.Warn($"[Redis] 연결 실패 ({DbConfig.RedisConfig}) — Redis 없이 인게임 순위표가 인메모리 폴백으로 구동됩니다.");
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
                Logger.Warn($"[Redis] 연결 실패 ({ex.Message}) — Redis 없이 인메모리 폴백으로 구동됩니다.", ex);
                return false;
            }
        }

        /// <summary>
        /// 특정 룸의 실시간 순위표 갱신 (Sorted Set: room:{roomId}:scores)
        /// </summary>
        public static async Task UpdateRoomScoreAsync(int roomId, string nickname, int score)
        {
            if (string.IsNullOrWhiteSpace(nickname)) return;

            // 1. 인메모리 폴백 딕셔너리 동기화
            var roomDict = _roomFallbackRankings.GetOrAdd(roomId, _ => new ConcurrentDictionary<string, int>());
            roomDict[nickname] = score;

            // 2. Redis Sorted Set 갱신 (ZADD)
            if (IsAvailable && Database != null)
            {
                try
                {
                    string roomKey = $"room:{roomId}:scores";
                    await Database.SortedSetAddAsync(roomKey, nickname, score);
                }
                catch (Exception ex)
                {
                    Logger.Error($"[Redis Room ZADD 에러] {ex.Message}", ex);
                }
            }
        }

        /// <summary>
        /// 특정 룸의 상위 실시간 순위표 조회 (ZREVRANGE room:{roomId}:scores 0 count-1 WITHSCORES)
        /// </summary>
        public static async Task<List<RedisRankingEntry>> GetRoomRankingsAsync(int roomId, int count = 5)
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

            // 폴백: Redis 조회 실패 또는 미연결 시 로컬 룸 딕셔너리에서 조회
            if (_roomFallbackRankings.TryGetValue(roomId, out var fallbackDict) && !fallbackDict.IsEmpty)
            {
                return fallbackDict
                    .OrderByDescending(kv => kv.Value)
                    .Take(count)
                    .Select((kv, idx) => new RedisRankingEntry
                    {
                        Rank = idx + 1,
                        Nickname = kv.Key,
                        Score = kv.Value
                    }).ToList();
            }

            return results;
        }

        /// <summary>
        /// 게임방 종료 시 Redis의 해당 룸 키 정리 및 폴백 메모리 해제
        /// </summary>
        public static async Task RemoveRoomScoresAsync(int roomId)
        {
            // 폴백 메모리 정리
            _roomFallbackRankings.TryRemove(roomId, out _);

            // Redis 키 삭제 (DEL)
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
