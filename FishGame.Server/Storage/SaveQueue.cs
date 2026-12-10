using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace FishGame.Storage
{
    /// <summary>
    /// 매치 결과 비동기 배치 저장 큐 (8주차 핵심 주제)
    /// 게임 틱 루프가 DB I/O 지연으로 멈추지 않도록 백그라운드 Channel 워커로 분리
    /// </summary>
    public static class SaveQueue
    {
        private const int MAX_TRY = 3;
        private const int RETRY_DELAY_MS = 2000;

        private static readonly Channel<MatchSaveData> _channel = Channel.CreateUnbounded<MatchSaveData>();

        private static int _pending;
        private static long _saved;
        private static long _failed;

        public static int Pending => Volatile.Read(ref _pending);
        public static long Saved => Interlocked.Read(ref _saved);
        public static long Failed => Interlocked.Read(ref _failed);

        /// <summary>
        /// 틱 루프에서 게임 종료 시 호출 (논블로킹, 0.1ms 미만)
        /// </summary>
        public static void Enqueue(MatchSaveData matchData)
        {
            Interlocked.Increment(ref _pending);
            _channel.Writer.TryWrite(matchData);
        }

        /// <summary>
        /// 서버 시작 시 구동되는 백그라운드 저장 작업자
        /// </summary>
        public static async Task RunAsync(CancellationToken ct)
        {
            Console.WriteLine("[SaveQueue] 비동기 전적 저장 워커 가동 완료");

            try
            {
                await foreach (var match in _channel.Reader.ReadAllAsync(ct))
                {
                    bool isSuccess = false;

                    for (int attempt = 1; attempt <= MAX_TRY && !isSuccess; attempt++)
                    {
                        try
                        {
                            // 1. [MySQL] 전적 및 유저 누적 통계 트랜잭션 저장 (8주차)
                            if (MySqlManager.IsAvailable)
                            {
                                await MySqlManager.SaveMatchRecordsAsync(match);
                            }

                            // 2. [Redis] 실시간 랭킹 순위표 Sorted Set 갱신 (9주차)
                            if (RedisManager.IsAvailable)
                            {
                                foreach (var p in match.Players)
                                {
                                    if (!string.IsNullOrWhiteSpace(p.Nickname))
                                    {
                                        await RedisManager.UpdateScoreAsync(p.Nickname, p.FinalScore);
                                    }
                                }
                            }

                            // 3. [MongoDB] 매치 상세 타임라인 BSON 로그 문서 저장 (10주차)
                            if (MongoManager.IsAvailable)
                            {
                                await MongoManager.SaveMatchLogAsync(match);
                            }

                            Console.ForegroundColor = ConsoleColor.Green;
                            Console.WriteLine($"[SaveQueue] 📦 매치 전적 저장 완료 (MatchId: {match.MatchId}, 참가자: {match.Players.Count}명, 이벤트: {match.Events.Count}건)");
                            Console.ResetColor();

                            Interlocked.Increment(ref _saved);
                            isSuccess = true;
                        }
                        catch (Exception ex)
                        {
                            Console.ForegroundColor = ConsoleColor.Yellow;
                            Console.WriteLine($"[SaveQueue] 매치 저장 실패 ({attempt}/{MAX_TRY}): {ex.Message}");
                            Console.ResetColor();

                            if (attempt < MAX_TRY)
                            {
                                await Task.Delay(RETRY_DELAY_MS, ct);
                            }
                        }
                    }

                    if (!isSuccess)
                    {
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine($"[SaveQueue 실패] MatchId {match.MatchId}의 전적 저장을 끝내 완료하지 못했습니다.");
                        Console.ResetColor();
                        Interlocked.Increment(ref _failed);
                    }

                    Interlocked.Decrement(ref _pending);
                }
            }
            catch (OperationCanceledException)
            {
                // 정상 종료
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SaveQueue 치명적 에러] {ex.Message}");
            }
        }
    }
}
