using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Game;
using FishGame.Logging;

namespace FishGame.Network
{
    /// <summary>
    /// 포트 7777에서 클라이언트의 TCP 연결 요청을 대기하고 수락하는 리스너 서버
    /// </summary>
    public class TcpServer
    {
        public const int TCP_PORT = 7777;

        private Socket? _listener;
        private bool _isRunning;

        public async Task StartAsync(CancellationToken ct = default)
        {
            _listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            _listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _listener.Bind(new IPEndPoint(IPAddress.Any, TCP_PORT));
            _listener.Listen(100);

            _isRunning = true;
            Logger.Info($"[TCP 서버] 포트 {TCP_PORT}번에서 클라이언트 연결을 기다립니다...");

            try
            {
                while (_isRunning && !ct.IsCancellationRequested)
                {
                    Socket clientSocket = await _listener.AcceptAsync(ct);

                    int playerId = SessionManager.Instance.IssuePlayerId();
                    var session = new ClientSession(clientSocket, playerId);
                    SessionManager.Instance.Register(session);

                    // 각 클라이언트의 비동기 수신 루프를 독립 Task로 실행 (Fire-and-forget)
                    _ = Task.Run(() => session.RunAsync(), ct);
                }
            }
            catch (OperationCanceledException)
            {
                // 정상 취소
            }
            catch (Exception ex)
            {
                if (_isRunning)
                {
                    Logger.Error($"[TCP 서버 에러] {ex.Message}", ex);
                }
            }
            finally
            {
                Stop();
            }
        }

        public void Stop()
        {
            if (!_isRunning) return;
            _isRunning = false;

            try
            {
                _listener?.Close();
            }
            catch { }

            Logger.Info("[TCP 서버] 리스너가 종료되었습니다.");
        }
    }
}
