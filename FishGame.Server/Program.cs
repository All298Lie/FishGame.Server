using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Logging;
using FishGame.Network;
using FishGame.Storage;

namespace FishGame.Server
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            // 로거 초기화 (실행 경로/logs 폴더에 파일 기록, 시간 포함)
            Logger.Init();

            Logger.Info("========================================");
            Logger.Info("       FishGame Dedicated Server        ");
            Logger.Info("========================================");

            var cts = new CancellationTokenSource();

            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                Logger.Info("[서버] 종료 신호를 수신했습니다. 정리 중...");
                cts.Cancel();
            };

            // 1. Storage 계층 (MySQL, Redis, MongoDB) 헬스체크 및 연결
            Logger.Info("[초기화] 데이터베이스 및 캐시 연결 점검 중...");
            DbConfig.LoadSettings();
            await MySqlManager.CheckAsync();
            await RedisManager.ConnectAsync();
            await MongoManager.ConnectAsync();
            Logger.Info("----------------------------------------");

            var tcpServer = new TcpServer();
            var udpServer = new UdpServer();

            try
            {
                Logger.Info("[서버] 서비스를 시작합니다. 종료하려면 Ctrl+C를 누르세요.\n");

                // TCP 서버, UDP 서버, 비동기 전적 저장 큐 동시 가동
                var tcpTask = tcpServer.StartAsync(cts.Token);
                var udpTask = udpServer.StartAsync(cts.Token);
                var saveQueueTask = SaveQueue.RunAsync(cts.Token);

                await Task.WhenAll(tcpTask, udpTask, saveQueueTask);
            }
            catch (OperationCanceledException)
            {
                // 정상 종료
            }
            catch (Exception ex)
            {
                Logger.Error($"[서버 치명적 오류] {ex.Message}", ex);
            }
            finally
            {
                tcpServer.Stop();
                udpServer.Stop();
                Logger.Info("[서버] 정상적으로 종료되었습니다.");
                await Logger.ShutdownAsync();
            }
        }
    }
}
