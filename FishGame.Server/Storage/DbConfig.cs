using System;
using System.IO;
using System.Text.Json;

namespace FishGame.Storage
{
    /// <summary>
    /// dbsettings.json 설정 로더
    /// (MySQL, Redis, MongoDB 연결 문자열 관리)
    /// </summary>
    public static class DbConfig
    {
        private const string SETTINGS_FILE = "dbsettings.json";
        private const string SAMPLE_FILE = "dbsettings.sample.json";

        public static string MySqlConnectionString { get; private set; } = "Server=127.0.0.1;Port=3306;Database=fishgame_db;User ID=root;Password=;Connection Timeout=3;";
        public static string RedisConfig { get; private set; } = "127.0.0.1:6379";
        public static string MongoConfig { get; private set; } = "mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=3000";

        public static bool IsLoaded { get; private set; }

        private class SettingsModel
        {
            public string? ConnectionString { get; set; }
            public string? Redis { get; set; }
            public string? Mongo { get; set; }
        }

        public static bool LoadSettings()
        {
            string targetPath = Path.Combine(AppContext.BaseDirectory, SETTINGS_FILE);

            // 1. 실행 경로에 dbsettings.json이 없으면 프로젝트 루트나 샘플 파일 탐색
            if (!File.Exists(targetPath))
            {
                string samplePath = Path.Combine(AppContext.BaseDirectory, SAMPLE_FILE);
                if (File.Exists(samplePath))
                {
                    targetPath = samplePath;
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine($"[DB 설정] {SETTINGS_FILE} 파일을 찾을 수 없어 기본 localhost 설정을 사용합니다.");
                    Console.ResetColor();
                    IsLoaded = true;
                    return true;
                }
            }

            try
            {
                string json = File.ReadAllText(targetPath);
                var settings = JsonSerializer.Deserialize<SettingsModel>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (!string.IsNullOrWhiteSpace(settings?.ConnectionString))
                    MySqlConnectionString = settings.ConnectionString;

                if (!string.IsNullOrWhiteSpace(settings?.Redis))
                    RedisConfig = settings.Redis;

                if (!string.IsNullOrWhiteSpace(settings?.Mongo))
                    MongoConfig = settings.Mongo;

                IsLoaded = true;
                Console.WriteLine($"[DB 설정] 설정 로드 완료 ({Path.GetFileName(targetPath)})");
                return true;
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[DB 설정] {SETTINGS_FILE} 파싱 실패: {ex.Message}");
                Console.ResetColor();
                IsLoaded = false;
                return false;
            }
        }
    }
}
