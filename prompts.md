# prompts.md

## 1. 사용한 AI
- Gemini CLI (Google Gemini)

## 2. 프롬프트 내역

### [과제 분석 및 프로젝트 설정] 기말과제 요구사항 분석 및 rules.md, prompts.md 세팅
- **일시:** 2026-12-10
- **프롬프트:** "교수님이 주신 FinalExamNoti.pdf 파일을 읽고 교수님이 어떤 결과물을 원하는지 파악해서 알아보기 쉽게 rules.md 파일로 정리해줘. 그리고 README.md의 물고기 게임 기획이 기말 작업물로 적정한지 확인하고 prompts.md를 자동 기록할 수 있게 설정해줘."
- **결과를 어떻게 썼나:** 그대로
- **내가 고친 부분:** FinalExamNoti.pdf를 바탕으로 6대 학습요소(TCP, UDP, 서버 권위 판정, MySQL, Redis, Mongo), 필수 제출물 4종, DB 로컬 접속 규칙을 포함한 `rules.md`를 구성하고, `GEMINI.md`를 통해 프롬프트 자동 기록 파이프라인을 구축함.

### [개발 환경 구축] 솔루션 생성, 서버 뼈대 복사 및 클라이언트/DB 디렉터리 구성
- **일시:** 2026-12-10
- **프롬프트:** "해당 방법으로 환경 세팅을 진행해줘. 유니티 클라이언트의 경우 폴더를 만들어서 내가 하고싶은 버전으로 생성해서 추가하면 될까?"
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 10주차 실습자료 최신 아키텍처(TCP, UDP, GameLoop, DB/Cache 모듈)를 기반으로 `FishGame.Server` 프로젝트를 구성하고 `FishGame.sln` 솔루션에 연동하여 정상 빌드 확인. Unity 프로젝트 추가 시 대용량 파일이 커밋되지 않도록 `.gitignore`에 Unity ignore 룰 및 `dbsettings.json` 예외 처리 반영, `FishGame.Client` 안내 디렉터리와 `sql/schema.sql` 초기화 스크립트 작성.

### [구조 리팩토링] 실습 모듈 통복사 제거 및 단계별 모듈 이식 전략 전환
- **일시:** 2026-12-10
- **프롬프트:** "교수님은 기존 모듈은 그대로 복사해가길 원하신건 아닐거같은데 이후에 작업 진행할때 필요한 부분에 맞게 그때그때 찾아서 가져오는건 어떨까?"
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 통째로 복사된 배틀아레나 종속 코드(체력/스킬/투사체 등)를 모두 제거하여 `FishGame.Server`를 깨끗한 백지 상태로 정리함. 향후 물고기 게임의 패킷 규격과 룰에 맞춰 실습자료에서 검증된 핵심 메커니즘(TCP 패킷 처리, UDP 동기화, 틱 루프 등)을 필요한 시점마다 단계적으로 구현·연동하는 방향으로 전환.

### [프로토콜 확정 및 아키텍처 문서화] TCP/UDP 분담 확정, README 갱신 및 Project_Architecture.md 작성
- **일시:** 2026-12-10
- **프롬프트:** "그럼 해당 구조를 확정하고 확정한 구조를 README.md에 업데이트 먼저 진행해줘. 그리고 이후 AI로 작업할때 편리하고, 토큰을 좀 덜 소비할 수 있게 Project_Architecture.md 파일을 생성해서 해당 파일에 프로젝트 시스템 아키텍처와 네비게이션 맵을 만들어줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 강의 5주차 실습 규격에 맞추어 UDP 이동 동기화(`MOVE|...`, `STATE|...`)와 TCP 길이 머리말 패킷(인증, 방 입장, 서버 권위 판정 등)의 역할을 명확히 분담하여 `README.md`를 최신화함. 또한 향후 AI 작업 시 토큰 소비를 최소화하고 컨텍스트를 즉시 파악할 수 있도록 전체 시스템 계층 구조, 디렉터리 네비게이션 맵, 데이터 파이프라인, 작업별 핀포인트 인덱스를 담은 `Project_Architecture.md` 문서를 생성함.

