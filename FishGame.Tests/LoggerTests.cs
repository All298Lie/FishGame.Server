using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FishGame.Logging;
using Xunit;

namespace FishGame.Tests
{
    [Collection("LoggerTests")]
    public class LoggerTests : IAsyncLifetime
    {
        private string _testLogDir = string.Empty;

        public Task InitializeAsync()
        {
            _testLogDir = Path.Combine(Path.GetTempPath(), "FishGameLogs_" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(_testLogDir))
            {
                Directory.Delete(_testLogDir, true);
            }
            return Task.CompletedTask;
        }

        public async Task DisposeAsync()
        {
            try
            {
                await Logger.ShutdownAsync();
                if (Directory.Exists(_testLogDir))
                {
                    Directory.Delete(_testLogDir, true);
                }
            }
            catch
            {
                // 무시
            }
        }

        private static async Task<string> ReadLogContentAsync(string filePath)
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            return await reader.ReadToEndAsync();
        }

        private static async Task<List<string>> ReadLogLinesAsync(string filePath)
        {
            var lines = new List<string>();
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            while (await reader.ReadLineAsync() is { } line)
            {
                lines.Add(line);
            }
            return lines;
        }

        [Fact]
        public void FormatLog_ShouldContain_PreciseTimestampAndLevel()
        {
            // Arrange
            var testTime = new DateTime(2026, 12, 11, 15, 30, 45, 123);
            var entry = new LogEntry(testTime, LogLevel.Error, "테스트 에러 메시지");

            // Act
            string formatted = Logger.FormatLog(entry);

            // Assert: [2026-12-11 15:30:45.123] [ERROR] 테스트 에러 메시지
            Assert.Contains("[2026-12-11 15:30:45.123]", formatted);
            Assert.Contains("[ERROR]", formatted);
            Assert.Contains("테스트 에러 메시지", formatted);
        }

        [Fact]
        public async Task FileLogging_ShouldCreateLogFile_AndWriteTimestampAndException()
        {
            // Arrange
            await Logger.ShutdownAsync();
            Logger.Init(_testLogDir, LogLevel.Debug, LogLevel.Debug);

            var ex = new InvalidOperationException("DB 접속 실패 시뮬레이션");

            // Act
            Logger.Info("서버 초기화 시작");
            Logger.Warn("경고 테스트");
            Logger.Error("치명적 에러 발생", ex);

            await Logger.FlushAsync();

            // Assert
            string expectedFile = Path.Combine(_testLogDir, $"server_{DateTime.Now:yyyy-MM-dd}.log");
            Assert.True(File.Exists(expectedFile), $"로그 파일이 존재해야 합니다: {expectedFile}");

            string content = await ReadLogContentAsync(expectedFile);

            // 타임스탬프 정규식: [YYYY-MM-DD HH:mm:ss.fff]
            var timestampRegex = new Regex(@"\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}\]");
            Assert.True(timestampRegex.IsMatch(content), "로그에 yyyy-MM-dd HH:mm:ss.fff 포맷의 타임스탬프가 포함되어야 합니다.");

            Assert.Contains("[INFO ] 서버 초기화 시작", content);
            Assert.Contains("[WARN ] 경고 테스트", content);
            Assert.Contains("[ERROR] 치명적 에러 발생", content);
            Assert.Contains("InvalidOperationException: DB 접속 실패 시뮬레이션", content);
        }

        [Fact]
        public async Task MultiThreaded_ConcurrentLogging_ShouldBeThreadSafe()
        {
            // Arrange
            await Logger.ShutdownAsync();
            Logger.Init(_testLogDir, LogLevel.Info, LogLevel.Info);

            const int workerCount = 10;
            const int logsPerWorker = 50;

            // Act
            var tasks = new Task[workerCount];
            for (int i = 0; i < workerCount; i++)
            {
                int workerId = i;
                tasks[i] = Task.Run(() =>
                {
                    for (int j = 0; j < logsPerWorker; j++)
                    {
                        Logger.Error($"워커 #{workerId} 에러 #{j}");
                    }
                });
            }

            await Task.WhenAll(tasks);
            await Logger.FlushAsync();

            // Assert
            string expectedFile = Path.Combine(_testLogDir, $"server_{DateTime.Now:yyyy-MM-dd}.log");
            Assert.True(File.Exists(expectedFile));

            var lines = await ReadLogLinesAsync(expectedFile);
            // 최소 워커수 * 로그수 만큼의 라인이 파일에 기록되어야 함
            Assert.True(lines.Count >= workerCount * logsPerWorker, $"기록된 라인 수: {lines.Count}, 기대치: {workerCount * logsPerWorker}");
        }
    }
}
