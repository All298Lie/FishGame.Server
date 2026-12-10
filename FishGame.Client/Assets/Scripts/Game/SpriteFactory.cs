using UnityEngine;

namespace FishGame.Game
{
    /// <summary>
    /// 외부 이미지 파일 없이 코드로 2D 원/물고기/배경 스프라이트를 생성하는 팩토리
    /// (압축 해제 후 별도 에셋 임포트 없이 즉시 실행 가능)
    /// </summary>
    public static class SpriteFactory
    {
        private static Sprite _circleSprite;
        private static Sprite _squareSprite;
        private static Sprite _fishBodySprite;

        public static Sprite Circle
        {
            get
            {
                if (_circleSprite == null) _circleSprite = CreateCircle(64);
                return _circleSprite;
            }
        }

        public static Sprite Square
        {
            get
            {
                if (_squareSprite == null) _squareSprite = CreateSquare(16);
                return _squareSprite;
            }
        }

        public static Sprite FishBody
        {
            get
            {
                if (_fishBodySprite == null) _fishBodySprite = CreateFishBody(64, 48);
                return _fishBodySprite;
            }
        }

        private static Sprite CreateCircle(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            float center = size * 0.5f;
            float radius = center - 1f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - center;
                    float dy = y + 0.5f - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha = Mathf.Clamp01(radius - dist);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateFishBody(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;

            float cx = width * 0.45f;
            float cy = height * 0.5f;
            float rx = width * 0.42f;
            float ry = height * 0.42f;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f - cx) / rx;
                    float ny = (y + 0.5f - cy) / ry;
                    float dist = nx * nx + ny * ny;

                    float alpha = Mathf.Clamp01((1f - dist) * 20f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), height);
        }

        private static Sprite CreateSquare(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;

            Color[] pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();

            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
