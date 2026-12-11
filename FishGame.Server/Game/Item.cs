using System;

namespace FishGame.Game
{
    /// <summary>
    /// 맵 상에 스폰되는 먹이 아이템
    /// </summary>
    public class Item
    {
        public int ItemId { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public int ScoreValue { get; set; } = 1;
        public float Radius { get; set; } = 0.25f;
        public bool IsActive { get; set; } = true;
        public long RespawnTick { get; set; } = 0;

        public Item(int itemId, float x, float y, int scoreValue = 1, float radius = 0.25f)
        {
            ItemId = itemId;
            X = x;
            Y = y;
            ScoreValue = scoreValue;
            Radius = radius;
            IsActive = true;
        }
    }
}
