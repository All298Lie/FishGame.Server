using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Protocol;
using UnityEngine;

namespace FishGame.Network
{
    /// <summary>
    /// UDP 실시간 위치 동기화 클라이언트 (초저지연 유영 이동 및 30fps STATE 수신)
    /// </summary>
    public class UdpNetworkClient
    {
        private Socket _socket;
        private IPEndPoint _serverEndPoint;
        private CancellationTokenSource _cts;
        private bool _isRunning;

        private int _playerId;
        private int _seq;

        public bool IsRunning => _isRunning;

        // 메인 스레드로 넘길 최신 상태 큐
        private readonly ConcurrentQueue<List<UdpPacket.PlayerState>> _stateQueue = new();

        public event Action<List<UdpPacket.PlayerState>> OnStateReceived;

        public void Start(string ip, int port, int playerId)
        {
            if (_isRunning) Stop();

            _playerId = playerId;
            _seq = 0;

            try
            {
                _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                _socket.Bind(new IPEndPoint(IPAddress.Any, 0)); // OS로부터 로컬 가용 포트 동적 할당

                // Windows ICMP 포트 언리처블 에러 무시 (서버 재시작 시 소켓 리셋 방어)
                IgnoreServerDownError();

                _serverEndPoint = new IPEndPoint(IPAddress.Parse(ip), port);
                _isRunning = true;
                _cts = new CancellationTokenSource();

                Debug.Log($"[UDP] 클라이언트 시작 완료 (PlayerId: {playerId}, LocalPort: {((IPEndPoint)_socket.LocalEndPoint).Port})");

                _ = Task.Run(ReceiveLoopAsync, _cts.Token);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UDP] 소켓 초기화 실패: {ex.Message}");
                _isRunning = false;
            }
        }

        private void IgnoreServerDownError()
        {
            if (_socket == null) return;
            try
            {
                const int SIO_UDP_CONNRESET = -1744830452; // 0x9800000C
                _socket.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);
            }
            catch { }
        }

        /// <summary>
        /// 서버로 이동 좌표 및 각도 패킷 전송 (MOVE|PlayerId|seq|X|Y|Angle)
        /// </summary>
        public void SendMove(float x, float y, float angle = 0f)
        {
            if (!_isRunning || _socket == null || _serverEndPoint == null) return;

            try
            {
                _seq++;
                string msg = UdpPacket.FormatMove(_playerId, _seq, x, y, angle);
                byte[] data = Encoding.UTF8.GetBytes(msg);
                _socket.SendTo(data, _serverEndPoint);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UDP MOVE 전송 실패] {ex.Message}");
            }
        }

        private async Task ReceiveLoopAsync()
        {
            byte[] buffer = new byte[4096];
            EndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);

            try
            {
                while (_isRunning && !_cts.IsCancellationRequested)
                {
                    var result = await _socket.ReceiveFromAsync(
                        new ArraySegment<byte>(buffer), SocketFlags.None, remoteEp);

                    if (result.ReceivedBytes <= 0) continue;

                    string msg = Encoding.UTF8.GetString(buffer, 0, result.ReceivedBytes);

                    var states = new List<UdpPacket.PlayerState>();
                    if (UdpPacket.TryParseState(msg, states))
                    {
                        _stateQueue.Enqueue(states);
                    }
                }
            }
            catch (SocketException) { }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UDP 수신 에러] {ex.Message}");
            }
        }

        /// <summary>
        /// MonoBehaviour의 Update()에서 호출하여 가장 최신 수신 상태를 이벤트로 발행
        /// </summary>
        public void Update()
        {
            List<UdpPacket.PlayerState> latest = null;

            // 큐에 쌓인 이전 틱 프레임을 비우고 가장 최신 스냅샷만 취득
            while (_stateQueue.TryDequeue(out var snapshot))
            {
                latest = snapshot;
            }

            if (latest != null)
            {
                OnStateReceived?.Invoke(latest);
            }
        }

        public void Stop()
        {
            if (!_isRunning) return;
            _isRunning = false;

            _cts?.Cancel();
            try { _socket?.Close(); } catch { }
            Debug.Log("[UDP] 클라이언트 정지");
        }
    }
}