### [프로토콜 구현] TCP/UDP 분리 패킷 정의(Packets.cs) 및 패킷 헬퍼(PacketHelper.cs) 구현
- **일시:** 2026-12-10
- **프롬프트:** "패킷 정의를 해주면 좋을거같은데 혹시 패킷 파일 안에 UDP, TCP 처럼 네트워크 방식에 따라 내부 클래스나 네임스페이스를 다르게 하는 방식이 분리되어 보여 좋아보이는데 어떻게 생각해? 그럼 해당 방식으로 작업을 진행해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** TCP와 UDP 프로토콜 간의 혼동과 전송 실수를 방지하기 위해 `TcpPacket`과 `UdpPacket` 정적 클래스로 패킷을 명확히 분리 정의함. TCP는 4바이트 길이 머리말 기반 DTO 구조체 및 JSON 직렬화 방식으로 작성하고, UDP는 5주차 실습 규격에 맞춘 `MOVE` 파서/포맷터 및 `StringBuilder` 기반 30fps `STATE` 브로드캐스트 유틸리티를 구현함. 아울러 비정상 길이 패킷 방어 로직이 포함된 `PacketHelper.cs`를 구현하고 빌드 검증을 완료함.

### [네트워크 코어 구현] 비동기 다중 접속 TCP 서버 및 세션 수신 루프 구현
- **일시:** 2026-12-10
- **프롬프트:** "서버 네트워크 코어 계층(ClientSession, TcpServer, SessionManager) 작업을 진행해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 포트 7777 바인딩 및 비동기 다중 Accept 루프를 담당하는 `TcpServer.cs`와 스레드 안전한 세션 컬렉션을 관리하는 `SessionManager.cs`를 구현함. 개별 접속자마다 독립된 비동기 수신 태스크(Fire-and-forget)를 구동하는 `ClientSession.cs`를 작성하고, 패킷 ID별 분기 처리기(로그인, 회원가입, 닉네임 중복확인, 매칭, 난입, 전적)와 Graceful Shutdown을 지원하는 `Program.cs`를 완성하여 빌드 검증을 마침.

### [실시간 동기화 구현] 30fps 위치 브로드캐스트 UDP 서버(UdpServer.cs) 구현
- **일시:** 2026-12-10
- **프롬프트:** "실시간 이동을 위한 UDP 서버 구현(Network/UdpServer.cs) 작업을 먼저 진행해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 포트 7778에서 클라이언트의 `MOVE|플레이어ID|seq|X|Y` 패킷을 비동기로 수신하고, 첫 수신 시 UDP EndPoint를 세션에 자동 매핑하며 오래된 패킷(`seq <= LastSeq`)을 필터링하는 역전 방어 로직을 구현함. 30fps(33ms) 주기로 활성 유저의 위치/점수/크기를 `STATE|...` 포맷으로 조립하여 전체 클라이언트에게 브로드캐스트하는 루프를 작성하고, `Program.cs`에서 TCP 서버와 함께 병렬 구동(`Task.WhenAll`) 및 동시 종료되도록 연동함.

### [게임 코어 구현] 룸 매칭(RoomManager) 및 독립 30fps 틱 루프(GameRoom) 구현
- **일시:** 2026-12-10
- **프롬프트:** "룸 매칭 및 게임 틱 루프 구현해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 최소 2인 이상 모였을 때 자동으로 방을 생성하여 진입시키는 매칭 대기열과 진행 중인 방으로의 난입(Drop-in)을 총괄하는 `RoomManager.cs`를 구현함. 방마다 독립된 라이프사이클을 갖는 `GameRoom.cs`를 구현하여, 3초 카운트다운(`S2C_GameStartNoti`) 후 30fps 틱 루프 및 3분 제한시간 타이머를 가동하고, 300점 도달 또는 시간 초과 시 승자 및 순위표 통지(`S2C_GameEndNoti`)와 5초 사망 리스폰 큐(`S2C_RespawnPlayerNoti`)를 완성함. 아울러 `UdpServer`의 위치 브로드캐스트를 룸 단위 격리 방식으로 연동하여 빌드 검증을 완료함.

