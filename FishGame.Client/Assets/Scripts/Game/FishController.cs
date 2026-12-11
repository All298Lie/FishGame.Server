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
        private float _currentAngle = 0f;
        private float _targetAngle = 0f;
        private float _sendTimer = 0f;
        private const float SEND_INTERVAL = 0.033f; // 30fps 주기 전송 (약 33ms)

        // 렌더링 서브 컴포넌트
        private SpriteRenderer _bodyRenderer;
        private SpriteRenderer _tailRenderer;
        private SpriteRenderer _eyeRenderer;
        private TextMesh _nameLabel;
        private Transform _visualRoot;
        private Color _baseBodyColor;
        private Color _baseTailColor;
        private float _invulnerableTimer = 0f;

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

            _baseBodyColor = bodyColor;
            _baseTailColor = _tailRenderer.color;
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

            // 4. 무적 시간 스프라이트 알파 깜빡임 효과
            if (_invulnerableTimer > 0f)
            {
                _invulnerableTimer -= Time.deltaTime;
                // 0.2 ~ 0.8 사이를 빠르게 왕복하며 깜빡임
                float alpha = Mathf.PingPong(Time.time * 10f, 0.6f) + 0.2f;
                SetVisualAlpha(alpha);

                if (_invulnerableTimer <= 0f)
                {
                    _invulnerableTimer = 0f;
                    SetVisualAlpha(1.0f);
                }
            }

            UpdateLabel();
        }

        private void HandleLocalMovement()
        {
            float h = 0f;
            float v = 0f;

            // Unity 6 New Input System 전용 조작
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) h -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) h += 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
            }

            Vector3 moveDir = new Vector3(h, v, 0f).normalized;

            if (moveDir.sqrMagnitude > 0.001f)
            {
                // [크기별 차등 속도 밸런싱] 작은 물고기는 민첩(5.6), 거대 물고기는 육중(최소 2.8)
                float currentSpeed = Mathf.Max(2.8f, 5.6f - (TargetScale - 1.0f) * 1.6f);
                Vector3 newPos = transform.position + moveDir * currentSpeed * Time.deltaTime;

                // 맵 경계 클램핑
                newPos.x = Mathf.Clamp(newPos.x, GameConfig.MAP_MIN_X, GameConfig.MAP_MAX_X);
                newPos.y = Mathf.Clamp(newPos.y, GameConfig.MAP_MIN_Y, GameConfig.MAP_MAX_Y);
                transform.position = newPos;

                // 유영 진행 방향으로 물고기 머리 회전 (크기에 따라 묵직한 선회 반영)
                float turnSpeed = Mathf.Max(260f, 540f - (TargetScale - 1.0f) * 160f);
                _currentAngle = Mathf.Atan2(moveDir.y, moveDir.x) * Mathf.Rad2Deg;
                _visualRoot.rotation = Quaternion.RotateTowards(
                    _visualRoot.rotation, Quaternion.Euler(0, 0, _currentAngle), Time.deltaTime * turnSpeed);
            }

            // 초당 30회(33ms) 주기로 서버에 UDP MOVE 패킷(위치 + 현재 보간된 실제 각도) 발송
            _sendTimer += Time.deltaTime;
            if (_sendTimer >= SEND_INTERVAL)
            {
                _sendTimer = 0f;
                // [회전각 동기화 정밀 보정] 목표 각도가 아닌 실제 렌더링 중인 현재 보간 각도를 전송
                float actualAngle = _visualRoot.eulerAngles.z;
                NetworkManager.Instance.SendMove(transform.position.x, transform.position.y, actualAngle);
            }
        }

        private void HandleRemoteInterpolation()
        {
            // 1. 목표 위치로 부드러운 위치 보간 (Interpolation)
            transform.position = Vector3.Lerp(
                transform.position, _targetPosition, Time.deltaTime * GameConfig.POSITION_LERP_SPEED);

            // 2. 서버에서 전송받은 실제 각도로 부드럽게 회전 보간 (360도 경계 처리)
            _visualRoot.rotation = Quaternion.RotateTowards(
                _visualRoot.rotation, Quaternion.Euler(0, 0, _targetAngle), Time.deltaTime * 540f);
        }

        public void SetTargetState(float targetX, float targetY, int score, float scale, float targetAngle = 0f)
        {
            _targetPosition = new Vector3(targetX, targetY, 0f);
            Score = score;
            TargetScale = scale;
            _targetAngle = targetAngle;
        }

        public void UpdateLabel()
        {
            if (_nameLabel == null) return;
            _nameLabel.text = $"{Nickname}\n[{Score}점]";
        }

        public void Die()
        {
            IsAlive = false;
            _invulnerableTimer = 0f;
            SetVisualAlpha(1.0f);
            _visualRoot.gameObject.SetActive(false);
            if (_nameLabel != null) _nameLabel.text = $"{Nickname}\n(사망 - 리스폰 중...)";
        }

        public void Respawn(float x, float y, float invulnerableDuration = 3.0f)
        {
            IsAlive = true;
            transform.position = new Vector3(x, y, 0f);
            _targetPosition = transform.position;
            Score = 1;
            TargetScale = 1.0f;
            transform.localScale = Vector3.one;

            _visualRoot.gameObject.SetActive(true);
            _invulnerableTimer = invulnerableDuration;
            UpdateLabel();
        }

        private void SetVisualAlpha(float alpha)
        {
            if (_bodyRenderer != null)
            {
                Color c = _baseBodyColor;
                c.a = alpha;
                _bodyRenderer.color = c;
            }
            if (_tailRenderer != null)
            {
                Color c = _baseTailColor;
                c.a = alpha;
                _tailRenderer.color = c;
            }
            if (_eyeRenderer != null)
            {
                Color c = Color.white;
                c.a = alpha;
                _eyeRenderer.color = c;
            }
        }
    }
}
