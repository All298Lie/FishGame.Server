using System;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Network;

namespace FishGame.Server
{
    internal class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("========================================");
            Console.WriteLine("       FishGame Dedicated Server        ");
            Console.WriteLine("========================================");

            var cts = new CancellationTokenSource();

            Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                Console.WriteLine("\n[서버] 종료 신호를 수신했습니다. 정리 중...");
                cts.Cancel();
            };

            var tcpServer = new TcpServer();

            try
            {
                Console.WriteLine("[서버] 서비스를 시작합니다. 종료하려면 Ctrl+C를 누르세요.\n");
                await tcpServer.StartAsync(cts.Token);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[서버 치명적 오류] {ex.Message}");
            }
            finally
            {
                tcpServer.Stop();
                Console.WriteLine("[서버] 정상적으로 종료되었습니다.");
            }
        }
    }
}