### [서버 권위 판정 구현] 아이템 스폰/습득 및 30% 겹침 포식(PK) 판정 엔진 구현
- **일시:** 2026-12-10
- **프롬프트:** "서버 권위 판정부터 구현해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 클라이언트가 임의로 판정 결과를 선언할 수 없도록 서버 틱 루프에서만 구동되는 권위 물리 판정 엔진(`PhysicsJudge.cs`, `Item.cs`)을 구현함. 점수 비례 물고기 크기(`Scale`) 계산 및 아이템 충돌(`CheckItemCollision`), 그리고 두 원의 교차 면적 적분 공식을 이용한 피식자 면적 대비 30% 이상 겹침 포식(`CanEatPlayer`) 판정 알고리즘을 완성함. `GameRoom.cs` 틱 루프에 40개 먹이 아이템 스폰/리스폰 큐와 포식 시 점수 흡수, 킬/데스 통계 갱신 및 `S2C_KillPlayerNoti`, `S2C_GetItemNoti` 브로드캐스트를 연동하고, `FishGame.Tests` 단위 테스트 6종을 작성하여 100% 검증 통과 완료.

### [데이터베이스 연동] MySQL, Redis, MongoDB 3대장 스토리지 및 비동기 저장 큐(SaveQueue) 구축
- **일시:** 2026-12-10
- **프롬프트:** "DB 연동 작업을 우선해볼까? 각 DB와 게임 서버를 각각의 컨테이너로서 구성되도록 구조를 짜고싶은데 어떨까?"
- **결과를 어떻게 썼나:** 고쳐서 (채점 환경 및 디버깅 생산성 리스크를 고려하여 도커화 대신 localhost 기반 직접 연동 구조 채택)
- **내가 고친 부분:** 강의 8, 9, 10주차 실습 패턴을 완전히 계승하여 `Storage/` 계층 5종 모듈(`DbConfig.cs`, `MySqlManager.cs`, `RedisManager.cs`, `MongoManager.cs`, `SaveQueue.cs`)을 구축함. MySQL에 SHA-256 계정 인증, 회원가입 중복 체크, 트랜잭션 전적 저장을 구현하고, Redis Sorted Set(`ZADD`, `ZREVRANGE`) 기반 실시간 점수 순위표 캐시를 연동했으며, MongoDB에 매치별 플레이 타임라인(킬, 아이템 습득, 리스폰) BSON 로그 문서를 저장하도록 설계함. `SaveQueue`를 통해 게임 틱 루프에 0.1ms 지연도 주지 않는 비동기 Channel 파이프라인을 완성하고, DB 미연동 시에도 게스트 모드로 안전 구동되는 Graceful Fallback 처리 및 단위 테스트 9종 검증 완료.

### [클라이언트 네트워크] Unity 6 TCP/UDP 네트워크 통신 레이어 및 싱글톤 NetworkManager 구축
- **일시:** 2026-12-10
- **프롬프트:** "유니티 클라이언트 네트워크 기반 구축 작업을 진행해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** Unity 6 환경에서 서버와 100% 동일한 패킷 규격(4바이트 길이 머리말 + UTF-8 JSON 본문)을 송수신할 수 있도록 `FishGame.Client/Assets/Scripts/`에 `Protocol/`, `Network/`, `Config/` 계층을 구축함. `manifest.json`에 `com.unity.nuget.newtonsoft-json` 의존성을 안전 주입하고, `ConcurrentQueue` 기반 메인 스레드 안전 디스패처를 탑재한 `TcpNetworkClient.cs`와 Windows ICMP 오류 방어 및 초저지연 MOVE 송신/STATE 수신을 담당하는 `UdpNetworkClient.cs`를 구현함. 이를 총괄하는 싱글톤 `NetworkManager.cs`를 작성하고, `FishGame.Tests`에 UDP 프로토콜 대칭성 및 JSON 패킷 추출 단위 테스트 3종을 추가하여 총 12종 단위 테스트 100% 통과 완료.

### [클라이언트 게임플레이] GameManager, FishController 및 절차적 렌더링/보간 시스템 구축
- **일시:** 2026-12-10
- **프롬프트:** "게임매니저와 피시컨트롤러 작업해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 외부 에셋 파일 의존성 없이 압축 해제 후 즉시 렌더링되도록 런타임 절차적 스프라이트 생성기(`SpriteFactory.cs`)를 구현하고, WASD 유영 조작, 30fps UDP `MOVE` 전송, 원격 플레이어 30fps 위치/회전/크기 선형 보간(Interpolation) 및 사망/리스폰 시각 효과를 담은 `FishController.cs`를 구현함. 먹이 시각화(`ItemView.cs`), 2D 정사영 심해 카메라 추적, 아레나 테두리 렌더링, OnGUI 기반 로그인/매칭/3분 타이머/킬 로그/최종 순위표 HUD를 갖춘 `GameManager.cs`와 자동 부팅(`Bootstrap.cs`)을 연동함.

