using FishGame.Config;
using FishGame.Network;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FishGame.Game
{
    /// <summary>
    /// 개별 물고기 캐릭터 제어 컴포넌트
    /// (로컬 플레이어 WASD 유영 조작 or 원격 플레이어 30fps 위치/크기 보간)
    /// </summary>
    public class FishController : MonoBehaviour
    {
        [Header("식별 정보")]
        public int PlayerId;
        public string Nickname = "Fish";
        public bool IsLocalPlayer = false;

        [Header("실시간 상태")]
        public int Score = 1;
        public float TargetScale = 1.0f;
        public bool IsAlive = true;

        [Header("이동 및 보간")]
        public float MoveSpeed = 5.0f;
        private Vector3 _targetPosition;
        private float _sendTimer = 0f;
        private const float SEND_INTERVAL = 0.033f; // 30fps 주기 전송 (약 33ms)

        // 렌더링 서브 컴포넌트
        private SpriteRenderer _bodyRenderer;
        private SpriteRenderer _tailRenderer;
        private SpriteRenderer _eyeRenderer;
        private TextMesh _nameLabel;
        private Transform _visualRoot;

        public void Init(int playerId, string nickname, bool isLocal, Color bodyColor)
        {
            PlayerId = playerId;
            Nickname = nickname;
            IsLocalPlayer = isLocal;
            _targetPosition = transform.position;

            BuildVisuals(bodyColor);
            UpdateLabel();
        }

        private void BuildVisuals(Color bodyColor)
        {
            _visualRoot = new GameObject("VisualRoot").transform;
            _visualRoot.SetParent(transform, false);

            // 1. 몸통 스프라이트
            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(_visualRoot, false);
            _bodyRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _bodyRenderer.sprite = SpriteFactory.FishBody;
            _bodyRenderer.color = bodyColor;
            _bodyRenderer.sortingOrder = IsLocalPlayer ? 10 : 5;

            // 2. 꼬리 스프라이트
            var tailGo = new GameObject("Tail");
            tailGo.transform.SetParent(_visualRoot, false);
            tailGo.transform.localPosition = new Vector3(-0.4f, 0f, 0f);
            tailGo.transform.localScale = new Vector3(0.5f, 0.5f, 1f);
            _tailRenderer = tailGo.AddComponent<SpriteRenderer>();
            _tailRenderer.sprite = SpriteFactory.Circle;
            _tailRenderer.color = Color.Lerp(bodyColor, Color.black, 0.2f);
            _tailRenderer.sortingOrder = _bodyRenderer.sortingOrder - 1;

            // 3. 눈 스프라이트
            var eyeGo = new GameObject("Eye");
            eyeGo.transform.SetParent(_visualRoot, false);
            eyeGo.transform.localPosition = new Vector3(0.25f, 0.12f, 0f);
            eyeGo.transform.localScale = Vector3.one * 0.2f;
            _eyeRenderer = eyeGo.AddComponent<SpriteRenderer>();
            _eyeRenderer.sprite = SpriteFactory.Circle;
            _eyeRenderer.color = Color.white;
            _eyeRenderer.sortingOrder = _bodyRenderer.sortingOrder + 1;

            var pupilGo = new GameObject("Pupil");
            pupilGo.transform.SetParent(eyeGo.transform, false);
            pupilGo.transform.localPosition = new Vector3(0.2f, 0f, 0f);
            pupilGo.transform.localScale = Vector3.one * 0.5f;
            var pupilRenderer = pupilGo.AddComponent<SpriteRenderer>();
            pupilRenderer.sprite = SpriteFactory.Circle;
            pupilRenderer.color = Color.black;
            pupilRenderer.sortingOrder = _eyeRenderer.sortingOrder + 1;

            // 4. 닉네임 & 점수 TextMesh 라벨
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            _nameLabel = labelGo.AddComponent<TextMesh>();
            _nameLabel.anchor = TextAnchor.MiddleCenter;
            _nameLabel.alignment = TextAlignment.Center;
            _nameLabel.characterSize = 0.08f;
            _nameLabel.fontSize = 32;
            _nameLabel.color = IsLocalPlayer ? Color.cyan : Color.white;
        }

        private void Update()
        {
            if (!IsAlive) return;

            // 1. 크기(Scale) 보간
            transform.localScale = Vector3.Lerp(
                transform.localScale, Vector3.one * TargetScale, Time.deltaTime * 6f);

            // 2. 조작 및 이동 처리
            if (IsLocalPlayer)
            {
                HandleLocalMovement();
            }
            else
            {
                HandleRemoteInterpolation();
            }

            // 3. 꼬리 살랑살랑 애니메이션
            if (_tailRenderer != null)
            {
                float tailAngle = Mathf.Sin(Time.time * 12f) * 15f;
                _tailRenderer.transform.localRotation = Quaternion.Euler(0, 0, tailAngle);
            }

            UpdateLabel();
        }

        private void HandleLocalMovement()
        {
            float h = 0f;
            float v = 0f;

            // 1. New Input System 지원 (Unity 6 기본 활성)
            if (Keyboard.current != null)
            {
                var kb = Keyboard.current;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }

            // 2. Legacy Input Manager 폴백 (Both 모드)
            if (h == 0f && v == 0f)
            {
                try
                {
                    if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
                    if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
                    if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
                    if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
                }
                catch { }
            }

            Vector3 moveDir = new Vector3(h, v, 0f).normalized;

            if (moveDir.sqrMagnitude > 0.001f)
            {
                // 크기에 따라 약간의 묵직한 가속도 반영
                float currentSpeed = Mathf.Max(2.5f, MoveSpeed - (TargetScale - 1f) * 0.4f);
                Vector3 newPos = transform.position + moveDir * currentSpeed * Time.deltaTime;

                // 맵 경계 클램핑
                newPos.x = Mathf.Clamp(newPos.x, GameConfig.MAP_MIN_X, GameConfig.MAP_MAX_X);
                newPos.y = Mathf.Clamp(newPos.y, GameConfig.MAP_MIN_Y, GameConfig.MAP_MAX_Y);
                transform.position = newPos;

                // 유영 진행 방향으로 물고기 회전
                float targetAngle = Mathf.Atan2(moveDir.y, moveDir.x) * Mathf.Rad2Deg;
                _visualRoot.rotation = Quaternion.Lerp(_visualRoot.rotation, Quaternion.Euler(0, 0, targetAngle), Time.deltaTime * 12f);
            }

            // 초당 30회(33ms) 주기로 서버에 UDP MOVE 패킷 발송
            _sendTimer += Time.deltaTime;
            if (_sendTimer >= SEND_INTERVAL)
            {
                _sendTimer = 0f;
                NetworkManager.Instance.SendMove(transform.position.x, transform.position.y);
            }
        }

        private void HandleRemoteInterpolation()
        {
            // 목표 위치로 부드러운 위치 보간 (Interpolation)
            Vector3 prevPos = transform.position;
            transform.position = Vector3.Lerp(
                transform.position, _targetPosition, Time.deltaTime * GameConfig.POSITION_LERP_SPEED);

            Vector3 delta = transform.position - prevPos;
            if (delta.sqrMagnitude > 0.0001f)
            {
                float targetAngle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                _visualRoot.rotation = Quaternion.Lerp(_visualRoot.rotation, Quaternion.Euler(0, 0, targetAngle), Time.deltaTime * 10f);
            }
        }

        public void SetTargetState(float targetX, float targetY, int score, float scale)
        {
            _targetPosition = new Vector3(targetX, targetY, 0f);
            Score = score;
            TargetScale = scale;
        }

        public void UpdateLabel()
        {
            if (_nameLabel == null) return;
            _nameLabel.text = $"{Nickname}\n[{Score}점]";
        }

        public void Die()
        {
            IsAlive = false;
            _visualRoot.gameObject.SetActive(false);
            if (_nameLabel != null) _nameLabel.text = $"{Nickname}\n(사망 - 리스폰 중...)";
        }

        public void Respawn(float x, float y)
        {
            IsAlive = true;
            transform.position = new Vector3(x, y, 0f);
            _targetPosition = transform.position;
            Score = 1;
            TargetScale = 1.0f;
            transform.localScale = Vector3.one;

            _visualRoot.gameObject.SetActive(true);
            UpdateLabel();
        }
    }
}
