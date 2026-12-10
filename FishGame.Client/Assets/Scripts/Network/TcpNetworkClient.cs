using System;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Protocol;
using Newtonsoft.Json;
using UnityEngine;

namespace FishGame.Network
{
    /// <summary>
    /// TCP 통신 클라이언트
    /// (인증, 매칭, 방 상태, 틱 루프 판정 이벤트 송수신)
    /// </summary>
    public class TcpNetworkClient
    {
        private TcpClient _client;
        private NetworkStream _stream;
        private CancellationTokenSource _cts;
        private bool _isConnected;

        public bool IsConnected => _isConnected;

        // 메인 스레드로 전달할 수신 패킷 큐
        private readonly ConcurrentQueue<string> _packetQueue = new ConcurrentQueue<string>();

        #region 패킷별 이벤트 등록 창구 (Main Thread에서 호출됨)

        public event Action<TcpPacket.S2C_LoginRes> OnLoginRes;
        public event Action<TcpPacket.S2C_RegisterRes> OnRegisterRes;
        public event Action<TcpPacket.S2C_CheckNicknameRes> OnCheckNicknameRes;
        public event Action<TcpPacket.S2C_MatchMakingRes> OnMatchMakingRes;
        public event Action<TcpPacket.S2C_MatchNoti> OnMatchNoti;
        public event Action<TcpPacket.S2C_DropInRes> OnDropInRes;
        public event Action<TcpPacket.S2C_GameStartNoti> OnGameStartNoti;
        public event Action<TcpPacket.S2C_SetItemNoti> OnSetItemNoti;
        public event Action<TcpPacket.S2C_GetItemNoti> OnGetItemNoti;
        public event Action<TcpPacket.S2C_KillPlayerNoti> OnKillPlayerNoti;
        public event Action<TcpPacket.S2C_RespawnPlayerNoti> OnRespawnPlayerNoti;
        public event Action<TcpPacket.S2C_ScoreUpdateNoti> OnScoreUpdateNoti;
        public event Action<TcpPacket.S2C_GameEndNoti> OnGameEndNoti;
        public event Action<TcpPacket.S2C_TotalHistoryRes> OnTotalHistoryRes;
        public event Action<TcpPacket.S2C_RankingRes> OnRankingRes;
        public event Action<TcpPacket.S2C_LeaveRoomRes> OnLeaveRoomRes;
        public event Action<TcpPacket.S2C_PlayerLeftNoti> OnPlayerLeftNoti;
        public event Action<TcpPacket.S2C_RoomListRes> OnRoomListRes;

        public event Action<bool, string> OnConnectionStateChanged;

        #endregion

        public async Task<bool> ConnectAsync(string ip, int port)
        {
            if (_isConnected) return true;

            try
            {
                _client = new TcpClient();
                await _client.ConnectAsync(ip, port);
                _stream = _client.GetStream();
                _isConnected = true;
                _cts = new CancellationTokenSource();

                Debug.Log($"[TCP] 서버 접속 성공 ({ip}:{port})");
                OnConnectionStateChanged?.Invoke(true, "서버 접속 성공");

                _ = Task.Run(ReceiveLoopAsync, _cts.Token);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TCP] 서버 접속 실패: {ex.Message}");
                _isConnected = false;
                OnConnectionStateChanged?.Invoke(false, ex.Message);
                return false;
            }
        }

        public async Task SendAsync(object packet)
        {
            if (!_isConnected || _stream == null) return;

            try
            {
                await PacketHelper.SendAsync(_stream, packet);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TCP 송신 실패] {ex.Message}");
                Disconnect("송신 중 오류 발생");
            }
        }

        private async Task ReceiveLoopAsync()
        {
            try
            {
                while (_isConnected && !_cts.IsCancellationRequested)
                {
                    string json = await PacketHelper.ReceiveAsync(_stream);
                    if (json == null)
                    {
                        Debug.LogWarning("[TCP] 서버 연결이 종료되었습니다.");
                        break;
                    }

                    _packetQueue.Enqueue(json);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[TCP 수신 루프 예외] {ex.Message}");
            }
            finally
            {
                Disconnect("연결 종료");
            }
        }

        /// <summary>
        /// MonoBehaviour의 Update()에서 호출하여 수신 큐를 디스패치 (메인 스레드 안전성 보장)
        /// </summary>
        public void Update()
        {
            while (_packetQueue.TryDequeue(out string json))
            {
                DispatchPacket(json);
            }
        }

        private void DispatchPacket(string json)
        {
            PacketId packetId = PacketHelper.PeekPacketId(json);

            try
            {
                switch (packetId)
                {
                    case PacketId.S2C_LoginRes:
                        OnLoginRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_LoginRes>(json));
                        break;
                    case PacketId.S2C_RegisterRes:
                        OnRegisterRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_RegisterRes>(json));
                        break;
                    case PacketId.S2C_CheckNicknameRes:
                        OnCheckNicknameRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_CheckNicknameRes>(json));
                        break;
                    case PacketId.S2C_MatchMakingRes:
                        OnMatchMakingRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_MatchMakingRes>(json));
                        break;
                    case PacketId.S2C_MatchNoti:
                        OnMatchNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_MatchNoti>(json));
                        break;
                    case PacketId.S2C_DropInRes:
                        OnDropInRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_DropInRes>(json));
                        break;
                    case PacketId.S2C_GameStartNoti:
                        OnGameStartNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_GameStartNoti>(json));
                        break;
                    case PacketId.S2C_SetItemNoti:
                        OnSetItemNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_SetItemNoti>(json));
                        break;
                    case PacketId.S2C_GetItemNoti:
                        OnGetItemNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_GetItemNoti>(json));
                        break;
                    case PacketId.S2C_KillPlayerNoti:
                        OnKillPlayerNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_KillPlayerNoti>(json));
                        break;
                    case PacketId.S2C_RespawnPlayerNoti:
                        OnRespawnPlayerNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_RespawnPlayerNoti>(json));
                        break;
                    case PacketId.S2C_ScoreUpdateNoti:
                        OnScoreUpdateNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_ScoreUpdateNoti>(json));
                        break;
                    case PacketId.S2C_GameEndNoti:
                        OnGameEndNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_GameEndNoti>(json));
                        break;
                    case PacketId.S2C_TotalHistoryRes:
                        OnTotalHistoryRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_TotalHistoryRes>(json));
                        break;
                    case PacketId.S2C_RankingRes:
                        OnRankingRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_RankingRes>(json));
                        break;
                    case PacketId.S2C_LeaveRoomRes:
                        OnLeaveRoomRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_LeaveRoomRes>(json));
                        break;
                    case PacketId.S2C_PlayerLeftNoti:
                        OnPlayerLeftNoti?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_PlayerLeftNoti>(json));
                        break;
                    case PacketId.S2C_RoomListRes:
                        OnRoomListRes?.Invoke(JsonConvert.DeserializeObject<TcpPacket.S2C_RoomListRes>(json));
                        break;
                    default:
                        Debug.LogWarning($"[TCP 미처리 패킷] ID: {packetId}, Json: {json}");
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[TCP 디스패치 에러] PacketId: {packetId}, Error: {ex.Message}");
            }
        }

        public void Disconnect(string reason = "")
        {
            if (!_isConnected) return;
            _isConnected = false;

            _cts?.Cancel();
            try { _stream?.Close(); } catch { }
            try { _client?.Close(); } catch { }

            Debug.Log($"[TCP 연결 해제] 사유: {reason}");
            OnConnectionStateChanged?.Invoke(false, reason);
        }
    }
}
