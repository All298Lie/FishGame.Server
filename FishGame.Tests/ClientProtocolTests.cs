using System.Collections.Generic;
using FishGame.Protocol;
using Xunit;

namespace FishGame.Tests
{
    public class ClientProtocolTests
    {
        [Fact]
        public void UdpPacket_FormatMove_And_TryParseMove_ShouldBeSymmetric()
        {
            int playerId = 101;
            int seq = 42;
            float x = 3.14f;
            float y = -2.71f;
            float angle = 135.5f;

            string formatted = UdpPacket.FormatMove(playerId, seq, x, y, angle);

            bool success = UdpPacket.TryParseMove(formatted, out int outPlayerId, out int outSeq, out float outX, out float outY, out float outAngle);

            Assert.True(success);
            Assert.Equal(playerId, outPlayerId);
            Assert.Equal(seq, outSeq);
            Assert.Equal(x, outX, 2);
            Assert.Equal(y, outY, 2);
            Assert.Equal(angle, outAngle, 1);
        }

        [Fact]
        public void UdpPacket_FormatState_And_TryParseState_ShouldPreserveAllFields()
        {
            var states = new List<UdpPacket.PlayerState>
            {
                new UdpPacket.PlayerState
                {
                    PlayerId = 1,
                    Nickname = "FishOne",
                    X = 1.25f,
                    Y = -4.50f,
                    Score = 77,
                    Scale = 1.76f,
                    Angle = 45.0f
                },
                new UdpPacket.PlayerState
                {
                    PlayerId = 2,
                    Nickname = "FishTwo",
                    X = 0.00f,
                    Y = 5.12f,
                    Score = 1,
                    Scale = 1.00f,
                    Angle = -90.0f
                }
            };

            string formatted = UdpPacket.FormatState(states);
            var parsedList = new List<UdpPacket.PlayerState>();

            bool success = UdpPacket.TryParseState(formatted, parsedList);

            Assert.True(success);
            Assert.Equal(2, parsedList.Count);

            Assert.Equal(1, parsedList[0].PlayerId);
            Assert.Equal("FishOne", parsedList[0].Nickname);
            Assert.Equal(1.25f, parsedList[0].X, 2);
            Assert.Equal(-4.50f, parsedList[0].Y, 2);
            Assert.Equal(77, parsedList[0].Score);
            Assert.Equal(1.76f, parsedList[0].Scale, 2);
            Assert.Equal(45.0f, parsedList[0].Angle, 1);

            Assert.Equal(2, parsedList[1].PlayerId);
            Assert.Equal("FishTwo", parsedList[1].Nickname);
            Assert.Equal(0.00f, parsedList[1].X, 2);
            Assert.Equal(5.12f, parsedList[1].Y, 2);
            Assert.Equal(1, parsedList[1].Score);
            Assert.Equal(1.00f, parsedList[1].Scale, 2);
            Assert.Equal(-90.0f, parsedList[1].Angle, 1);
        }

        [Fact]
        public void PacketHelper_PeekPacketId_ShouldExtractTypeCorrectly()
        {
            var loginReq = new TcpPacket.C2S_LoginReq { Id = "player1", Password = "1234" };
            string loginReqJson = Newtonsoft.Json.JsonConvert.SerializeObject(loginReq);

            var gameStart = new TcpPacket.S2C_GameStartNoti { LimitSeconds = 180 };
            string gameStartJson = Newtonsoft.Json.JsonConvert.SerializeObject(gameStart);

            Assert.Equal((int)PacketId.C2S_LoginReq, (int)PacketHelper.PeekPacketId(loginReqJson));
            Assert.Equal((int)PacketId.S2C_GameStartNoti, (int)PacketHelper.PeekPacketId(gameStartJson));
        }
    }
}
