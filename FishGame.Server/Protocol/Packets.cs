using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;

namespace FishGame.Protocol
{
    // ============================================================
    // 패킷 식별자 (PacketId)
    // ============================================================
    public enum PacketId
    {
        None = 0,

        // Client -> Server (1001 ~ 1009)
        C2S_LoginReq = 1001,
        C2S_RegisterReq = 1002,
        C2S_CheckNicknameReq = 1003,
        C2S_MatchMakingReq = 1004,
        C2S_DropInReq = 1005,
        C2S_TotalHistoryReq = 1006,
        C2S_RankingReq = 1007,
        C2S_LeaveRoomReq = 1008,
        C2S_RoomListReq = 1009,

        // Server -> Client (2001 ~ 2018)
        S2C_LoginRes = 2001,
        S2C_RegisterRes = 2002,
        S2C_CheckNicknameRes = 2003,
        S2C_MatchMakingRes = 2004,
        S2C_MatchNoti = 2005,
        S2C_DropInRes = 2006,
        S2C_GameStartNoti = 2007,
        S2C_SetItemNoti = 2008,
        S2C_GetItemNoti = 2009,
        S2C_KillPlayerNoti = 2010,
        S2C_RespawnPlayerNoti = 2011,
        S2C_ScoreUpdateNoti = 2012,
        S2C_GameEndNoti = 2013,
        S2C_TotalHistoryRes = 2014,
        S2C_RankingRes = 2015,
        S2C_LeaveRoomRes = 2016,
        S2C_PlayerLeftNoti = 2017,
        S2C_RoomListRes = 2018
    }

    /// <summary>모든 TCP 패킷의 기본 클래스</summary>
    public abstract class BasePacket
    {
        [JsonProperty("type")]
        public PacketId Type { get; set; }

        protected BasePacket(PacketId type)
        {
            Type = type;
        }
    }

    // ============================================================
    // 1. TCP 패킷 모음 (인증, 방입장, 틱루프 판정이벤트, 전적)
    // ============================================================
    public static class TcpPacket
    {
        #region 보조 데이터 구조체 (Common DTO)

        public class PlayerInfo
        {
            public int PlayerId { get; set; }
            public string Nickname { get; set; } = string.Empty;
            public float X { get; set; }
            public float Y { get; set; }
            public int Score { get; set; } = 1;
            public float Scale { get; set; } = 1.0f;
        }

        public class GameHistory
        {
            public string MatchId { get; set; } = string.Empty;
            public int Kills { get; set; }
            public int Deaths { get; set; }
            public int ItemsEaten { get; set; }
            public int FinalScore { get; set; }
            public int MaxScore { get; set; }
            public int RankInRoom { get; set; }
            public string Status { get; set; } = "Normal"; // Normal, Surrendered, OpponentLeft, Aborted
            public DateTime PlayedAt { get; set; }
        }

        public class RankingEntry
        {
            public int Rank { get; set; }
            public string Nickname { get; set; } = string.Empty;
            public int Score { get; set; }
        }

        public class RoomSummary
        {
            public int RoomId { get; set; }
            public string State { get; set; } = string.Empty; // Waiting, Countdown, Playing
            public int PlayerCount { get; set; }
            public int MaxPlayers { get; set; } = 10;
            public List<string> PlayerNames { get; set; } = new List<string>();
        }

        #endregion

        #region Client -> Server (C2S)

        public class C2S_LoginReq : BasePacket
        {
            public string Id { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;

            public C2S_LoginReq() : base(PacketId.C2S_LoginReq) { }
        }

        public class C2S_RegisterReq : BasePacket
        {
            public string Id { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;
            public string Nickname { get; set; } = string.Empty;

            public C2S_RegisterReq() : base(PacketId.C2S_RegisterReq) { }
        }

        public class C2S_CheckNicknameReq : BasePacket
        {
            public string Nickname { get; set; } = string.Empty;

            public C2S_CheckNicknameReq() : base(PacketId.C2S_CheckNicknameReq) { }
        }

        public class C2S_MatchMakingReq : BasePacket
        {
            public C2S_MatchMakingReq() : base(PacketId.C2S_MatchMakingReq) { }
        }

        public class C2S_DropInReq : BasePacket
        {
            public string TargetPlayerName { get; set; } = string.Empty;

            public C2S_DropInReq() : base(PacketId.C2S_DropInReq) { }
        }

        public class C2S_TotalHistoryReq : BasePacket
        {
            public C2S_TotalHistoryReq() : base(PacketId.C2S_TotalHistoryReq) { }
        }

        public class C2S_RankingReq : BasePacket
        {
            public C2S_RankingReq() : base(PacketId.C2S_RankingReq) { }
        }

