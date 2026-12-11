using System;
using System.Collections.Generic;
using FishGame.Config;
using FishGame.Network;
using FishGame.Protocol;
using UnityEngine;

namespace FishGame.Game
{
    public enum GamePhase
    {
        Lobby,
        Countdown,
        Playing,
        Finished
    }

    /// <summary>
    /// 인게임 씬 라이프사이클 및 오브젝트 관리자 (MonoBehaviour 싱글톤)
    /// 플레이어 스폰, 아이템 관리, 카메라 추적, 인게임 OnGUI HUD를 총괄합니다.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        private static GameManager _instance;
        public static GameManager Instance => _instance;

        [Header("게임 상태")]
        public GamePhase CurrentPhase = GamePhase.Lobby;
        public float RemainTime = 180f;
        public string CountdownText = "";
        public string StatusMessage = "서버에 접속하여 게임을 시작하세요.";

        // 활성 플레이어 및 아이템 컬렉션
        private readonly Dictionary<int, FishController> _fishes = new();
        private readonly Dictionary<int, ItemView> _items = new();
        private FishController _localFish;

        // 킬 로그 표시용 (최대 5개, 시간 만료 시 제거)
        private readonly List<(string Log, float ExpireTime)> _killLogs = new();

        // 게임 종료 결과 데이터
        private TcpPacket.S2C_GameEndNoti _gameEndResult;

        // 간이 로그인용 GUI 변수
        private string _inputUsername = "player1";
        private string _inputPassword = "123";
        private string _inputNickname = "Nemo";
        private bool _showRegister = false;

        // 팝업 오버레이 상태
        private bool _showHistoryPopup = false;
        private List<TcpPacket.GameHistory> _historyList = new();
        private Vector2 _historyScrollPos;

        private bool _showRankingPopup = false;
        private List<TcpPacket.RankingEntry> _rankingList = new();
        private Vector2 _rankingScrollPos;

