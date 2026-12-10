using UnityEngine;

namespace FishGame.Game
{
    /// <summary>
    /// 맵 상에 배치되는 먹이 아이템 시각 오브젝트
    /// </summary>
    public class ItemView : MonoBehaviour
    {
        public int ItemId;
        public int ScoreValue = 1;

        private SpriteRenderer _renderer;
        private float _baseScale = 0.35f;

        public void Init(int itemId, float x, float y, int scoreValue = 1)
        {
            ItemId = itemId;
            ScoreValue = scoreValue;
            transform.position = new Vector3(x, y, 0f);

            _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = SpriteFactory.Circle;
            // 먹이 가치에 따라 색상 차별화 (기본: 노란색/골드)
            _renderer.color = scoreValue > 1 ? new Color(1f, 0.4f, 0.8f) : new Color(1f, 0.85f, 0.2f);
            _renderer.sortingOrder = 2;

            transform.localScale = Vector3.one * _baseScale;
        }

        private void Update()
        {
            // 은은하게 반짝이는 펄스 애니메이션
            float pulse = Mathf.Sin(Time.time * 5f + ItemId) * 0.04f;
            transform.localScale = Vector3.one * (_baseScale + pulse);
        }

        public void PlayEatenAndDestroy()
        {
            // 즉시 파괴
            Destroy(gameObject);
        }
    }
}