        public class C2S_LeaveRoomReq : BasePacket
        {
            public C2S_LeaveRoomReq() : base(PacketId.C2S_LeaveRoomReq) { }
        }

        public class C2S_RoomListReq : BasePacket
        {
            public C2S_RoomListReq() : base(PacketId.C2S_RoomListReq) { }
        }

        #endregion

        #region Server -> Client (S2C)

        public class S2C_LoginRes : BasePacket
        {
            public bool Success { get; set; }
            public int PlayerId { get; set; }
            public string Nickname { get; set; } = string.Empty;
            public string Message { get; set; } = string.Empty;

            public S2C_LoginRes() : base(PacketId.S2C_LoginRes) { }
        }

        public class S2C_RegisterRes : BasePacket
        {
            public bool Success { get; set; }
            public string Message { get; set; } = string.Empty;

            public S2C_RegisterRes() : base(PacketId.S2C_RegisterRes) { }
        }

        public class S2C_CheckNicknameRes : BasePacket
        {
            public bool Available { get; set; }
            public string Message { get; set; } = string.Empty;

            public S2C_CheckNicknameRes() : base(PacketId.S2C_CheckNicknameRes) { }
        }

        public class S2C_MatchMakingRes : BasePacket
        {
            public bool Success { get; set; }
            public int RoomId { get; set; }
            public string Message { get; set; } = string.Empty;

            public S2C_MatchMakingRes() : base(PacketId.S2C_MatchMakingRes) { }
        }

        public class S2C_MatchNoti : BasePacket
        {
            public int RoomId { get; set; }
            public List<PlayerInfo> Players { get; set; } = new List<PlayerInfo>();

            public S2C_MatchNoti() : base(PacketId.S2C_MatchNoti) { }
        }

        public class S2C_DropInRes : BasePacket
        {
            public bool Success { get; set; }
            public int RoomId { get; set; }
            public string Message { get; set; } = string.Empty;

            public S2C_DropInRes() : base(PacketId.S2C_DropInRes) { }
        }

        public class S2C_GameStartNoti : BasePacket
        {
            public long StartUtcTicks { get; set; }
            public int LimitSeconds { get; set; } = 180; // 3분

            public S2C_GameStartNoti() : base(PacketId.S2C_GameStartNoti) { }
        }

        public class S2C_SetItemNoti : BasePacket
        {
            public int ItemId { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public int ScoreValue { get; set; } = 1;

            public S2C_SetItemNoti() : base(PacketId.S2C_SetItemNoti) { }
        }

        public class S2C_GetItemNoti : BasePacket
        {
            public int ItemId { get; set; }
            public int PlayerId { get; set; }
            public int CurrentScore { get; set; }
            public float Scale { get; set; }

            public S2C_GetItemNoti() : base(PacketId.S2C_GetItemNoti) { }
        }

        public class S2C_KillPlayerNoti : BasePacket
        {
            public int MurdererId { get; set; }
            public int DeadPlayerId { get; set; }
            public int GainedScore { get; set; }

            public S2C_KillPlayerNoti() : base(PacketId.S2C_KillPlayerNoti) { }
        }

        public class S2C_RespawnPlayerNoti : BasePacket
        {
            public int PlayerId { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public float InvulnerableSeconds { get; set; } = 3.0f; // 리스폰 후 무적 시간(초)

            public S2C_RespawnPlayerNoti() : base(PacketId.S2C_RespawnPlayerNoti) { }
        }

        public class S2C_ScoreUpdateNoti : BasePacket
        {
            public int PlayerId { get; set; }
            public int Score { get; set; }
            public float Scale { get; set; }

            public S2C_ScoreUpdateNoti() : base(PacketId.S2C_ScoreUpdateNoti) { }
        }

        public class S2C_GameEndNoti : BasePacket
        {
            public int WinnerId { get; set; }
            public string WinnerNickname { get; set; } = string.Empty;
            public int FinalScore { get; set; }
            public List<PlayerInfo> FinalRankings { get; set; } = new List<PlayerInfo>();

            public S2C_GameEndNoti() : base(PacketId.S2C_GameEndNoti) { }
        }

        public class S2C_TotalHistoryRes : BasePacket
        {
            public List<GameHistory> Histories { get; set; } = new List<GameHistory>();

            public S2C_TotalHistoryRes() : base(PacketId.S2C_TotalHistoryRes) { }
        }

        public class S2C_RankingRes : BasePacket
        {
            public List<RankingEntry> Rankings { get; set; } = new List<RankingEntry>();

            public S2C_RankingRes() : base(PacketId.S2C_RankingRes) { }
        }

        public class S2C_LeaveRoomRes : BasePacket
        {
            public bool Success { get; set; }
            public string Message { get; set; } = string.Empty;

