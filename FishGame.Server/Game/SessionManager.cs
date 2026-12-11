using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FishGame.Logging;
using FishGame.Network;

namespace FishGame.Game
{
    /// <summary>
    /// 접속 중인 모든 클라이언트 세션을 관리하는 싱글톤 매니저
    /// </summary>
    public class SessionManager
    {
        private static readonly Lazy<SessionManager> _instance = new(() => new SessionManager());
        public static SessionManager Instance => _instance.Value;

        private readonly ConcurrentDictionary<int, ClientSession> _sessions = new();
        private int _playerIdCounter = 0;

        private SessionManager() { }

        /// <summary>고유한 세션 PlayerId 발급 (1, 2, 3...)</summary>
        public int IssuePlayerId()
        {
            return Interlocked.Increment(ref _playerIdCounter);
        }

        /// <summary>세션 등록</summary>
        public void Register(ClientSession session)
        {
            _sessions[session.PlayerId] = session;
            Logger.Info($"[SessionManager] 세션 등록 - PlayerId: {session.PlayerId} (현재 접속자: {_sessions.Count}명)");
        }

        /// <summary>세션 해제</summary>
        public void Unregister(int playerId)
        {
            if (_sessions.TryRemove(playerId, out var session))
            {
                Logger.Info($"[SessionManager] 세션 해제 - PlayerId: {playerId} (현재 접속자: {_sessions.Count}명)");
            }
        }

        /// <summary>특정 플레이어 세션 조회</summary>
        public ClientSession? Find(int playerId)
        {
            _sessions.TryGetValue(playerId, out var session);
            return session;
        }

        /// <summary>닉네임으로 세션 조회</summary>
        public ClientSession? FindByNickname(string nickname)
        {
            return _sessions.Values.FirstOrDefault(s => s.Nickname.Equals(nickname, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>DB 계정 ID로 세션 조회 (중복 로그인 방어용)</summary>
        public ClientSession? FindByDbUserId(int dbUserId)
        {
            return _sessions.Values.FirstOrDefault(s => s.DbUserId.HasValue && s.DbUserId.Value == dbUserId);
        }

        /// <summary>접속 중인 모든 세션 목록 복사본 반환</summary>
        public List<ClientSession> GetAllSessions()
        {
            return _sessions.Values.ToList();
        }

        /// <summary>접속 중인 모든 세션에 브로드캐스트</summary>
        public async Task BroadcastAsync(object packet)
        {
            var sessions = GetAllSessions();
            foreach (var session in sessions)
            {
                await session.SendAsync(packet);
            }
        }

        /// <summary>특정 유저를 제외한 모든 세션에 브로드캐스트</summary>
        public async Task BroadcastExceptAsync(int exceptPlayerId, object packet)
        {
            var sessions = GetAllSessions();
            foreach (var session in sessions)
            {
                if (session.PlayerId == exceptPlayerId) continue;
                await session.SendAsync(packet);
            }
        }
    }
}
