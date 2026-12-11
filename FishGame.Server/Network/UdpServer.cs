using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Game;
using FishGame.Logging;
using FishGame.Protocol;

namespace FishGame.Network
{
    /// <summary>
    /// 포트 7778에서 실시간 이동 동기화를 전담하는 UDP 서버
    /// - 클라이언트 MOVE 패킷 수신 및 순서 역전 방어
    /// - 30fps(약 33ms) 주기로 전체 접속자 위치 STATE 브로드캐스트
    /// </summary>
    public class UdpServer
    {
        public const int UDP_PORT = 7778;
        private const int TICK_MS = 33; // 약 30fps

        private Socket? _socket;
        private bool _isRunning;

        public async Task StartAsync(CancellationToken ct = default)
        {
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _socket.Bind(new IPEndPoint(IPAddress.Any, UDP_PORT));

            _isRunning = true;
            Logger.Info($"[UDP 서버] 포트 {UDP_PORT}번에서 실시간 위치 패킷을 대기합니다 (30fps 브로드캐스트)...");

            // 수신 루프는 별도 백그라운드 태스크로 구동
            _ = Task.Run(() => ReceiveLoopAsync(ct), ct);

            // 브로드캐스트 루프 구동
            await BroadcastLoopAsync(ct);
        }

        // ============================================================
        // 1. UDP 수신 루프 (Receive Loop)
        // ============================================================
        private async Task ReceiveLoopAsync(CancellationToken ct)
        {
            byte[] buffer = new byte[1024];
            EndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);

            while (_isRunning && !ct.IsCancellationRequested)
            {
                try
                {
                    SocketReceiveFromResult result = await _socket!.ReceiveFromAsync(
                        new ArraySegment<byte>(buffer),
                        SocketFlags.None,
                        remoteEp);

                    if (result.ReceivedBytes <= 0) continue;

                    string msg = Encoding.UTF8.GetString(buffer, 0, result.ReceivedBytes);
                    HandlePacket(msg, result.RemoteEndPoint);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (_isRunning)
                    {
                        Logger.Error($"[UDP 수신 에러] {ex.Message}", ex);
                    }
                }
            }
        }

        /// <summary>
        /// 수신된 MOVE 패킷 처리
        /// 포맷: MOVE|플레이어ID|시퀀스(seq)|X|Y|Angle
        /// </summary>
        private void HandlePacket(string msg, EndPoint from)
        {
            if (!UdpPacket.TryParseMove(msg, out int playerId, out int seq, out float x, out float y, out float angle))
            {
                return;
            }

            // TCP로 접속한 세션 조회
            ClientSession? session = SessionManager.Instance.Find(playerId);
            if (session == null) return; // 미인증/미접속 유저의 UDP 패킷 무시

            // 첫 번째 UDP 패킷 수신 시 클라이언트의 UDP 주소 등록
            if (session.UdpEndPoint == null)
            {
                session.UdpEndPoint = from;
                Logger.Info($"[UDP 주소 등록] PlayerId:{playerId} ({session.Nickname}) -> {from}");
            }

            // 오래된 패킷 버리기 (UDP 순서 역전 방어)
            if (seq <= session.LastSeq)
            {
                return;
            }

            // 최신 좌표 및 회전각 갱신
            session.LastSeq = seq;
            session.X = x;
            session.Y = y;
            session.Angle = angle;
        }

        // ============================================================
        // 2. 30fps 위치 브로드캐스트 루프 (Room-based Broadcast Loop)
        // ============================================================
        private async Task BroadcastLoopAsync(CancellationToken ct)
        {
            var statesBuffer = new List<UdpPacket.PlayerState>(16);

            while (_isRunning && !ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TICK_MS, ct);

                    var rooms = RoomManager.Instance.GetAllRooms();
                    if (rooms.Count == 0) continue;

                    foreach (var room in rooms)
                    {
                        if (room.State != RoomState.Playing && room.State != RoomState.Countdown)
                        {
                            continue;
                        }

                        var players = room.GetPlayers();
                        if (players.Count == 0) continue;

                        statesBuffer.Clear();

                        // 브로드캐스트할 룸 내 플레이어 정보 수집
                        foreach (var p in players)
                        {
                            if (p.UdpEndPoint == null) continue;

                            statesBuffer.Add(new UdpPacket.PlayerState
                            {
                                PlayerId = p.PlayerId,
                                Nickname = p.Nickname,
                                X = p.X,
                                Y = p.Y,
                                Score = p.Score,
                                Scale = p.Scale,
                                Angle = p.Angle
                            });
                        }

                        if (statesBuffer.Count == 0) continue;

                        // STATE|... 문자열 생성
                        string stateMsg = UdpPacket.FormatState(statesBuffer);
                        byte[] data = Encoding.UTF8.GetBytes(stateMsg);

                        // 해당 룸 내 모든 플레이어에게 UDP 전송 (Fire-and-forget)
                        foreach (var p in players)
                        {
                            if (p.UdpEndPoint == null) continue;

                            try
                            {
                                _ = _socket?.SendToAsync(
                                    new ArraySegment<byte>(data),
                                    SocketFlags.None,
                                    p.UdpEndPoint);
                            }
                            catch { }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (_isRunning)
                    {
                        Logger.Error($"[UDP 브로드캐스트 에러] {ex.Message}", ex);
                    }
                }
            }
        }

        public void Stop()
        {
            if (!_isRunning) return;
            _isRunning = false;

            try
            {
                _socket?.Close();
            }
            catch { }

            Logger.Info("[UDP 서버] 리스너가 종료되었습니다.");
        }
    }
}
