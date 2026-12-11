using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace FishGame.Logging
{
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warn = 2,
        Error = 3
    }

    public record LogEntry(
        DateTime Timestamp,
        LogLevel Level,
        string Message,
        Exception? Exception = null,
        TaskCompletionSource? FlushTcs = null
    );

    /// <summary>
    /// 고성능 논블로킹 파일 및 콘솔 로거 (Thread-safe, Channel 기반)
    /// 30fps 틱 루프나 소켓 수신 스레드가 파일 I/O로 인해 지연되지 않도록
    /// 백그라운드 단일 워커 태스크가 비동기로 콘솔 출력 및 파일 기록을 전담합니다.
    /// </summary>
    public static class Logger
    {
        public const string TIMESTAMP_FORMAT = "yyyy-MM-dd HH:mm:ss.fff";

        private static string _logDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
        private static LogLevel _consoleMinLevel = LogLevel.Info;
        private static LogLevel _fileMinLevel = LogLevel.Info;

        private static Channel<LogEntry>? _channel;
        private static Task? _workerTask;
        private static CancellationTokenSource? _cts;
        private static readonly object _initLock = new();
        private static bool _isInitialized;

        private static StreamWriter? _currentWriter;
        private static string? _currentDateString;
        private static string? _activeLogDir;

        public static string LogDirectory => _logDirectory;
        public static LogLevel ConsoleMinLevel => _consoleMinLevel;
        public static LogLevel FileMinLevel => _fileMinLevel;
        public static bool IsInitialized => _isInitialized;

        /// <summary>
        /// 로거 초기화 (로그 저장 폴더, 콘솔/파일 최소 출력 레벨 설정)
        /// </summary>
        public static void Init(string? logDirectory = null, LogLevel consoleLevel = LogLevel.Info, LogLevel fileLevel = LogLevel.Info)
        {
            lock (_initLock)
            {
                if (!string.IsNullOrWhiteSpace(logDirectory))
                {
                    if (_activeLogDir != null && _activeLogDir != logDirectory)
                    {
                        CloseCurrentWriter();
                    }
                    _logDirectory = logDirectory;
                }

                _consoleMinLevel = consoleLevel;
                _fileMinLevel = fileLevel;

                if (_isInitialized)
                {
                    return;
                }

                _channel = Channel.CreateUnbounded<LogEntry>(new UnboundedChannelOptions
                {
                    SingleReader = true,
                    SingleWriter = false
                });

                _cts = new CancellationTokenSource();
                _workerTask = Task.Run(() => ProcessQueueAsync(_channel.Reader, _cts.Token));
                _isInitialized = true;
            }
        }

        public static void Debug(string message)
        {
            Enqueue(LogLevel.Debug, message);
        }

        public static void Info(string message)
        {
            Enqueue(LogLevel.Info, message);
        }

        public static void Warn(string message, Exception? ex = null)
        {
            Enqueue(LogLevel.Warn, message, ex);
        }

        public static void Error(string message, Exception? ex = null)
        {
            Enqueue(LogLevel.Error, message, ex);
        }

        private static void Enqueue(LogLevel level, string message, Exception? ex = null)
        {
            if (!_isInitialized)
            {
                Init();
            }

            var entry = new LogEntry(DateTime.Now, level, message, ex);

            if (_channel != null && !_channel.Writer.TryWrite(entry))
            {
                // 채널 닫힘 또는 예외적 상황 시 폴백 동기 출력
                WriteToConsole(entry);
            }
        }

        /// <summary>
        /// 백그라운드 큐 처리 워커 루프
        /// </summary>
        private static async Task ProcessQueueAsync(ChannelReader<LogEntry> reader, CancellationToken ct)
        {
            try
            {
                while (await reader.WaitToReadAsync(ct))
                {
                    while (reader.TryRead(out var entry))
                    {
                        if (entry.FlushTcs != null)
                        {
                            await FlushCurrentWriterAsync();
                            entry.FlushTcs.TrySetResult();
                            continue;
                        }

                        ProcessEntry(entry);
                    }
                    await FlushCurrentWriterAsync();
                }
            }
            catch (OperationCanceledException)
            {
                // 정상 취소 시 큐에 남은 항목 모두 배출
                while (reader.TryRead(out var entry))
                {
                    if (entry.FlushTcs != null)
                    {
                        entry.FlushTcs.TrySetResult();
                        continue;
                    }
                    ProcessEntry(entry);
                }
            }
            finally
            {
                CloseCurrentWriter();
            }
        }

        private static void ProcessEntry(LogEntry entry)
        {
            // 1. 콘솔 출력
            if (entry.Level >= _consoleMinLevel)
            {
                WriteToConsole(entry);
            }

            // 2. 파일 저장
            if (entry.Level >= _fileMinLevel)
            {
                WriteToFile(entry);
            }
        }

        private static void WriteToConsole(LogEntry entry)
        {
            var prevColor = Console.ForegroundColor;
            Console.ForegroundColor = GetColorForLevel(entry.Level);

            string formatted = FormatLog(entry);
            Console.WriteLine(formatted);

            if (entry.Exception != null)
            {
                Console.WriteLine($"[{entry.Timestamp.ToString(TIMESTAMP_FORMAT)}] [EXCEPTION] {entry.Exception}");
            }

            Console.ForegroundColor = prevColor;
        }

        private static void WriteToFile(LogEntry entry)
        {
            try
            {
                EnsureWriter(entry.Timestamp);

                if (_currentWriter != null)
                {
                    string formatted = FormatLog(entry);
                    _currentWriter.WriteLine(formatted);

                    if (entry.Exception != null)
                    {
                        _currentWriter.WriteLine($"[{entry.Timestamp.ToString(TIMESTAMP_FORMAT)}] [EXCEPTION] {entry.Exception}");
                    }
                }
            }
            catch
            {
                // 파일 I/O 오류로 인해 서버 로직이 크래시되지 않도록 격리
            }
        }

        public static string FormatLog(LogEntry entry)
        {
            string timeStr = entry.Timestamp.ToString(TIMESTAMP_FORMAT);
            string levelStr = entry.Level switch
            {
                LogLevel.Debug => "DEBUG",
                LogLevel.Info => "INFO ",
                LogLevel.Warn => "WARN ",
                LogLevel.Error => "ERROR",
                _ => entry.Level.ToString().ToUpper()
            };

            return $"[{timeStr}] [{levelStr}] {entry.Message}";
        }

        private static void EnsureWriter(DateTime now)
        {
            string dateStr = now.ToString("yyyy-MM-dd");

            if (_currentWriter != null && _currentDateString == dateStr && _activeLogDir == _logDirectory)
            {
                return;
            }

            CloseCurrentWriter();

            if (!Directory.Exists(_logDirectory))
            {
                Directory.CreateDirectory(_logDirectory);
            }

            string filePath = Path.Combine(_logDirectory, $"server_{dateStr}.log");
            var fs = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            _currentWriter = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
            _currentDateString = dateStr;
            _activeLogDir = _logDirectory;
        }

        private static async Task FlushCurrentWriterAsync()
        {
            if (_currentWriter != null)
            {
                try
                {
                    await _currentWriter.FlushAsync();
                }
                catch
                {
                    // 무시
                }
            }
        }

        private static void CloseCurrentWriter()
        {
            if (_currentWriter != null)
            {
                try
                {
                    _currentWriter.Flush();
                    _currentWriter.Dispose();
                }
                catch
                {
                    // 무시
                }
                finally
                {
                    _currentWriter = null;
                    _currentDateString = null;
                    _activeLogDir = null;
                }
            }
        }

        private static ConsoleColor GetColorForLevel(LogLevel level)
        {
            return level switch
            {
                LogLevel.Debug => ConsoleColor.DarkGray,
                LogLevel.Info => ConsoleColor.Green,
                LogLevel.Warn => ConsoleColor.Yellow,
                LogLevel.Error => ConsoleColor.Red,
                _ => ConsoleColor.White
            };
        }

        /// <summary>
        /// 현재 큐에 대기 중인 모든 로그를 파일에 기록 완료할 때까지 대기
        /// </summary>
        public static async Task FlushAsync()
        {
            if (!_isInitialized || _channel == null) return;

            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var flushEntry = new LogEntry(DateTime.Now, LogLevel.Debug, string.Empty, null, tcs);

            if (_channel.Writer.TryWrite(flushEntry))
            {
                await tcs.Task;
            }
            else
            {
                await FlushCurrentWriterAsync();
            }
        }

        /// <summary>
        /// 서버 종료 시 호출: 대기 중인 모든 로그를 비우고 파일 핸들 해제
        /// </summary>
        public static async Task ShutdownAsync()
        {
            lock (_initLock)
            {
                if (!_isInitialized) return;
                _isInitialized = false;
            }

            if (_channel != null)
            {
                _channel.Writer.Complete();
            }

            if (_workerTask != null)
            {
                try
                {
                    await _workerTask;
                }
                catch
                {
                    // 무시
                }
            }

            CloseCurrentWriter();
        }
    }
}
