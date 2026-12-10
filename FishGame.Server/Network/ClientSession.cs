using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using FishGame.Game;
using FishGame.Protocol;
using Newtonsoft.Json;

namespace FishGame.Network
{
    /// <summary>
    /// 개별 클라이언트와의 1:1 TCP 연결 및 라이프사이클을 전담하는 세션 클래스
    /// </summary>
    public class ClientSession
    {
        private readonly Socket _socket;
        private bool _isConnected = true;

        // 세션 식별 및 계정 정보
        public int PlayerId { get; }
        public int? DbUserId { get; set; }
        public string Nickname { get; set; } = "Guest";

        // 인게임 실시간 상태
        public float X { get; set; }
        public float Y { get; set; }
        public int Score { get; set; } = 1;
        public float Scale { get; set; } = 1.0f;
        public bool IsAlive { get; set; } = true;

        // 인게임 통계 (매치 기록용)
        public int Kills { get; set; }
        public int Deaths { get; set; }
        public int ItemsEaten { get; set; }
        public int MaxScore { get; set; } = 1;

        // UDP 위치 동기화 관련
        public EndPoint? UdpEndPoint { get; set; }
        public int LastSeq { get; set; }

        // 현재 참가 중인 룸 ID
        public int? CurrentRoomId { get; set; }

        public EndPoint? RemoteEndPoint => _socket.Connected ? _socket.RemoteEndPoint : null;

        public ClientSession(Socket socket, int playerId)
        {
            _socket = socket;
            PlayerId = playerId;
        }

        // ============================================================
        // 1. TCP 수신 루프 (Receive Loop)
        // ============================================================
        public async Task RunAsync()
        {
            Console.WriteLine($"[TCP 접속] PlayerId: {PlayerId} ({RemoteEndPoint})");

            try
            {
                while (_isConnected)
                {
                    string? json = await PacketHelper.ReceiveAsync(_socket);
                    if (json == null)
                    {
                        // 클라이언트 연결 종료
                        break;
                    }

                    await HandlePacketAsync(json);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[TCP 에러] PlayerId: {PlayerId} - {ex.Message}");
            }
            finally
            {
                Disconnect();
            }
        }

        // ============================================================
        // 2. 패킷 디스패처 (Packet Dispatcher)
        // ============================================================
        private async Task HandlePacketAsync(string json)
        {
            PacketId packetId = PacketHelper.PeekPacketId(json);

            switch (packetId)
            {
                case PacketId.C2S_LoginReq:
                    await HandleLoginAsync(json);
                    break;

                case PacketId.C2S_RegisterReq:
                    await HandleRegisterAsync(json);
                    break;

                case PacketId.C2S_CheckNicknameReq:
                    await HandleCheckNicknameAsync(json);
                    break;

                case PacketId.C2S_MatchMakingReq:
                    await HandleMatchMakingAsync(json);
                    break;

                case PacketId.C2S_DropInReq:
                    await HandleDropInAsync(json);
                    break;

                case PacketId.C2S_TotalHistoryReq:
                    await HandleTotalHistoryAsync(json);
                    break;

                default:
                    Console.WriteLine($"[TCP 수신 경고] 처리할 수 없는 패킷: {packetId} ({json})");
                    break;
            }
        }

        // ============================================================
        // 3. 개별 패킷 핸들러 (Handler Implementations)
        // ============================================================

        private async Task HandleLoginAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_LoginReq>(json);
            if (req == null) return;

            Console.WriteLine($"[로그인 요청] PlayerId:{PlayerId}, ID:{req.Id}");

            // TODO: 8주차 MySQL 연동 완료 시 MySqlManager를 통한 인증으로 대체
            // 현재는 프로토콜 및 세션 검증을 위해 기본 게스트 로그인 승인
            Nickname = string.IsNullOrWhiteSpace(req.Id) ? $"Player_{PlayerId}" : req.Id;

            var res = new TcpPacket.S2C_LoginRes
            {
                Success = true,
                PlayerId = this.PlayerId,
                Nickname = this.Nickname,
                Message = "로그인 성공"
            };

            await SendAsync(res);
        }

        private async Task HandleRegisterAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_RegisterReq>(json);
            if (req == null) return;

            Console.WriteLine($"[회원가입 요청] ID:{req.Id}, Nickname:{req.Nickname}");

            // TODO: MySQL 연동 시 계정 중복 체크 및 insert
            var res = new TcpPacket.S2C_RegisterRes
            {
                Success = true,
                Message = "회원가입 완료"
            };

            await SendAsync(res);
        }

        private async Task HandleCheckNicknameAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_CheckNicknameReq>(json);
            if (req == null) return;

            bool isDuplicated = SessionManager.Instance.FindByNickname(req.Nickname) != null;

            var res = new TcpPacket.S2C_CheckNicknameRes
            {
                Available = !isDuplicated,
                Message = isDuplicated ? "이미 사용 중인 닉네임입니다." : "사용 가능한 닉네임입니다."
            };

            await SendAsync(res);
        }

        private async Task HandleMatchMakingAsync(string json)
        {
            Console.WriteLine($"[매칭 요청] PlayerId:{PlayerId}, Nickname:{Nickname}");
            await RoomManager.Instance.EnqueueMatchingAsync(this);
        }

        private async Task HandleDropInAsync(string json)
        {
            var req = JsonConvert.DeserializeObject<TcpPacket.C2S_DropInReq>(json);
            if (req == null) return;

            Console.WriteLine($"[난입 요청] PlayerId:{PlayerId} -> Target:{req.TargetPlayerName}");
            await RoomManager.Instance.TryDropInAsync(this, req.TargetPlayerName);
        }

        private async Task HandleTotalHistoryAsync(string json)
        {
            Console.WriteLine($"[전적 조회 요청] PlayerId:{PlayerId}");

            // TODO: MySQL에서 match_records 조회
            var res = new TcpPacket.S2C_TotalHistoryRes
            {
                Histories = new System.Collections.Generic.List<TcpPacket.GameHistory>()
            };

            await SendAsync(res);
        }

        // ============================================================
        // 4. 송신 및 세션 종료
        // ============================================================

        /// <summary>이 세션에 TCP 패킷 전송</summary>
        public async Task SendAsync(object packet)
        {
            if (!_isConnected || !_socket.Connected) return;

            try
            {
                await PacketHelper.SendAsync(_socket, packet);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[TCP 송신 에러] PlayerId: {PlayerId} - {ex.Message}");
                Disconnect();
            }
        }

        /// <summary>세션 안전 종료</summary>
        public void Disconnect()
        {
            if (!_isConnected) return;
            _isConnected = false;

            // 현재 속한 방에서 퇴장 처리
            if (CurrentRoomId.HasValue)
            {
                var room = RoomManager.Instance.FindRoom(CurrentRoomId.Value);
                room?.Leave(this);
            }

            try
            {
                if (_socket.Connected)
                {
                    _socket.Shutdown(SocketShutdown.Both);
                }
                _socket.Close();
            }
            catch { }

            SessionManager.Instance.Unregister(PlayerId);
            Console.WriteLine($"[TCP 퇴장] PlayerId: {PlayerId} ({Nickname}) 연결 종료");
        }
    }
}
