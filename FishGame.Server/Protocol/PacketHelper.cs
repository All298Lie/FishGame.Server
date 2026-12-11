using System;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FishGame.Protocol
{
    /// <summary>
    /// TCP 패킷 직렬화 및 길이 머리말(4바이트) 송수신 헬퍼
    /// [길이(4바이트 Little-Endian)][JSON UTF-8 바이트 본문]
    /// </summary>
    public static class PacketHelper
    {
        // ============================================================
        // 1. 송신 (Send)
        // ============================================================

        /// <summary>객체를 JSON 직렬화 후 [길이(4B)][본문] 형태로 전송</summary>
        public static async Task SendAsync(Socket socket, object packet)
        {
            string json = JsonConvert.SerializeObject(packet);
            await SendAsync(socket, json);
        }

        /// <summary>JSON 문자열을 [길이(4B)][본문] 형태로 전송</summary>
        public static async Task SendAsync(Socket socket, string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json);
            byte[] header = BitConverter.GetBytes(body.Length);

            byte[] fullPacket = new byte[header.Length + body.Length];
            Array.Copy(header, 0, fullPacket, 0, header.Length);
            Array.Copy(body, 0, fullPacket, header.Length, body.Length);

            await socket.SendAsync(fullPacket, SocketFlags.None);
        }

        // ============================================================
        // 2. 수신 (Receive)
        // ============================================================

        /// <summary>
        /// 패킷 하나(4B 길이 + 본문)를 온전히 읽어 JSON 문자열로 반환
        /// 소켓 연결 종료 시 null 반환
        /// </summary>
        public static async Task<string?> ReceiveAsync(Socket socket)
        {
            // 1. 4바이트 길이 헤더 읽기
            byte[]? headerBytes = await ReceiveExactAsync(socket, 4);
            if (headerBytes == null) return null;

            int bodyLength = BitConverter.ToInt32(headerBytes, 0);

            // 비정상 길이 패킷 방어 (음수이거나 64KB 초과 시 연결 종료)
            if (bodyLength <= 0 || bodyLength > 65536)
            {
                return null;
            }

            // 2. 본문 바이트 읽기
            byte[]? bodyBytes = await ReceiveExactAsync(socket, bodyLength);
            if (bodyBytes == null) return null;

            return Encoding.UTF8.GetString(bodyBytes);
        }

        /// <summary>JSON 문자열에서 패킷 Type(PacketId)을 안전하게 추출</summary>
        public static PacketId PeekPacketId(string json)
        {
            try
            {
                var jObject = JObject.Parse(json);
                if (jObject.TryGetValue("type", StringComparison.OrdinalIgnoreCase, out var token))
                {
                    return (PacketId)token.Value<int>();
                }
            }
            catch { }

            return PacketId.None;
        }

        /// <summary>정확히 count 바이트를 모두 수신할 때까지 반복 수신</summary>
        private static async Task<byte[]?> ReceiveExactAsync(Socket socket, int count)
        {
            byte[] buffer = new byte[count];
            int received = 0;

            while (received < count)
            {
                int n = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer, received, count - received),
                    SocketFlags.None);

                if (n == 0) return null; // 상대방 정상 종료 (Graceful Close)
                received += n;
            }

            return buffer;
        }
    }
}