### [버그 수정] 유니티 클라이언트 S2C_DropInRes.RoomId 컴파일 에러 해결
- **일시:** 2026-12-10
- **프롬프트:** "확인하려했는데 유니티 클라이언트를 켜서 확인해보니깐 패킷 관련해서 컴파일 오류가 뜨는데 확인해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** Unity Editor.log를 분석하여 `NetworkManager.cs(206,37)`에서 `TcpPacket.S2C_DropInRes` 패킷 모델에 `RoomId` 필드가 누락되어 발생한 `CS1061` 컴파일 오류를 식별함. 서버 및 클라이언트의 `Packets.cs` 내 `S2C_DropInRes` 클래스에 `public int RoomId { get; set; }` 프로퍼티를 추가하고, `RoomManager.cs`에서 난입 성공 시 해당 방 ID를 담아 응답하도록 일치 수정하여 Unity 에디터 컴파일 에러를 100% 해소함.

### [버그 수정] 중복 로그인 차단, 중복 매칭 방어 및 Unity 6 조작 먹통(Input System) 해결
- **일시:** 2026-12-10
- **프롬프트:** "테스트를 해봤는데 문제가 있어. 회원가입을 했는데 현재 접속중인 아이디로 중복 접속이 가능해. 중복 접속한 아이디로 매칭이 가능해. 중복 접속한 아이디로 매칭을 잡고, 플레이에 들어가니깐 조작이 안돼."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:** 
  1. `SessionManager.cs`에 `FindByDbUserId`를 신설하고 `ClientSession.cs`의 `HandleLoginAsync`에서 동일 DB 계정(DbUserId) 또는 동일 닉네임으로 접속 중인 세션을 검색하여 즉시 거부(`Success = false`)하도록 중복 로그인 방어를 구현함.
  2. `RoomManager.cs`의 `EnqueueMatchingAsync`에 동일 닉네임/세션 중복 대기열 진입 차단 로직을 추가함.
  3. Unity 6 프로젝트의 `ProjectSettings.asset`에서 `activeInputHandler`가 `1`(New Input System 전용)로 설정되어 있어 레거시 `Input.GetKey` 호출 시 `InvalidOperationException`이 발생하던 문제를 파악함. `activeInputHandler`를 `2`(Both)로 변경하고, `FishController.cs`에 `UnityEngine.InputSystem.Keyboard.current` 기반 최신 입력 및 레거시 폴백을 병행하는 하이브리드 입력 체계를 구축하여 WASD 조작 먹통 문제를 완전 해결함.

### [UI/UX 개선 및 네트워크 고도화] 해상도 스케일링, 레이아웃 보정, 회전각(Angle) 동기화 및 New Input 전용 전환
- **일시:** 2026-12-10
- **프롬프트:** "플레이 테스트 해봤어. 또 피드백할걸 가져왔어. 1. UI부분이 어느 해상도든 똑같은 크기인것 2. 로그인했을때에는 로그인 관련 메세지가 뜨는 반면, 회원가입할 때는 회원가입관련 메세지가 가려져서 안보이는 문제 3. 닉네임 입력 부분 textfield 길이가 길어서 닉네임: 이라고 적힌 텍스트 부분이 닉네임\n: 처럼 2줄로 보이는 문제 4. 캐릭터가 타원형이라서 움직이는 방향에 따라 보이는 각도가 다른데 인게임에서는 동일하게 보이지 않는 문제(패킷에 바라보는 방향도 추가해야될것같음) 대충 이정도가 있는거같고, 추가로 만약에 조작 관련 시스템을 2종류 다 가능하게 해놨다면 유니티6 신규 인풋시스템으로만 작동하도록 수정해줘."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:**
  1. `GameManager.cs`의 `OnGUI()`에 1280x720 가상 해상도 기준 `GUI.matrix` 변환 행렬을 적용하여 어떤 해상도(FHD, QHD, 4K 등)에서도 UI 크기와 비율이 일정하게 유지되도록 해상도 반응형 스케일링을 구현함.
  2. 회원가입 모드 전환 시 좌상단 입력창 높이를 250px에서 340px로 동적 확장하고 `StatusMessage`에 줄바꿈 스타일을 부여하여 메시지가 가려지는 문제를 해결함.
  3. 라벨 너비를 65px로 확장하고 `wordWrap = false`를 적용하여 '닉네임:' 라벨이 2줄로 줄바꿈되는 현상을 해결함.
  4. UDP `MOVE` 및 `STATE` 패킷에 회전각(`Angle`) 필드를 추가(`Packets.cs`, `UdpServer.cs`, `UdpNetworkClient.cs`)하여 로컬 물고기가 바라보는 각도를 30fps로 동기화하고, 원격 물고기(`FishController.cs`)가 멈춰 있을 때도 상대방 화면에 동일한 방향을 바라보도록 `_targetAngle` 회전 보간을 완성함.
  5. `ProjectSettings.asset`을 `activeInputHandler: 1`로 재지정하고, `FishController.cs`에서 레거시 폴백을 제거하여 Unity 6 New Input System(`Keyboard.current`) 전용으로 깔끔하게 조작 시스템을 단일화함.