        private bool _showDropInPopup = false;
        private List<TcpPacket.RoomSummary> _roomList = new();
        private string _inputDropInTarget = "";
        private Vector2 _roomScrollPos;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            Application.runInBackground = true;
        }

        private void Start()
        {
            SetupCamera();
            BuildArenaBounds();
            BindNetworkEvents();
        }

        private void SetupCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                cam = camGo.AddComponent<Camera>();
                camGo.tag = "MainCamera";
            }

            cam.orthographic = true;
            cam.orthographicSize = 7.0f;
            cam.backgroundColor = new Color(0.04f, 0.09f, 0.18f); // 심해 남청색
            cam.transform.position = new Vector3(0f, 0f, -10f);
        }

        /// <summary>맵 아레나 테두리 라인 생성</summary>
        private void BuildArenaBounds()
        {
            var boundsGo = new GameObject("ArenaBounds");
            var lr = boundsGo.AddComponent<LineRenderer>();
            lr.positionCount = 5;
            lr.loop = true;
            lr.startWidth = 0.08f;
            lr.endWidth = 0.08f;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.startColor = new Color(0.2f, 0.6f, 0.9f, 0.8f);
            lr.endColor = new Color(0.2f, 0.6f, 0.9f, 0.8f);

            float minX = GameConfig.MAP_MIN_X;
            float maxX = GameConfig.MAP_MAX_X;
            float minY = GameConfig.MAP_MIN_Y;
            float maxY = GameConfig.MAP_MAX_Y;

            lr.SetPosition(0, new Vector3(minX, minY, 0));
            lr.SetPosition(1, new Vector3(maxX, minY, 0));
            lr.SetPosition(2, new Vector3(maxX, maxY, 0));
            lr.SetPosition(3, new Vector3(minX, maxY, 0));
            lr.SetPosition(4, new Vector3(minX, minY, 0));
        }

        private void BindNetworkEvents()
        {
            var net = NetworkManager.Instance;

            net.Tcp.OnLoginRes += OnLoginRes;
            net.Tcp.OnRegisterRes += OnRegisterRes;
            net.Tcp.OnMatchNoti += OnMatchNoti;
            net.Tcp.OnGameStartNoti += OnGameStartNoti;
            net.Tcp.OnSetItemNoti += OnSetItemNoti;
            net.Tcp.OnGetItemNoti += OnGetItemNoti;
            net.Tcp.OnKillPlayerNoti += OnKillPlayerNoti;
            net.Tcp.OnRespawnPlayerNoti += OnRespawnPlayerNoti;
            net.Tcp.OnScoreUpdateNoti += OnScoreUpdateNoti;
            net.Tcp.OnGameEndNoti += OnGameEndNoti;
            net.Tcp.OnTotalHistoryRes += OnTotalHistoryRes;
            net.Tcp.OnRankingRes += OnRankingRes;
            net.Tcp.OnLeaveRoomRes += OnLeaveRoomRes;
            net.Tcp.OnPlayerLeftNoti += OnPlayerLeftNoti;
            net.Tcp.OnRoomListRes += OnRoomListRes;

            net.Udp.OnStateReceived += OnUdpStateReceived;
        }

        private void Update()
        {
            // 1. 카메라 추적
            if (_localFish != null && _localFish.IsAlive)
            {
                Vector3 targetCamPos = new Vector3(_localFish.transform.position.x, _localFish.transform.position.y, -10f);
                Camera.main.transform.position = Vector3.Lerp(Camera.main.transform.position, targetCamPos, Time.deltaTime * 5f);
            }

            // 2. 타이머 갱신
            if (CurrentPhase == GamePhase.Playing && RemainTime > 0f)
            {
                RemainTime -= Time.deltaTime;
                if (RemainTime < 0f) RemainTime = 0f;
            }

            // 3. 만료된 킬 로그 정리
            _killLogs.RemoveAll(l => Time.time > l.ExpireTime);
        }

        #region 패킷 수신 핸들러

        private void OnLoginRes(TcpPacket.S2C_LoginRes res)
        {
            StatusMessage = res.Success ? $"환영합니다, {res.Nickname}님!" : $"로그인 실패: {res.Message}";
        }

        private void OnRegisterRes(TcpPacket.S2C_RegisterRes res)
        {
            StatusMessage = res.Success ? "회원가입이 완료되었습니다. 로그인하세요." : $"회원가입 실패: {res.Message}";
        }

        private void OnMatchNoti(TcpPacket.S2C_MatchNoti noti)
        {
            ClearAllEntities();
            CurrentPhase = GamePhase.Countdown;
            StatusMessage = $"[룸 {noti.RoomId}] 매칭 완료! 게임 준비 중...";

            foreach (var p in noti.Players)
            {
                SpawnFish(p.PlayerId, p.Nickname, p.X, p.Y, p.Score, p.Scale);
            }
        }

        private void OnGameStartNoti(TcpPacket.S2C_GameStartNoti noti)
        {
            CurrentPhase = GamePhase.Playing;
            RemainTime = noti.LimitSeconds;
            StatusMessage = "🏁 게임 시작! 먹이를 먹고 상대 물고기를 포식하세요!";
        }

        private void OnSetItemNoti(TcpPacket.S2C_SetItemNoti noti)
        {
            if (_items.TryGetValue(noti.ItemId, out var existing))
            {
                existing.transform.position = new Vector3(noti.X, noti.Y, 0f);
            }
            else
            {
                var itemGo = new GameObject($"Item_{noti.ItemId}");
                var item = itemGo.AddComponent<ItemView>();
                item.Init(noti.ItemId, noti.X, noti.Y, noti.ScoreValue);
                _items[noti.ItemId] = item;
            }
        }

        private void OnGetItemNoti(TcpPacket.S2C_GetItemNoti noti)
        {
            if (_items.TryGetValue(noti.ItemId, out var item))
            {
                _items.Remove(noti.ItemId);
                item.PlayEatenAndDestroy();
            }

            if (_fishes.TryGetValue(noti.PlayerId, out var fish))
            {
                fish.Score = noti.CurrentScore;
                fish.TargetScale = noti.Scale;
            }
        }

        private void OnKillPlayerNoti(TcpPacket.S2C_KillPlayerNoti noti)
        {
            string killer = _fishes.TryGetValue(noti.MurdererId, out var k) ? k.Nickname : $"P{noti.MurdererId}";
            string prey = _fishes.TryGetValue(noti.DeadPlayerId, out var p) ? p.Nickname : $"P{noti.DeadPlayerId}";

            AddKillLog($"🐟 {killer}님이 {prey}님을 포식했습니다! (+{noti.GainedScore}점)");

            if (p != null)
            {
                p.Die();
            }
        }

        private void OnRespawnPlayerNoti(TcpPacket.S2C_RespawnPlayerNoti noti)
        {
            if (_fishes.TryGetValue(noti.PlayerId, out var fish))
            {
                fish.Respawn(noti.X, noti.Y);
            }
        }

        private void OnScoreUpdateNoti(TcpPacket.S2C_ScoreUpdateNoti noti)
        {
            if (_fishes.TryGetValue(noti.PlayerId, out var fish))
            {
                fish.Score = noti.Score;
                fish.TargetScale = noti.Scale;
            }
        }

        private void OnGameEndNoti(TcpPacket.S2C_GameEndNoti noti)
        {
            CurrentPhase = GamePhase.Finished;
            _gameEndResult = noti;
            StatusMessage = $"🏆 게임 종료! 승자: {noti.WinnerNickname} ({noti.FinalScore}점)";
        }

        private void OnTotalHistoryRes(TcpPacket.S2C_TotalHistoryRes res)
        {
            _historyList = res?.Histories ?? new List<TcpPacket.GameHistory>();
            _showHistoryPopup = true;
            _showRankingPopup = false;
            _showDropInPopup = false;
        }

        private void OnRankingRes(TcpPacket.S2C_RankingRes res)
        {
            _rankingList = res?.Rankings ?? new List<TcpPacket.RankingEntry>();
            _showRankingPopup = true;
            _showHistoryPopup = false;
            _showDropInPopup = false;
        }

        private void OnRoomListRes(TcpPacket.S2C_RoomListRes res)
        {
            _roomList = res?.Rooms ?? new List<TcpPacket.RoomSummary>();
        }

        private void OnLeaveRoomRes(TcpPacket.S2C_LeaveRoomRes res)
        {
            CurrentPhase = GamePhase.Lobby;
            ClearAllEntities();
            _gameEndResult = null;
            StatusMessage = res.Success ? "로비로 퇴장했습니다." : res.Message;
        }

        private void OnPlayerLeftNoti(TcpPacket.S2C_PlayerLeftNoti noti)
        {
            if (_fishes.TryGetValue(noti.PlayerId, out var fish))
            {
                Destroy(fish.gameObject);
                _fishes.Remove(noti.PlayerId);
            }
            AddKillLog($"🚪 {noti.Nickname}님이 방을 나갔습니다. ({noti.Reason})");
        }

        private void OnUdpStateReceived(List<UdpPacket.PlayerState> states)
        {
            foreach (var s in states)
            {
                if (_fishes.TryGetValue(s.PlayerId, out var fish))
                {
                    if (!fish.IsLocalPlayer)
                    {
                        fish.SetTargetState(s.X, s.Y, s.Score, s.Scale, s.Angle);
                    }
                }
                else
                {
                    // 진행 중 난입 또는 미스폰 플레이어 자동 생성
                    SpawnFish(s.PlayerId, s.Nickname, s.X, s.Y, s.Score, s.Scale);
                    if (_fishes.TryGetValue(s.PlayerId, out var newFish) && !newFish.IsLocalPlayer)
                    {
                        newFish.SetTargetState(s.X, s.Y, s.Score, s.Scale, s.Angle);
                    }
                }
            }
        }

        #endregion

        #region 엔티티 생성 및 관리

        private void SpawnFish(int playerId, string nickname, float x, float y, int score, float scale)
        {
            if (_fishes.ContainsKey(playerId)) return;

            bool isLocal = playerId == NetworkManager.Instance.MyPlayerId;
            Debug.Log($"[SpawnFish] PlayerId: {playerId}, Nickname: {nickname}, IsLocal: {isLocal} (MyPlayerId: {NetworkManager.Instance.MyPlayerId})");

            var fishGo = new GameObject($"Fish_{playerId}_{nickname}");
            fishGo.transform.position = new Vector3(x, y, 0f);

            var fish = fishGo.AddComponent<FishController>();

            // 색상: 로컬은 시안, 원격은 ID 기반 고유 색상
            Color fishColor = isLocal ? new Color(0.1f, 0.9f, 0.9f) : GetPlayerColor(playerId);
            fish.Init(playerId, nickname, isLocal, fishColor);
            fish.Score = score;
            fish.TargetScale = scale;

            _fishes[playerId] = fish;

            if (isLocal)
            {
                _localFish = fish;
                Debug.Log($"[GameManager] ✅ 내 물고기 로컬 조작 등록 완료: {nickname} (ID:{playerId})");
            }
        }

        private Color GetPlayerColor(int playerId)
        {
            Color[] palette = new Color[]
            {
                new Color(1f, 0.45f, 0.2f),  // 오렌지
                new Color(0.3f, 0.85f, 0.4f), // 라임 그린
                new Color(0.9f, 0.3f, 0.7f),  // 마젠타
                new Color(0.95f, 0.85f, 0.2f),// 옐로우
                new Color(0.6f, 0.4f, 0.95f)  // 바이올렛
            };
            return palette[Mathf.Abs(playerId) % palette.Length];
        }

        private void ClearAllEntities()
        {
            foreach (var f in _fishes.Values) if (f != null) Destroy(f.gameObject);
            _fishes.Clear();

            foreach (var item in _items.Values) if (item != null) Destroy(item.gameObject);
            _items.Clear();

            _localFish = null;
        }

        private void AddKillLog(string msg)
        {
            _killLogs.Add((msg, Time.time + 4.5f));
            if (_killLogs.Count > 5) _killLogs.RemoveAt(0);
        }

        #endregion

        #region 인게임 OnGUI 디버그/테스트 UI

        private const float BASE_WIDTH = 1280f;
        private const float BASE_HEIGHT = 720f;

        private void OnGUI()
        {
            // [해상도 반응형 스케일링] 1280x720 기준 매트릭스 변환 적용
            float scaleX = Screen.width / BASE_WIDTH;
            float scaleY = Screen.height / BASE_HEIGHT;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scaleX, scaleY, 1.0f));

            GUI.skin.label.fontSize = 15;
            GUI.skin.button.fontSize = 14;
            GUI.skin.textField.fontSize = 14;

            // 1. 좌상단: 내 상태 정보 / 로그인 박스
            float boxHeight = !NetworkManager.Instance.IsLoggedIn 
                ? (_showRegister ? 340f : 250f) 
                : (CurrentPhase == GamePhase.Lobby ? 320f : 210f);

            GUILayout.BeginArea(new Rect(20, 20, 360, boxHeight), GUI.skin.box);
            GUILayout.Label("🐟 FishGame Client (Unity 6)", EditorStylesBold());

            if (!NetworkManager.Instance.IsLoggedIn)
            {
                DrawLoginBox();
            }
            else
            {
                DrawInGameStatusBox();
            }
            GUILayout.EndArea();

            // 2. 중앙 상단: 타이머 및 안내
            if (CurrentPhase == GamePhase.Playing || CurrentPhase == GamePhase.Countdown)
            {
                GUIStyle centerStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = 24,
                    fontStyle = FontStyle.Bold
                };
                centerStyle.normal.textColor = Color.yellow;

                int min = (int)(RemainTime / 60);
                int sec = (int)(RemainTime % 60);
                string timeStr = $"남은 시간: {min:D2}:{sec:D2}";

                GUI.Label(new Rect(BASE_WIDTH * 0.5f - 150, 20, 300, 40), timeStr, centerStyle);
            }

            // 3. 우상단: 킬 로그 알림
            if (_killLogs.Count > 0)
            {
                GUILayout.BeginArea(new Rect(BASE_WIDTH - 340, 20, 320, 180));
                foreach (var log in _killLogs)
                {
                    GUI.color = new Color(1f, 0.9f, 0.3f, 0.9f);
                    GUILayout.Label(log.Log, GUI.skin.box);
                    GUI.color = Color.white;
                }
                GUILayout.EndArea();
            }

            // 4. 팝업 오버레이 창들 (전적, 랭킹, 난입)
            if (_showHistoryPopup)
            {
                DrawHistoryOverlay();
            }
            else if (_showRankingPopup)
            {
                DrawRankingOverlay();
            }
            else if (_showDropInPopup)
            {
                DrawDropInOverlay();
            }

            // 5. 게임 종료 결과 오버레이 창
            if (CurrentPhase == GamePhase.Finished && _gameEndResult != null)
            {
                DrawGameEndOverlay();
            }

            GUI.matrix = prevMatrix;
        }

        private void DrawLoginBox()
        {
            GUILayout.Label("서버 IP: " + NetworkManager.Instance.ServerIp);

            _showRegister = GUILayout.Toggle(_showRegister, "회원가입 모드 전환");

            var noWrapLabel = new GUIStyle(GUI.skin.label) { wordWrap = false };

            GUILayout.BeginHorizontal();
            GUILayout.Label("ID:", noWrapLabel, GUILayout.Width(65));
            _inputUsername = GUILayout.TextField(_inputUsername);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("PW:", noWrapLabel, GUILayout.Width(65));
            _inputPassword = GUILayout.PasswordField(_inputPassword, '*');
            GUILayout.EndHorizontal();

            if (_showRegister)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("닉네임:", noWrapLabel, GUILayout.Width(65));
                _inputNickname = GUILayout.TextField(_inputNickname);
                GUILayout.EndHorizontal();

                if (GUILayout.Button("회원가입 요청", GUILayout.Height(30)))
                {
                    _ = NetworkManager.Instance.RegisterAsync(_inputUsername, _inputPassword, _inputNickname);
                }
            }
            else
            {
                if (GUILayout.Button("로그인 (TCP 연결)", GUILayout.Height(30)))
                {
                    _ = NetworkManager.Instance.LoginAsync(_inputUsername, _inputPassword);
                }
            }

            GUILayout.Space(5);
            var statusStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
            statusStyle.normal.textColor = Color.yellow;
            GUILayout.Label(StatusMessage, statusStyle);
        }

        private void DrawInGameStatusBox()
        {
            var net = NetworkManager.Instance;
            GUILayout.Label($"접속 계정: {net.MyNickname} (ID:{net.MyPlayerId})");
            GUILayout.Label($"현재 위치: {(net.CurrentRoomId.HasValue ? $"GameRoom #{net.CurrentRoomId.Value}" : "로비 대기실")}");

            if (_localFish != null)
            {
                GUILayout.Label($"내 점수: {_localFish.Score}점 (크기: {_localFish.TargetScale:F2}배)");
            }

            GUILayout.Space(5);

            if (CurrentPhase == GamePhase.Lobby)
            {
                if (GUILayout.Button("🎮 빠른 게임 시작 (최대 10인)", GUILayout.Height(30)))
                {
                    _ = net.RequestMatchMakingAsync();
                    StatusMessage = "매칭 대기열에 등록되었습니다...";
                }

                if (GUILayout.Button("🚪 게임 난입 (Drop-in)", GUILayout.Height(28)))
                {
                    _showDropInPopup = true;
                    _showHistoryPopup = false;
                    _showRankingPopup = false;
                    _ = net.RequestRoomListAsync();
                }

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("📊 내 전적", GUILayout.Height(28)))
                {
                    _ = net.RequestTotalHistoryAsync();
                }
                if (GUILayout.Button("🏆 실시간 랭킹", GUILayout.Height(28)))
                {
                    _ = net.RequestRankingAsync();
                }
                GUILayout.EndHorizontal();

                if (GUILayout.Button("❌ 게임 종료", GUILayout.Height(26)))
                {
                    QuitGame();
                }
            }
            else // Countdown, Playing, Finished
            {
                if (GUILayout.Button("🏠 로비로 나가기 (기권)", GUILayout.Height(28)))
                {
                    _ = net.RequestLeaveRoomAsync();
                    StatusMessage = "방 퇴장 요청 전송...";
                }

                if (GUILayout.Button("❌ 게임 완전 종료", GUILayout.Height(26)))
                {
                    _ = net.RequestLeaveRoomAsync();
                    QuitGame();
                }
            }

            var statusStyle = new GUIStyle(GUI.skin.label) { wordWrap = true };
            statusStyle.normal.textColor = Color.green;
            GUILayout.Label(StatusMessage, statusStyle);
        }

        private void DrawGameEndOverlay()
        {
            float w = 460;
            float h = 360;
            Rect centerRect = new Rect((BASE_WIDTH - w) * 0.5f, (BASE_HEIGHT - h) * 0.5f, w, h);

            GUI.Box(centerRect, "🏆 게임 결과 (GAME OVER)");

            GUILayout.BeginArea(new Rect(centerRect.x + 20, centerRect.y + 40, w - 40, h - 50));
            GUIStyle winStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            winStyle.normal.textColor = Color.yellow;
            GUILayout.Label($"승자: {_gameEndResult.WinnerNickname} ({_gameEndResult.FinalScore}점)", winStyle);

            GUILayout.Space(10);
            GUILayout.Label("최종 순위표:", EditorStylesBold());

            int rank = 1;
            foreach (var r in _gameEndResult.FinalRankings)
            {
                GUILayout.Label($"{rank}위. {r.Nickname} - {r.Score}점 (크기: {r.Scale:F2}배)");
                rank++;
            }

            GUILayout.Space(15);
            if (GUILayout.Button("로비로 돌아가기", GUILayout.Height(35)))
            {
                _ = NetworkManager.Instance.RequestLeaveRoomAsync();
                CurrentPhase = GamePhase.Lobby;
                _gameEndResult = null;
                ClearAllEntities();
            }
            GUILayout.EndArea();
        }

        private void DrawHistoryOverlay()
        {
            float w = 660;
            float h = 450;
            Rect centerRect = new Rect((BASE_WIDTH - w) * 0.5f, (BASE_HEIGHT - h) * 0.5f, w, h);

            GUI.Box(centerRect, "📊 내 게임 전적 (MySQL 영구 기록)");

            GUILayout.BeginArea(new Rect(centerRect.x + 20, centerRect.y + 35, w - 40, h - 45));

            if (_historyList.Count == 0)
            {
                GUILayout.Label("기록된 전적이 없거나 MySQL에 접속되지 않았습니다.");
            }
            else
            {
                _historyScrollPos = GUILayout.BeginScrollView(_historyScrollPos, GUILayout.Height(330));

                var colHeaderStyle = new GUIStyle(GUI.skin.label) { wordWrap = false, fontStyle = FontStyle.Bold };

                GUILayout.BeginHorizontal("box");
                GUILayout.Label("일시", colHeaderStyle, GUILayout.Width(125));
                GUILayout.Label("결과", colHeaderStyle, GUILayout.Width(105));
                GUILayout.Label("순위", colHeaderStyle, GUILayout.Width(45));
                GUILayout.Label("점수", colHeaderStyle, GUILayout.Width(55));
                GUILayout.Label("K/D", colHeaderStyle, GUILayout.Width(55));
                GUILayout.Label("먹이", colHeaderStyle, GUILayout.Width(45));
                GUILayout.EndHorizontal();

                var noWrapRowStyle = new GUIStyle(GUI.skin.label) { wordWrap = false };

                foreach (var hItem in _historyList)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(hItem.PlayedAt.ToString("yy-MM-dd HH:mm"), noWrapRowStyle, GUILayout.Width(125));

                    // 직관적인 승리 / 패배 / 부전승 / 기권 표기
                    string statusKr;
                    Color statusCol;

                    if (hItem.Status == "OpponentLeft")
                    {
                        statusKr = "🏆 부전승";
                        statusCol = new Color(0.4f, 1f, 0.4f);
                    }
                    else if (hItem.Status == "Surrendered")
                    {
                        statusKr = "⚠️ 기권/탈주";
                        statusCol = new Color(1f, 0.4f, 0.4f);
                    }
                    else if (hItem.Status == "Aborted")
                    {
                        statusKr = "경기 취소";
                        statusCol = Color.yellow;
                    }
                    else // "Normal" 정상 종료 기록
                    {
                        if (hItem.RankInRoom == 1)
                        {
                            statusKr = "🏆 승리";
                            statusCol = new Color(1f, 0.9f, 0.2f);
                        }
                        else
                        {
                            statusKr = "패배";
                            statusCol = new Color(0.85f, 0.85f, 0.85f);
                        }
                    }

                    Color prevCol = GUI.color;
                    GUI.color = statusCol;
                    GUILayout.Label(statusKr, noWrapRowStyle, GUILayout.Width(105));
                    GUI.color = prevCol;

                    GUILayout.Label($"{hItem.RankInRoom}위", noWrapRowStyle, GUILayout.Width(45));
                    GUILayout.Label($"{hItem.FinalScore}점", noWrapRowStyle, GUILayout.Width(55));
                    GUILayout.Label($"{hItem.Kills}/{hItem.Deaths}", noWrapRowStyle, GUILayout.Width(55));
                    GUILayout.Label($"{hItem.ItemsEaten}개", noWrapRowStyle, GUILayout.Width(45));
                    GUILayout.EndHorizontal();
                }

                GUILayout.EndScrollView();
            }

            GUILayout.Space(8);
            if (GUILayout.Button("닫기", GUILayout.Height(30)))
            {
                _showHistoryPopup = false;
            }
            GUILayout.EndArea();
        }

        private void DrawRankingOverlay()
        {
            float w = 480;
            float h = 420;
            Rect centerRect = new Rect((BASE_WIDTH - w) * 0.5f, (BASE_HEIGHT - h) * 0.5f, w, h);

            GUI.Box(centerRect, "🏆 실시간 랭킹 순위표 (Redis Sorted Set)");

            GUILayout.BeginArea(new Rect(centerRect.x + 20, centerRect.y + 35, w - 40, h - 45));

            GUILayout.BeginHorizontal();
            GUILayout.Label("상위 10인 랭킹 (실시간 점수 기준)", EditorStylesBold());
            if (GUILayout.Button("🔄 새로고침", GUILayout.Width(100), GUILayout.Height(24)))
            {
                _ = NetworkManager.Instance.RequestRankingAsync();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(5);

            if (_rankingList.Count == 0)
            {
                GUILayout.Label("등록된 랭킹 데이터가 없습니다.");
            }
            else
            {
                _rankingScrollPos = GUILayout.BeginScrollView(_rankingScrollPos, GUILayout.Height(280));

                foreach (var rank in _rankingList)
                {
                    string medal = rank.Rank switch
                    {
                        1 => "🥇 1위",
                        2 => "🥈 2위",
                        3 => "🥉 3위",
                        _ => $"   {rank.Rank}위"
                    };

                    GUILayout.BeginHorizontal("box");
                    GUILayout.Label(medal, GUILayout.Width(70));
                    GUILayout.Label(rank.Nickname, GUILayout.Width(180));
                    GUILayout.Label($"{rank.Score}점", GUILayout.Width(80));
                    GUILayout.EndHorizontal();
                }

                GUILayout.EndScrollView();
            }

            GUILayout.Space(8);
            if (GUILayout.Button("닫기", GUILayout.Height(30)))
            {
                _showRankingPopup = false;
            }
            GUILayout.EndArea();
        }

        private void DrawDropInOverlay()
        {
            float w = 560;
            float h = 420;
            Rect centerRect = new Rect((BASE_WIDTH - w) * 0.5f, (BASE_HEIGHT - h) * 0.5f, w, h);

            GUI.Box(centerRect, "🚪 게임 난입 (Drop-in Matching)");

            GUILayout.BeginArea(new Rect(centerRect.x + 20, centerRect.y + 35, w - 40, h - 45));

            GUILayout.BeginHorizontal();
            GUILayout.Label("진행 중인 게임방 목록:", EditorStylesBold());
            if (GUILayout.Button("🔄 새로고침", GUILayout.Width(100), GUILayout.Height(24)))
            {
                _ = NetworkManager.Instance.RequestRoomListAsync();
            }
            GUILayout.EndHorizontal();

            _roomScrollPos = GUILayout.BeginScrollView(_roomScrollPos, GUILayout.Height(200));

            if (_roomList.Count == 0)
            {
                GUILayout.Label("현재 진행 중인 방이 없습니다.");
            }
            else
            {
                foreach (var room in _roomList)
                {
                    GUILayout.BeginHorizontal("box");
                    string playersStr = string.Join(", ", room.PlayerNames);
                    GUILayout.Label($"방 #{room.RoomId} [{room.State}] ({room.PlayerCount}/{room.MaxPlayers}명)\n유저: {playersStr}");

                    if (GUILayout.Button("난입하기", GUILayout.Width(80), GUILayout.Height(35)))
                    {
                        _ = NetworkManager.Instance.RequestDropInAsync(room.RoomId.ToString());
                        _showDropInPopup = false;
                    }
                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.EndScrollView();

            GUILayout.Space(5);
            GUILayout.Label("또는 대상 방 번호 / 플레이어 닉네임 직접 입력:");
            GUILayout.BeginHorizontal();
            _inputDropInTarget = GUILayout.TextField(_inputDropInTarget, GUILayout.Height(28));
            if (GUILayout.Button("난입 요청", GUILayout.Width(90), GUILayout.Height(28)))
            {
                if (!string.IsNullOrWhiteSpace(_inputDropInTarget))
                {
                    _ = NetworkManager.Instance.RequestDropInAsync(_inputDropInTarget);
                    _showDropInPopup = false;
                }
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            if (GUILayout.Button("닫기", GUILayout.Height(30)))
            {
                _showDropInPopup = false;
            }
            GUILayout.EndArea();
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private GUIStyle EditorStylesBold()
        {
            return new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        }

        #endregion
    }
}
