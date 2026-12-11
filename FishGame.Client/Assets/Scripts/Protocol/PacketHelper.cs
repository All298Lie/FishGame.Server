using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FishGame.Protocol
{
    /// <summary>
    /// 클라이언트 TCP 패킷 직렬화 및 [4B 헤더][JSON 본문] 송수신 헬퍼
    /// </summary>
    public static class PacketHelper
    {
        public static async Task SendAsync(NetworkStream stream, object packet)
        {
            string json = JsonConvert.SerializeObject(packet);
            byte[] body = Encoding.UTF8.GetBytes(json);
            byte[] header = BitConverter.GetBytes(body.Length);

            byte[] full = new byte[header.Length + body.Length];
            Buffer.BlockCopy(header, 0, full, 0, header.Length);
            Buffer.BlockCopy(body, 0, full, header.Length, body.Length);

            await stream.WriteAsync(full, 0, full.Length);
        }

        public static async Task<string> ReceiveAsync(NetworkStream stream)
        {
            // 1. 헤더 4바이트 읽기
            byte[] header = await ReadExactAsync(stream, 4);
            if (header == null) return null;

            int bodyLength = BitConverter.ToInt32(header, 0);
            if (bodyLength <= 0 || bodyLength > 65536) return null;

            // 2. 본문 바이트 읽기
            byte[] body = await ReadExactAsync(stream, bodyLength);
            if (body == null) return null;

            return Encoding.UTF8.GetString(body);
        }

        public static PacketId PeekPacketId(string json)
        {
            try
            {
                var jObj = JObject.Parse(json);
                if (jObj.TryGetValue("type", StringComparison.OrdinalIgnoreCase, out var token))
                {
                    return (PacketId)token.Value<int>();
                }
            }
            catch { }

            return PacketId.None;
        }

        private static async Task<byte[]> ReadExactAsync(NetworkStream stream, int count)
        {
            byte[] buffer = new byte[count];
            int received = 0;

            while (received < count)
            {
                int read = await stream.ReadAsync(buffer, received, count - received);
                if (read == 0) return null; // 연결 끊김
                received += read;
            }

            return buffer;
        }
    }
}
