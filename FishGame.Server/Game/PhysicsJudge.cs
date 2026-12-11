using System;
using FishGame.Network;

namespace FishGame.Game
{
    /// <summary>
    /// 서버 권위 물리 판정 엔진 (충돌, 크기 계산, 아이템 습득 및 30% 겹침 포식 판정)
    /// </summary>
    public static class PhysicsJudge
    {
        public const float BASE_PLAYER_RADIUS = 0.5f;   // 플레이어 기본 반경 (Scale 1.0 기준)
        public const float ITEM_RADIUS = 0.25f;          // 먹이 아이템 반경
        public const float REQUIRED_OVERLAP_RATIO = 0.30f; // 포식 판정에 필요한 최소 겹침 비율 (30%)

        /// <summary>
        /// 점수 기반 플레이어 외형 배율(Scale) 계산
        /// 기본 1점일 때 1.0배, 점수가 오를수록 비례하여 확대 (최대 5.0배)
        /// </summary>
        public static float CalculateScale(int score)
        {
            int safeScore = Math.Max(1, score);
            float scale = 1.0f + (safeScore - 1) * 0.01f;
            return Math.Clamp(scale, 1.0f, 5.0f);
        }

        /// <summary>
        /// 플레이어 유효 충돌 반경 계산
        /// </summary>
        public static float GetPlayerRadius(float scale)
        {
            return BASE_PLAYER_RADIUS * scale;
        }

        /// <summary>
        /// 플레이어와 먹이 아이템 간의 습득 충돌 판정
        /// </summary>
        public static bool CheckItemCollision(float playerX, float playerY, float playerScale, float itemX, float itemY, float itemRadius = ITEM_RADIUS)
        {
            float playerRadius = GetPlayerRadius(playerScale);
            float hitDistance = playerRadius + itemRadius;

            float dx = playerX - itemX;
            float dy = playerY - itemY;
            float distSq = dx * dx + dy * dy;

            return distSq <= (hitDistance * hitDistance);
        }

        /// <summary>
        /// 포식자 원과 피식자 원 사이의 교차 면적을 계산하여
        /// 피식자 면적 대비 겹침 비율(0.0 ~ 1.0)을 반환
        /// </summary>
        public static float CalculateOverlapRatio(float x1, float y1, float r1, float x2, float y2, float r2)
        {
            if (r1 <= 0 || r2 <= 0) return 0f;

            float dx = x1 - x2;
            float dy = y1 - y2;
            float d = MathF.Sqrt(dx * dx + dy * dy);

            // 1. 완전히 떨어져 있는 경우 (접촉 없음)
            if (d >= r1 + r2)
            {
                return 0f;
            }

            // 피식자의 전체 면적
            float preyArea = MathF.PI * r2 * r2;

            // 2. 피식자가 포식자 내부에 완전히 포함된 경우 (100% 겹침)
            if (d <= r1 - r2)
            {
                return 1.0f;
            }

            // 3. 포식자가 피식자 내부에 완전히 포함된 경우 (피식자가 더 큰 경우)
            if (d <= r2 - r1)
            {
                float predatorArea = MathF.PI * r1 * r1;
                return Math.Clamp(predatorArea / preyArea, 0f, 1f);
            }

            // 4. 부분적으로 교차하는 경우 (두 원의 교차 면적 적분 공식)
            float d1 = (d * d + r1 * r1 - r2 * r2) / (2f * d);
            float d2 = (d * d + r2 * r2 - r1 * r1) / (2f * d);

            float cosAlpha = Math.Clamp(d1 / r1, -1f, 1f);
            float cosBeta = Math.Clamp(d2 / r2, -1f, 1f);

            float alpha = 2f * MathF.Acos(cosAlpha);
            float beta = 2f * MathF.Acos(cosBeta);

            float area1 = 0.5f * r1 * r1 * (alpha - MathF.Sin(alpha));
            float area2 = 0.5f * r2 * r2 * (beta - MathF.Sin(beta));
            float totalOverlapArea = area1 + area2;

            float ratio = totalOverlapArea / preyArea;
            return Math.Clamp(ratio, 0f, 1f);
        }

        /// <summary>
        /// 두 플레이어 간의 포식 가능 여부 판정
        /// 조건: 둘 다 생존 상태, 포식자 점수 > 피식자 점수, 피식자 면적 대비 30% 이상 겹침
        /// </summary>
        public static bool CanEatPlayer(ClientSession predator, ClientSession prey, out float overlapRatio)
        {
            overlapRatio = 0f;

            if (!predator.IsAlive || !prey.IsAlive) return false;
            if (predator.PlayerId == prey.PlayerId) return false;

            // 점수가 엄격히 높은 플레이어만 포식 가능
            if (predator.Score <= prey.Score) return false;

            float rPredator = GetPlayerRadius(predator.Scale);
            float rPrey = GetPlayerRadius(prey.Scale);

            overlapRatio = CalculateOverlapRatio(predator.X, predator.Y, rPredator, prey.X, prey.Y, rPrey);

            return overlapRatio >= REQUIRED_OVERLAP_RATIO;
        }
    }
}
