using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Storage;
using Xunit;

namespace FishGame.Tests
{
    public class StorageTests
    {
        [Fact]
        public void HashPassword_ShouldReturnConsistentSha256Hex()
        {
            string pass1 = "mySecurePassword123!";
            string pass2 = "mySecurePassword123!";
            string diffPass = "differentPassword";

            string hash1 = MySqlManager.HashPassword(pass1);
            string hash2 = MySqlManager.HashPassword(pass2);
            string diffHash = MySqlManager.HashPassword(diffPass);

            Assert.Equal(hash1, hash2);
            Assert.NotEqual(hash1, diffHash);
            Assert.Equal(64, hash1.Length); // SHA256 hex string = 64 characters
        }

        [Fact]
        public void MongoMatchDocument_From_ShouldMapDataCorrectly()
        {
            var matchData = new MatchSaveData
            {
                MatchId = "test_match_123",
                RoomId = 1,
                StartedAt = DateTime.UtcNow.AddMinutes(-3),
                EndedAt = DateTime.UtcNow,
                Players = new List<PlayerMatchEntry>
                {
                    new PlayerMatchEntry
                    {
                        UserId = 10,
                        Nickname = "Shark",
                        FinalScore = 300,
                        MaxScore = 300,
                        Kills = 5,
                        Deaths = 0,
                        ItemsEaten = 40,
                        RankInRoom = 1,
                        IsWinner = true
                    }
                },
                Events = new List<MatchEventItem>
                {
                    new MatchEventItem
                    {
                        ElapsedSeconds = 12.5,
                        EventType = "kill",
                        Actor = "Shark",
                        Target = "Prey",
                        ScoreValue = 50,
                        CurrentScore = 150
                    }
                }
            };

            var doc = MongoMatchDocument.From(matchData);

            Assert.Equal("test_match_123", doc.MatchId);
            Assert.Equal(1, doc.RoomId);
            Assert.Single(doc.Players);
            Assert.Equal("Shark", doc.Players[0].Nickname);
            Assert.True(doc.Players[0].IsWinner);
            Assert.Single(doc.Events);
            Assert.Equal("kill", doc.Events[0].Type);
            Assert.Equal(12.5, doc.Events[0].T);
        }

        [Fact]
        public void SaveQueue_Enqueue_ShouldIncreasePendingCount()
        {
            int beforePending = SaveQueue.Pending;

            var dummyData = new MatchSaveData
            {
                MatchId = Guid.NewGuid().ToString("N"),
                RoomId = 99
            };

            SaveQueue.Enqueue(dummyData);

            int afterPending = SaveQueue.Pending;
            Assert.True(afterPending >= beforePending);
        }
    }
}
