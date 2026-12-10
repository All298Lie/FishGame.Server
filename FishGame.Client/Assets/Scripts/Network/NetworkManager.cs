using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FishGame.Protocol;
using UnityEngine;

namespace FishGame.Network
{
    /// <summary>
    /// 유니티 클라이언트 네트워크 총괄 매니저 (MonoBehaviour 싱글톤)
    /// TCP 신뢰성 통신 및 UDP 위치 동기화 라이프사이클을 관리합니다.
    /// </summary>
    public class NetworkManager : MonoBehaviour
    {
        private static NetworkManager _instance;
        public static NetworkManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindFirstObjectByType<NetworkManager>();
                    if (_instance == null)
                    {
                        var go = new GameObject("[NetworkManager]");
                        _instance = go.AddComponent<NetworkManager>();
                    }
                }
                return _instance;
            }
        }

        [Header("서버 연결 설정")]
        [SerializeField] private string serverIp = "127.0.0.1";
        [SerializeField] private int tcpPort = 7777;
        [SerializeField] private int udpPort = 7778;

        public string ServerIp { get => serverIp; set => serverIp = value; }
        public int TcpPort { get => tcpPort; set => tcpPort = value; }
        public int UdpPort { get => udpPort; set => udpPort = value; }

        public TcpNetworkClient Tcp { get; private set; }
        public UdpNetworkClient Udp { get; private set; }

        [Header("내 세션 정보")]
        public int MyPlayerId { get; private set; }
        public string MyNickname { get; private set; } = string.Empty;
        public bool IsLoggedIn { get; private set; }
        public int? CurrentRoomId { get; private set; }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);

            Tcp = new TcpNetworkClient();
            Udp = new UdpNetworkClient();

            // 내부 기본 패킷 핸들러 바인딩
            Tcp.OnLoginRes += HandleLoginRes;
            Tcp.OnMatchNoti += HandleMatchNoti;
            Tcp.OnDropInRes += HandleDropInRes;
            Tcp.OnGameEndNoti += HandleGameEndNoti;
            Tcp.OnLeaveRoomRes += HandleLeaveRoomRes;
        }

        private void Update()
        {
            // 메인 스레드에서 수신 큐 디스패치
            Tcp?.Update();
            Udp?.Update();
        }

        private void OnDestroy()
        {
            Tcp?.Disconnect("앱 종료");
            Udp?.Stop();
        }

        private void OnApplicationQuit()
        {
            Tcp?.Disconnect("앱 종료");
            Udp?.Stop();
        }

        #region 고수준 네트워크 요청 API

        public async Task<bool> ConnectAsync()
        {
            if (Tcp.IsConnected) return true;
            return await Tcp.ConnectAsync(serverIp, tcpPort);
        }

        public async Task<bool> LoginAsync(string id, string password)
        {
            if (!await ConnectAsync()) return false;

            var req = new TcpPacket.C2S_LoginReq
            {
                Id = id,
                Password = password
            };

            await Tcp.SendAsync(req);
            return true;
        }

        public async Task<bool> RegisterAsync(string id, string password, string nickname)
        {
            if (!await ConnectAsync()) return false;

            var req = new TcpPacket.C2S_RegisterReq
            {
                Id = id,
                Password = password,
                Nickname = nickname
            };

            await Tcp.SendAsync(req);
            return true;
        }

        public async Task CheckNicknameAsync(string nickname)
        {
            if (!await ConnectAsync()) return;

            var req = new TcpPacket.C2S_CheckNicknameReq
            {
                Nickname = nickname
            };

            await Tcp.SendAsync(req);
        }

        public async Task RequestMatchMakingAsync()
        {
            if (!Tcp.IsConnected) return;

            var req = new TcpPacket.C2S_MatchMakingReq();
            await Tcp.SendAsync(req);
        }

        public async Task RequestDropInAsync(string targetPlayerName)
        {
            if (!Tcp.IsConnected) return;

            var req = new TcpPacket.C2S_DropInReq
            {
                TargetPlayerName = targetPlayerName
            };

            await Tcp.SendAsync(req);
        }

        public async Task RequestTotalHistoryAsync()
        {
            if (!Tcp.IsConnected) return;

            var req = new TcpPacket.C2S_TotalHistoryReq();
            await Tcp.SendAsync(req);
        }

        public async Task RequestRankingAsync()
        {
            if (!Tcp.IsConnected) return;

            var req = new TcpPacket.C2S_RankingReq();
            await Tcp.SendAsync(req);
        }

        public async Task RequestLeaveRoomAsync()
        {
            if (!Tcp.IsConnected) return;

            var req = new TcpPacket.C2S_LeaveRoomReq();
            await Tcp.SendAsync(req);
        }

        public async Task RequestRoomListAsync()
        {
            if (!Tcp.IsConnected) return;

            var req = new TcpPacket.C2S_RoomListReq();
            await Tcp.SendAsync(req);
        }

        public void SendMove(float x, float y, float angle = 0f)
        {
            if (!Udp.IsRunning || MyPlayerId <= 0) return;
            Udp.SendMove(x, y, angle);
        }

        #endregion

        #region 내부 상태 자동 갱신 핸들러

        private void HandleLoginRes(TcpPacket.S2C_LoginRes res)
        {
            if (res.Success)
            {
                MyPlayerId = res.PlayerId;
                MyNickname = res.Nickname;
                IsLoggedIn = true;
                Debug.Log($"[NetworkManager] 로그인 성공 - PlayerId: {MyPlayerId}, Nickname: {MyNickname}");

                // 로그인 성공 시 UDP 클라이언트 자동 기동
                Udp.Start(serverIp, udpPort, MyPlayerId);
            }
            else
            {
                Debug.LogWarning($"[NetworkManager] 로그인 실패: {res.Message}");
            }
        }

        private void HandleMatchNoti(TcpPacket.S2C_MatchNoti noti)
        {
            CurrentRoomId = noti.RoomId;
            Debug.Log($"[NetworkManager] 방 매칭 완료 - RoomId: {noti.RoomId}, 인원: {noti.Players.Count}명");
        }

        private void HandleDropInRes(TcpPacket.S2C_DropInRes res)
        {
            if (res.Success)
            {
                CurrentRoomId = res.RoomId;
                Debug.Log($"[NetworkManager] 난입 성공 - RoomId: {res.RoomId}");
            }
        }

        private void HandleGameEndNoti(TcpPacket.S2C_GameEndNoti noti)
        {
            Debug.Log($"[NetworkManager] 게임 종료 - 승자: {noti.WinnerNickname} ({noti.FinalScore}점)");
            CurrentRoomId = null;
        }

        private void HandleLeaveRoomRes(TcpPacket.S2C_LeaveRoomRes res)
        {
            if (res.Success)
            {
                Debug.Log($"[NetworkManager] 방 퇴장 성공 - {res.Message}");
                CurrentRoomId = null;
            }
        }

        #endregion
    }
}
