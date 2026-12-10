namespace FishGame.Config
{
    public static class GameConfig
    {
        public const string DEFAULT_SERVER_IP = "127.0.0.1";
        public const int DEFAULT_TCP_PORT = 7777;
        public const int DEFAULT_UDP_PORT = 7778;

        // 맵 영역 경계
        public const float MAP_MIN_X = -9.0f;
        public const float MAP_MAX_X = 9.0f;
        public const float MAP_MIN_Y = -5.5f;
        public const float MAP_MAX_Y = 5.5f;

        // 보간 속도
        public const float POSITION_LERP_SPEED = 15f;
    }
}
