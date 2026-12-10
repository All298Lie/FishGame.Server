using System.Net.Sockets;
using FishGame.Game;
using FishGame.Network;
using Xunit;

namespace FishGame.Tests
{
    public class PhysicsJudgeTests
    {
        [Fact]
        public void CalculateScale_ShouldReturnCorrectScaleBasedOnScore()
        {
            // 1점일 때 기본 1.0f
            Assert.Equal(1.0f, PhysicsJudge.CalculateScale(1));
            // 0점 이하 방어 클램핑 1.0f
            Assert.Equal(1.0f, PhysicsJudge.CalculateScale(0));
            Assert.Equal(1.0f, PhysicsJudge.CalculateScale(-10));

            // 101점일 때 2.0f (1.0 + 100 * 0.01)
            Assert.Equal(2.0f, PhysicsJudge.CalculateScale(101));

            // 300점일 때 3.99f
            Assert.Equal(3.99f, PhysicsJudge.CalculateScale(300), 2);

            // 500점 이상이어도 최대 5.0f로 클램핑
            Assert.Equal(5.0f, PhysicsJudge.CalculateScale(1000));
        }

        [Fact]
        public void CheckItemCollision_ShouldDetectHitWhenInsideRadius()
        {
            // 플레이어 반경: BASE 0.5 * Scale 1.0 = 0.5f
            // 아이템 반경: 0.25f
            // 총 유효 충돌 거리: 0.75f

            // 1. 접촉 거리 이내 (거리 0.5f) -> 충돌 true
            bool hitInside = PhysicsJudge.CheckItemCollision(
                playerX: 0f, playerY: 0f, playerScale: 1.0f,
                itemX: 0.5f, itemY: 0f, itemRadius: 0.25f);
            Assert.True(hitInside);

            // 2. 정확히 경계선 (거리 0.75f) -> 충돌 true
            bool hitBoundary = PhysicsJudge.CheckItemCollision(
                playerX: 0f, playerY: 0f, playerScale: 1.0f,
                itemX: 0.75f, itemY: 0f, itemRadius: 0.25f);
            Assert.True(hitBoundary);

            // 3. 거리 밖 (거리 1.0f) -> 충돌 false
            bool hitOutside = PhysicsJudge.CheckItemCollision(
                playerX: 0f, playerY: 0f, playerScale: 1.0f,
                itemX: 1.0f, itemY: 0f, itemRadius: 0.25f);
            Assert.False(hitOutside);
        }

        [Fact]
        public void CheckItemCollision_ShouldExpandHitDistanceWhenPlayerGrows()
        {
            // 플레이어 성장 (Scale 2.0 -> 플레이어 반경 1.0f)
            // 총 유효 충돌 거리: 1.0f + 0.25f = 1.25f

            // Scale 1.0일 때는 닿지 않던 거리 1.0f
            bool hitSmall = PhysicsJudge.CheckItemCollision(
                playerX: 0f, playerY: 0f, playerScale: 1.0f,
                itemX: 1.0f, itemY: 0f, itemRadius: 0.25f);
            Assert.False(hitSmall);

            // Scale 2.0으로 커지면 거리 1.0f에서 충돌 성공
            bool hitLarge = PhysicsJudge.CheckItemCollision(
                playerX: 0f, playerY: 0f, playerScale: 2.0f,
                itemX: 1.0f, itemY: 0f, itemRadius: 0.25f);
            Assert.True(hitLarge);
        }

        [Fact]
        public void CalculateOverlapRatio_ShouldReturnZeroWhenCompletelyApart()
        {
            float r1 = 1.0f;
            float r2 = 0.5f;
            // 두 원 중심 거리 3.0f (r1 + r2 = 1.5f보다 큼)
            float ratio = PhysicsJudge.CalculateOverlapRatio(0f, 0f, r1, 3.0f, 0f, r2);
            Assert.Equal(0f, ratio);
        }

        [Fact]
        public void CalculateOverlapRatio_ShouldReturnOneWhenPreyIsInsidePredator()
        {
            float r1 = 1.5f; // 포식자 반경
            float r2 = 0.5f; // 피식자 반경
            // 중심 거리 0.5f (d <= r1 - r2 = 1.0f 성립 -> 피식자가 포식자 안에 쏙 들어감)
            float ratio = PhysicsJudge.CalculateOverlapRatio(0f, 0f, r1, 0.5f, 0f, r2);
            Assert.Equal(1.0f, ratio);
        }

        [Fact]
        public void CanEatPlayer_ShouldEnforceScoreAndOverlapConditions()
        {
            using var dummySocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

            var predator = new ClientSession(dummySocket, 1)
            {
                Nickname = "Shark",
                Score = 50,
                Scale = PhysicsJudge.CalculateScale(50), // 1.49
                X = 0f,
                Y = 0f,
                IsAlive = true
            };

            var prey = new ClientSession(dummySocket, 2)
            {
                Nickname = "SmallFish",
                Score = 10,
                Scale = PhysicsJudge.CalculateScale(10), // 1.09
                X = 0.4f, // 포식자와 상당히 겹침
                Y = 0f,
                IsAlive = true
            };

            // 1. 점수 우위 + 30% 이상 겹침 -> 포식 성공 (true)
            bool canEat = PhysicsJudge.CanEatPlayer(predator, prey, out float overlapRatio);
            Assert.True(canEat);
            Assert.True(overlapRatio >= 0.30f);

            // 2. 점수가 같으면 포식 불가 (false)
            prey.Score = predator.Score;
            Assert.False(PhysicsJudge.CanEatPlayer(predator, prey, out _));

            // 3. 피식자의 점수가 더 높으면 포식자가 잡아먹힐 수 없음 (역전 불가)
            prey.Score = predator.Score + 10;
            Assert.False(PhysicsJudge.CanEatPlayer(predator, prey, out _));

            // 4. 사망한 플레이어는 포식할 수 없음
            prey.Score = 10;
            prey.IsAlive = false;
            Assert.False(PhysicsJudge.CanEatPlayer(predator, prey, out _));

            // 5. 살짝 스쳤을 때 (겹침 비율 30% 미만) -> 포식 불가 (false)
            prey.IsAlive = true;
            // 포식자 반경: 0.5 * 1.49 = 0.745
            // 피식자 반경: 0.5 * 1.09 = 0.545
            // 합 = 1.29. 중심 거리를 1.20으로 두면 아주 살짝만 겹침
            prey.X = 1.20f;
            bool canEatSlight = PhysicsJudge.CanEatPlayer(predator, prey, out float slightRatio);
            Assert.False(canEatSlight);
            Assert.True(slightRatio < 0.30f);
        }
    }
}
