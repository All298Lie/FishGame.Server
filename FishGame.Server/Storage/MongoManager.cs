using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace FishGame.Storage
{
    [BsonIgnoreExtraElements]
    public class MongoMatchDocument
    {
        [BsonId]
        public ObjectId Id { get; set; }

        [BsonElement("match_id")]
        public string MatchId { get; set; } = string.Empty;

        [BsonElement("room_id")]
        public int RoomId { get; set; }

        [BsonElement("started_at")]
        public DateTime StartedAt { get; set; }

        [BsonElement("ended_at")]
        public DateTime EndedAt { get; set; }

        [BsonElement("duration_seconds")]
        public double DurationSeconds { get; set; }

        [BsonElement("players")]
        public List<MongoPlayerEntry> Players { get; set; } = new();

        [BsonElement("events")]
        public List<MongoEventEntry> Events { get; set; } = new();

        public static MongoMatchDocument From(MatchSaveData data)
        {
            return new MongoMatchDocument
            {
                MatchId = data.MatchId,
                RoomId = data.RoomId,
                StartedAt = data.StartedAt.ToUniversalTime(),
                EndedAt = data.EndedAt.ToUniversalTime(),
                DurationSeconds = (data.EndedAt - data.StartedAt).TotalSeconds,
                Players = data.Players.Select(p => new MongoPlayerEntry
                {
                    UserId = p.UserId,
                    Nickname = p.Nickname,
                    FinalScore = p.FinalScore,
                    MaxScore = p.MaxScore,
                    Kills = p.Kills,
                    Deaths = p.Deaths,
                    ItemsEaten = p.ItemsEaten,
                    Rank = p.RankInRoom,
                    IsWinner = p.IsWinner,
                    Status = p.Status
                }).ToList(),
                Events = data.Events.Select(e => new MongoEventEntry
                {
                    T = Math.Round(e.ElapsedSeconds, 2),
                    Type = e.EventType,
                    Actor = e.Actor,
                    Target = e.Target,
                    ScoreValue = e.ScoreValue,
                    CurrentScore = e.CurrentScore
                }).ToList()
            };
        }
    }

    [BsonIgnoreExtraElements]
    public class MongoPlayerEntry
    {
        [BsonElement("user_id")]
        public int UserId { get; set; }

        [BsonElement("nickname")]
        public string Nickname { get; set; } = string.Empty;

        [BsonElement("final_score")]
        public int FinalScore { get; set; }

        [BsonElement("max_score")]
        public int MaxScore { get; set; }

        [BsonElement("kills")]
        public int Kills { get; set; }

        [BsonElement("deaths")]
        public int Deaths { get; set; }

        [BsonElement("items_eaten")]
        public int ItemsEaten { get; set; }

        [BsonElement("rank")]
        public int Rank { get; set; }

        [BsonElement("is_winner")]
        public bool IsWinner { get; set; }

        [BsonElement("status")]
        public string Status { get; set; } = "Normal";
    }

    [BsonIgnoreExtraElements]
    public class MongoEventEntry
    {
        [BsonElement("t")]
        public double T { get; set; }

        [BsonElement("type")]
        public string Type { get; set; } = string.Empty;

        [BsonElement("actor")]
        public string Actor { get; set; } = string.Empty;

        [BsonElement("target"), BsonIgnoreIfNull]
        public string? Target { get; set; }

        [BsonElement("score_val"), BsonIgnoreIfNull]
        public int? ScoreValue { get; set; }

        [BsonElement("curr_score"), BsonIgnoreIfNull]
        public int? CurrentScore { get; set; }
    }

    /// <summary>
    /// MongoDB 문서 DB 관리자
    /// (매치별 상세 이벤트 타임라인 문서 저장)
    /// </summary>
    public static class MongoManager
    {
        public const string DB_NAME = "fishgame_db";
        public const string COLLECTION_NAME = "match_logs";

        private static IMongoDatabase? _db;

        public static bool IsAvailable => _db != null;
        public static IMongoCollection<MongoMatchDocument>? MatchLogs =>
            _db?.GetCollection<MongoMatchDocument>(COLLECTION_NAME);

        public static async Task<bool> ConnectAsync()
        {
            if (!DbConfig.IsLoaded)
            {
                DbConfig.LoadSettings();
            }

            try
            {
                var client = new MongoClient(DbConfig.MongoConfig);
                var db = client.GetDatabase(DB_NAME);

                // Ping 헬스체크
                await db.RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1));

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"[MongoDB] 연결 성공 — Database: {DB_NAME}");
                Console.ResetColor();

                _db = db;
                await EnsureIndexesAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[MongoDB] 연결 실패 ({ex.Message}) — MongoDB 없이 구동됩니다.");
                Console.ResetColor();
                return false;
            }
        }

        private static async Task EnsureIndexesAsync()
        {
            if (MatchLogs == null) return;

            try
            {
                // 1. match_id 유니크 인덱스
                var indexMatchId = new CreateIndexModel<MongoMatchDocument>(
                    Builders<MongoMatchDocument>.IndexKeys.Ascending(d => d.MatchId),
                    new CreateIndexOptions { Unique = true, Name = "idx_match_id" }
                );

                // 2. 플레이어별 최근 판 인덱스
                var indexPlayer = new CreateIndexModel<MongoMatchDocument>(
                    Builders<MongoMatchDocument>.IndexKeys
                        .Ascending("players.nickname")
                        .Descending(d => d.EndedAt),
                    new CreateIndexOptions { Name = "idx_player_ended" }
                );

                await MatchLogs.Indexes.CreateManyAsync(new[] { indexMatchId, indexPlayer });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MongoDB 인덱스 생성 에러] {ex.Message}");
            }
        }

        public static async Task<bool> SaveMatchLogAsync(MatchSaveData data)
        {
            if (!IsAvailable || MatchLogs == null) return false;

            try
            {
                var doc = MongoMatchDocument.From(data);
                await MatchLogs.InsertOneAsync(doc);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[MongoDB 매치 로그 저장 에러] {ex.Message}");
                return false;
            }
        }
    }
}