### [로비 고도화 및 예외 처리] 로비 심화(매칭/난입/전적/랭킹), 방 나가기 및 비정상 상황(탈주/부전승) 전적 기록 시스템 구현
- **일시:** 2026-12-10
- **프롬프트:** "작업 로드맵에서 추가하고싶은게 있어. 하나, 로비 심화. 매칭 시작, 게임 난입, 전적 확인, 랭킹 확인 등의 버튼을 만들어서 각자 용도에 맞게 작동될 수 있도록 하고싶어. 하나, 로비/게임 내에서 게임종료가 가능한 나가기 버튼을 만들어주고, 게임 내에서는 로비로 나가는 버튼까지 만들어줘. 게임에서 로비로 나갈때 서버 권위적으로 나가기 처리가 필요한경우 필요한 패킷을 추가해도 좋아. 전적 확인의 경우, 게임 탈주, 방터짐 등의 예상외의 상황도 기록이 되었으면 좋겠어."
- **결과를 어떻게 썼나:** 고쳐서
- **내가 고친 부분:**
  1. **프로토콜 및 패킷 확장:** `C2S_RankingReq`(1007), `C2S_LeaveRoomReq`(1008), `C2S_RoomListReq`(1009), `S2C_RankingRes`(2015), `S2C_LeaveRoomRes`(2016), `S2C_PlayerLeftNoti`(2017), `S2C_RoomListRes`(2018) 패킷 정의 및 `GameHistory.Status` 필드를 신설함.
  2. **서버 권위 방 나가기 및 탈주 처리:** `GameRoom.cs`에 `LeaveAsync`를 구현하여 게임 중 퇴장 시 방 내 타 플레이어에게 `S2C_PlayerLeftNoti`를 브로드캐스트하고, 탈주 유저의 상태를 `Surrendered`로 전적 큐에 등록함. 진행 중 플레이어가 1명만 남을 시 남은 플레이어에게 `OpponentLeft`(부전승) 판정을 내려 게임을 즉시 종료하고 방 정리(`RemoveRoom`) 및 참가자 `CurrentRoomId = null` 초기화로 재매칭 불가를 방지함.
  3. **데이터베이스 스키마 및 저장 큐 확장:** `sql/schema.sql`의 `match_records` 테이블에 `match_status` 컬럼을 추가하고, `MySqlManager.cs` 및 `MongoManager.cs`에서 경기 결과 상태(Normal, Surrendered, OpponentLeft, Aborted)를 영구 저장 및 조회할 수 있도록 파이프라인을 확장함. `RedisManager.cs`에 인메모리 폴백 순위표를 지원하여 DB 미연동 환경에서도 랭킹 조회가 안전하게 동작하도록 함.
  4. **클라이언트 로비 & 인게임 UI 심화:** `GameManager.cs`에 2인 매칭, 진행 중인 방 목록 조회 및 난입 팝업, MySQL 연동 누적 전적 테이블 팝업(일시, 상태, 점수, K/D, 먹이), Redis 연동 실시간 Top 10 순위표 팝업을 구현함. 로비 및 인게임 화면에 로비 복귀(기권) 및 게임 종료(`Application.Quit`) 버튼을 배치함.
  5. **단위 테스트 검증:** 신규 프로토콜 직렬화 및 경기 상태 보존 검증 xUnit 테스트를 추가하여 총 13종 테스트 100% 통과 확인.