            public S2C_LeaveRoomRes() : base(PacketId.S2C_LeaveRoomRes) { }
        }

        public class S2C_PlayerLeftNoti : BasePacket
        {
            public int PlayerId { get; set; }
            public string Nickname { get; set; } = string.Empty;
            public string Reason { get; set; } = "퇴장";

            public S2C_PlayerLeftNoti() : base(PacketId.S2C_PlayerLeftNoti) { }
        }

        public class S2C_RoomListRes : BasePacket
        {
            public List<RoomSummary> Rooms { get; set; } = new List<RoomSummary>();

            public S2C_RoomListRes() : base(PacketId.S2C_RoomListRes) { }
        }

        #endregion
    }

    // ============================================================
    // 2. UDP 패킷 모음 (실시간 위치 동기화 - 5주차 실습 문자열 포맷)
    // ============================================================
    public static class UdpPacket
    {
        public const string MOVE = "MOVE";
        public const string STATE = "STATE";

        /// <summary>UDP 동기화용 플레이어 상태 데이터</summary>
        public class PlayerState
        {
            public int PlayerId { get; set; }
            public string Nickname { get; set; } = string.Empty;
            public float X { get; set; }
            public float Y { get; set; }
            public int Score { get; set; }
            public float Scale { get; set; } = 1.0f;
            public float Angle { get; set; } = 0.0f; // 바라보는 회전 각도 (도, Degree)
        }

        #region Client -> Server 포맷터 및 파서

        /// <summary>클라이언트: MOVE|PlayerId|seq|X|Y|Angle 형식의 문자열 생성</summary>
        public static string FormatMove(int playerId, int seq, float x, float y, float angle = 0f)
        {
            return $"{MOVE}|{playerId}|{seq}|{x.ToString("F2", CultureInfo.InvariantCulture)}|{y.ToString("F2", CultureInfo.InvariantCulture)}|{angle.ToString("F1", CultureInfo.InvariantCulture)}";
        }

        /// <summary>서버: MOVE|PlayerId|seq|X|Y|Angle 문자열 파싱</summary>
        public static bool TryParseMove(string msg, out int playerId, out int seq, out float x, out float y, out float angle)
        {
            playerId = 0;
            seq = 0;
            x = 0;
            y = 0;
            angle = 0;

            if (string.IsNullOrEmpty(msg)) return false;

            string[] parts = msg.Split('|');
            if (parts.Length < 5) return false;
            if (parts[0] != MOVE) return false;

            if (!int.TryParse(parts[1], out playerId)) return false;
            if (!int.TryParse(parts[2], out seq)) return false;
            if (!float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return false;
            if (!float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return false;

            if (parts.Length >= 6)
            {
                float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out angle);
            }

            return true;
        }

        #endregion

        #region Server -> Client 포맷터 및 파서

        /// <summary>서버: STATE|ID,닉네임,X,Y,점수,크기,각도|... 형식으로 30fps 브로드캐스트 문자열 생성</summary>
        public static string FormatState(IEnumerable<PlayerState> states)
        {
            StringBuilder sb = new StringBuilder(STATE);
            foreach (var s in states)
            {
                sb.Append($"|{s.PlayerId},{s.Nickname},{s.X.ToString("F2", CultureInfo.InvariantCulture)},{s.Y.ToString("F2", CultureInfo.InvariantCulture)},{s.Score},{s.Scale.ToString("F2", CultureInfo.InvariantCulture)},{s.Angle.ToString("F1", CultureInfo.InvariantCulture)}");
            }
            return sb.ToString();
        }

        /// <summary>클라이언트: STATE|... 문자열을 파싱하여 플레이어 상태 리스트로 복원</summary>
        public static bool TryParseState(string msg, List<PlayerState> result)
        {
            result.Clear();
            if (string.IsNullOrEmpty(msg)) return false;

            string[] parts = msg.Split('|');
            if (parts.Length < 1) return false;
            if (parts[0] != STATE) return false;

            for (int i = 1; i < parts.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i])) continue;
                string[] fields = parts[i].Split(',');
                if (fields.Length < 6) continue;

                if (int.TryParse(fields[0], out int id) &&
                    float.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(fields[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                    int.TryParse(fields[4], out int score) &&
                    float.TryParse(fields[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float scale))
                {
                    float angle = 0f;
                    if (fields.Length >= 7)
                    {
                        float.TryParse(fields[6], NumberStyles.Float, CultureInfo.InvariantCulture, out angle);
                    }

                    result.Add(new PlayerState
                    {
                        PlayerId = id,
                        Nickname = fields[1],
                        X = x,
                        Y = y,
                        Score = score,
                        Scale = scale,
                        Angle = angle
                    });
                }
            }

            return true;
        }

        #endregion
    }
}
