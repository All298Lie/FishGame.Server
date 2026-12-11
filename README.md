# 🐟 FishGame (물고기 게임) - Dedicated Server & Unity Client

> **동양미래대학교 게임서버프로그래밍 기말 프로젝트 (1조)**  
> **GitHub 저장소:** [https://github.com/All298Lie/FishGame.Server.git](https://github.com/All298Lie/FishGame.Server.git)  
> **팀원:** 윤태희, 임준, 조영래  
> **제출 규격:** `FishGame.sln`, `FishGame.Server/`, `FishGame.Client/`, `sql/schema.sql`, `prompts.md`, `README.md`

---

## 🎮 1. 게임 개요 및 규칙

- **장르:** 2D 탑뷰 실시간 멀티플레이어 생존 & 성장 게임 (Server-Authoritative)
- **플레이 인원:** 최소 2인 이상 ~ 최대 10인 실시간 멀티플레이 (빠른 매칭 및 방 목록 난입 지원)
- **조작법:** `W`, `A`, `S`, `D` 키 (360도 부드러운 유영 및 방향 회전)
- **승리 조건:** 제한 시간 3분(180초) 동안 300점을 먼저 달성하거나, 종료 시 최고 점수를 기록한 유저가 승리
- **핵심 인게임 시스템 & 밸런싱:**
  1. **서버 권위 포식 (PK) 판정:**
     - 점수가 높은 플레이어가 낮은 플레이어의 면적 대비 30% 이상 겹치도록 덮칠 경우 서버가 즉시 포식(처치) 판정
     - 포식자는 상대 점수를 전량 흡수하여 거대화되며, 피식자는 점수가 1점으로 리셋되고 5초 후 랜덤 좌표에 리스폰
  2. **먹이 습득 판정:**
     - 맵에 주기적으로 생성되는 먹이와 플레이어 간의 거리를 서버 틱 루프에서 검증하여 안전하게 점수 획득 및 크기 확장
  3. **물고기 크기(Scale) 비례 역체감 속도 & 선회 밸런싱:**
     - 작은 물고기: 민첩한 유영 속도(`5.6f`)로 먹이 수집 및 대형 물고기의 공격을 회피
     - 거대 물고기: 성장에 비례해 점진적으로 감속(최대 300점 시 약 `2.96f`, 약 50% 감속) 및 묵직한 선회율을 적용하여 먹이사슬의 긴장감 유지
  4. **서버 권위 3초 무적 (Invulnerability) 시스템:**
     - 인게임 시작 시, 리스폰 시, 그리고 게임 도중 중간 난입 시 3초간 무적 상태 부여
     - 무적 시간 동안 스프라이트 알파값이 빠르게 점멸(Blinking)하여 시각적으로 무적 상태임을 안내하며, PK 판정에서 완벽히 보호
  5. **기권/탈주 처리 및 재난입 전적 단일화:**
     - 게임 도중 로비로 나가면 탈주자 기권(`Surrendered`), 잔류자 부전승(`OpponentLeft`)으로 판정
     - 동일한 게임방에 다시 난입할 경우 이전의 기권 기록을 자동으로 취소하고 마지막 1개의 정상 전적만 유지

---

## 🛠 2. 강의 학습 내용 반영 체크리스트 (핵심 6대 요소)

| No. | 강의 주제 | 세부 핵심 기술 | 우리 게임 적용 위치 및 상세 구현 내용 | 반영 여부 |
|:---:|:---|:---|:---|:---:|
| **1** | **TCP 서버** | • 길이 머리말(Length-prefixed) 패킷<br>• `async`/`await` 다중 접속 처리 | • `Protocol/PacketHelper.cs`: 4바이트 길이 헤더 + 2바이트 패킷 ID + JSON 바디 규격 구현<br>• `Network/TcpServer.cs`, `ClientSession.cs`: 비동기 세션 송수신 및 다중 클라이언트 관리<br>• 로그인/회원가입, 닉네임 중복검사, 룸 매칭, 난입, 인게임 이벤트, 방 나가기/기권, 전적/랭킹 동기화 | **[완료]** |
| **2** | **UDP 통신** | • 위치 동기화<br>• 데드레커닝 및 보간(Interpolation) | • `Network/UdpServer.cs`: 30fps 서버 브로드캐스트(`STATE`), 시퀀스 번호(`seq`) 기반 역전 패킷 필터링<br>• `FishController.cs`: 위치(`Vector2.Lerp`), 회전각(`Mathf.LerpAngle`), 크기 보간을 통해 끊김 없는 부드러운 움직임 구현 | **[완료]** |
| **3** | **서버 권위 판정** | • 서버 틱 루프 (Tick Loop)<br>• 치팅 방어 (서버 권위 판정)<br>• 클라이언트 예측 (Prediction) | • `Game/GameRoom.cs`: 33ms(30fps) 독립 틱 루프, 180초 타이머, 5초 리스폰 큐 관리<br>• `Game/PhysicsJudge.cs`: 먹이 충돌 반경 검증, 원 교차 면적 적분 기반 **30% 겹침 포식(PK) 판정**<br>• **3초 무적 판정:** 리스폰 및 난입 시 PK 무적 부여<br>• **이동 밸런싱:** 크기 비례 서버 이동 속도 및 경계 좌표(Border) 클램핑 | **[완료]** |
| **4** | **MySQL (RDBMS)** | • C# 연동 (`MySqlConnector`)<br>• 트랜잭션<br>• 저장 큐 (비동기 배치 저장) | • `Storage/MySqlManager.cs`: 유저 계정 SHA-256 인증, 경기 전적 트랜잭션(`MySqlTransaction`) 저장<br>• `Storage/SaveQueue.cs`: System.Threading.Channels 기반 비동기 백그라운드 워커 큐로 서버 틱 무지연 보장<br>• `sql/schema.sql`: `fishgame_db` 스키마, `users`, `match_records` 영구 보관 | **[완료]** |
| **5** | **Redis (인메모리 DB)** | • Sorted Set (ZSET)<br>• 캐싱 (Cache) | • `Storage/RedisManager.cs`: 방별 전용 키(`room:{roomId}:scores`)를 활용한 실시간 순위표 연동(`ZADD`, `ZREVRANGE`)<br>• 틱 루프에서 1초마다 실시간 1~5위 순위를 브로드캐스트하여 인게임 우측 상단 리더보드 HUD 갱신<br>• DB 미구동 시 인메모리 딕셔너리로 안전하게 폴백(Graceful Fallback) | **[완료]** |
| **6** | **MongoDB (문서 DB)** | • 판 로그(Match Log)<br>• BSON/JSON 문서 저장 | • `Storage/MongoManager.cs`: 매치별 플레이 타임라인(처치/사망, 먹이 습득, 리스폰, 탈주 이벤트, 최종 전적) BSON 문서 비동기 저장<br>• DB 미구동 시 인메모리 버퍼로 안전하게 폴백(Graceful Fallback) | **[완료]** |

---

## 🌐 3. 네트워크 프로토콜 구조 (TCP & UDP 분담)

```
[클라이언트] ──(TCP: 인증 / 매칭 / 방입장 / 실시간순위 / 전적 / 방나가기)──> [TCP 포트 7777]
[클라이언트] ──(UDP: 실시간 MOVE 입력)───────────────────────────────────> [UDP 포트 7778]
[클라이언트] <──(UDP: 30fps STATE 위치 브로드캐스트)──────────────────────── [서버 틱 루프]
```

### [클라이언트 → 서버 (C2S)]
| 패킷 ID | 패킷 이름 | 데이터 내용 | 기능 설명 |
|:---:|:---|:---|:---|
| 1001 | `C2S_LoginReq` | `string Id, string Password` | 로그인 요청 (MySQL 검증) |
| 1002 | `C2S_RegisterReq` | `string Id, string Password, string Nickname` | 회원가입 요청 (MySQL 저장) |
| 1003 | `C2S_CheckNicknameReq` | `string Nickname` | 닉네임 중복 검사 |
| 1004 | `C2S_MatchMakingReq` | - | 방 매칭 요청 (최소 2인 이상 시 방 시작) |
| 1005 | `C2S_DropInReq` | `string TargetPlayerName` | 특정 유저 닉네임으로 직접 난입 요청 |
| 1006 | `C2S_TotalHistoryReq` | - | 누적 전적 조회 요청 (MySQL) |
| 1008 | `C2S_LeaveRoomReq` | - | 로비로 나가기 / 기권 요청 |
| 1009 | `C2S_RoomListReq` | - | 진행 중인 방 목록 조회 요청 |

### [서버 → 클라이언트 (S2C)]
| 패킷 ID | 패킷 이름 | 데이터 내용 | 기능 설명 |
|:---:|:---|:---|:---|
| 2001 | `S2C_LoginRes` | `bool Success, int PlayerId, string Nickname, string Message` | 로그인 결과 응답 |
| 2002 | `S2C_RegisterRes` | `bool Success, string Message` | 회원가입 결과 응답 |
| 2003 | `S2C_CheckNicknameRes`| `bool Available, string Message` | 닉네임 사용 가능 여부 |
| 2004 | `S2C_MatchMakingRes` | `bool Success, int RoomId, string Message` | 매칭 대기 상태 응답 |
| 2005 | `S2C_MatchNoti` | `int RoomId, List<PlayerInfo> Players` | 매칭 완료 및 방 참가자 목록 통지 |
| 2006 | `S2C_DropInRes` | `bool Success, string Message` | 난입 가능 여부 응답 |
| 2007 | `S2C_GameStartNoti` | `long StartUtcTicks, int LimitSeconds` | 3초 카운트다운 완료 후 인게임 동시 시작 통지 (전원 3초 무적 부여) |
| 2008 | `S2C_SetItemNoti` | `int ItemId, float X, float Y, int ScoreValue` | 서버가 맵에 아이템 생성 통지 |
| 2009 | `S2C_GetItemNoti` | `int ItemId, int PlayerId, int CurrentScore, float Scale` | 유저의 아이템 습득 통지 (서버 권위 판정) |
| 2010 | `S2C_KillPlayerNoti` | `int MurdererId, int DeadPlayerId, int GainedScore` | 30% 겹침 포식 처치 발생 통지 (서버 권위 판정) |
| 2011 | `S2C_RespawnPlayerNoti`| `int PlayerId, float X, float Y` | 사망 플레이어 5초 후 리스폰 통지 (3초 무적 부여) |
| 2012 | `S2C_ScoreUpdateNoti` | `int PlayerId, int Score, float Scale` | 점수/크기 변동 통지 |
| 2013 | `S2C_GameEndNoti` | `int WinnerId, string WinnerNickname, int FinalScore, List<PlayerInfo> FinalRankings` | 게임 종료 및 최종 순위 통지 |
| 2014 | `S2C_TotalHistoryRes` | `List<GameHistory> Histories` | 유저의 누적 전적 목록 전달 (기권/부전승 상태 포함) |
| 2015 | `S2C_RankingRes` | `List<RankingEntry> Rankings` | Redis 기반 인게임 실시간 순위표(1위~5위) 동기화 (1초 주기) |
| 2016 | `S2C_LeaveRoomRes` | `bool Success, string Message` | 방 퇴장 결과 응답 |
| 2017 | `S2C_PlayerLeftNoti` | `int PlayerId, string Nickname, string Reason` | 다른 플레이어의 퇴장/탈주 통지 |
| 2018 | `S2C_RoomListRes` | `List<RoomSummary> Rooms` | 진행 중인 방 목록 전달 |

---

## 🗄 4. 데이터베이스 및 스토리지 설계 (MySQL, Redis, MongoDB)

> **💡 데이터베이스 없이도 실행 가능 (Graceful Fallback):**  
> 본 프로젝트는 DB 연결 실패 시 자동으로 인메모리 게스트 모드로 폴백하도록 설계되어 있습니다. MySQL, Redis, MongoDB가 실행 중이지 않아도 서버 및 2인 멀티플레이 테스트가 정상 구동됩니다.

### (1) 스토리지 역할 분담 및 아키텍처 개요
본 프로젝트는 데이터의 수명 주기와 접근 패턴에 맞춰 **MySQL(RDBMS)**, **Redis(인메모리 캐시)**, **MongoDB(문서 DB)**를 유기적으로 연동하고, 게임 틱 루프의 무지연(Zero-Latency)을 보장하기 위해 **`SaveQueue` 비동기 배치 파이프라인**을 적용했습니다.

```
                      [GameRoom 30fps 틱 루프]
                                 │
                   (게임 종료 / 0.1ms 미만 Enqueue)
                                 ▼
                     [SaveQueue (Channel 기반)]
                                 │
                 ┌───────────────┼───────────────┐
                 ▼               ▼               ▼
          [MySQL RDBMS]     [Redis Cache]  [MongoDB Document]
          • 계정 인증/가입    • 실시간 순위표   • 매치 플레이 타임라인
          • 영구 누적 전적    • ZSET (1초 갱신) • BSON 시계열 이벤트 로그
          • 원자적 트랜잭션   • 방 종료 시 정리 • 치팅/리플레이 검증용
```

---

### (2) MySQL 설계 (RDBMS — 계정 및 영구 전적 관리)
* **데이터베이스명:** `fishgame_db` (`utf8mb4_unicode_ci`)
* **역할:** 유저 계정 인증, 회원가입 중복 방어, 게임 최종 전적 및 누적 통계 영구 보관
* **스키마 구조 (`sql/schema.sql`):**
  1. **`users` 테이블:**
     - `id` (INT, PK, Auto Increment): 계정 고유 식별자
     - `username` (VARCHAR(50), UNIQUE): 로그인 아이디
     - `password_hash` (VARCHAR(255)): SHA-256 단방향 암호화 해시
     - `nickname` (VARCHAR(50)): 게임 내 표시 닉네임
     - `total_games`, `total_wins`, `total_kills`, `total_deaths`, `highest_score`: 누적 플레이 통계
     - 인덱스: `idx_username`, `idx_nickname` (초고속 로그인 및 닉네임 중복 검사)
  2. **`match_records` 테이블:**
     - `id` (BIGINT, PK, Auto Increment): 전적 레코드 ID
     - `match_id` (VARCHAR(64)): 매치 고유 식별자 (GUID)
     - `user_id` (INT, FK -> `users.id` ON DELETE CASCADE): 유저 외래키
     - `kills`, `deaths`, `items_eaten`, `final_score`, `max_score`, `rank_in_room`: 해당 경기 성적
     - `match_status` (VARCHAR(20)): 경기 종료 상태 (`Normal`, `Surrendered`, `OpponentLeft`, `Aborted`)
     - `played_at` (DATETIME): 경기 일시
     - 인덱스: `idx_match_id`, `idx_user_id` (유저별 최근 전적 조회 최적화)
* **원자적 트랜잭션 (`MySqlTransaction`):**
  - 경기 종료 시 `match_records` 삽입과 `users` 테이블의 누적 통계(`total_games + 1`, `highest_score = GREATEST(...)`) 갱신을 단일 트랜잭션(`BeginTransactionAsync`)으로 묶어 원자성(Atomicity)과 데이터 무결성을 보장합니다.

---

### (3) Redis 설계 (In-Memory — 초저지연 실시간 순위표)
* **역할:** 초당 수십 회 발생하는 인게임 점수 변동을 $O(\log N)$ 시간 복잡도로 처리하여 인게임 리더보드 HUD를 1초 주기로 실시간 동기화
* **자료구조:** **Sorted Set (ZSET)**
* **키 및 명령어 설계:**
  - **키 규격:** `room:{roomId}:scores` (게임방 단위 격리 키)
  - **Member:** 플레이어 `nickname` / **Score:** 현재 인게임 점수
  - **`ZADD`:** 30fps 서버 틱 루프에서 1초마다 플레이어들의 실시간 점수 갱신
  - **`ZREVRANGE room:{roomId}:scores 0 4 WITHSCORES`:** 1위~5위 상위 랭커 목록을 1초 주기로 추출하여 `S2C_RankingRes` 패킷으로 브로드캐스트 (클라이언트 우측 상단 실시간 리더보드 HUD 갱신)
  - **`DEL`:** 게임방 종료 시 해당 룸 전용 키를 즉시 삭제하여 메모리 누수 방지
* **Graceful Fallback:**
  - Redis 미구동 시 `ConcurrentDictionary<int, ConcurrentDictionary<string, int>>` 기반 룸별 인메모리 순위표로 자동 폴백하여 서버 중단 없이 안전 구동됩니다.

---

### (4) MongoDB 설계 (Document NoSQL — 판 로그 & 시계열 이벤트)
* **데이터베이스 / 컬렉션:** `fishgame_db` / `match_logs`
* **역할:** 관계형 DB에 정규화하기 어려운 **'한 판 동안 발생한 모든 인게임 이벤트 타임라인'**을 BSON 문서 1개로 저장 (사후 치팅 분석, 리플레이 검증용)
* **BSON 문서 구조 (`MongoMatchDocument`):**
  ```json
  {
    "_id": ObjectId("..."),
    "match_id": "8f3b1a2c4e5d6f...",
    "room_id": 1,
    "started_at": ISODate("2026-12-11T12:00:00Z"),
    "ended_at": ISODate("2026-12-11T12:03:00Z"),
    "duration_seconds": 180.0,
    "players": [
      {
        "user_id": 1,
        "nickname": "Player1",
        "final_score": 150,
        "max_score": 150,
        "kills": 3,
        "deaths": 1,
        "items_eaten": 24,
        "rank": 1,
        "is_winner": true,
        "status": "Normal"
      }
    ],
    "events": [
      { "t": 2.5, "type": "pickup", "actor": "Player1", "score_val": 1, "curr_score": 1 },
      { "t": 15.2, "type": "kill", "actor": "Player1", "target": "Player2", "score_val": 10, "curr_score": 25 },
      { "t": 20.2, "type": "respawn", "actor": "Player2" },
      { "t": 85.0, "type": "surrender", "actor": "Player3" }
    ]
  }
  ```
* **인덱스 설계:**
  - `idx_match_id` (`match_id`: 1, Unique: true): 매치 고유 식별자 중복 방지
  - `idx_player_ended` (`players.nickname`: 1, `ended_at`: -1): 특정 유저의 최근 플레이 로그 검색용 복합 인덱스

---

### (5) 비동기 배치 저장 큐 (`SaveQueue`)
* **기술 스택:** .NET `System.Threading.Channels` (Unbounded Channel)
* **도입 배경:** 게임 종료 시 MySQL 트랜잭션, Redis ZADD, MongoDB 저장을 틱 루프에서 동기 실행하면 디스크/네트워크 I/O 지연으로 인해 다른 플레이어들의 틱이 멈추는 병목 현상이 발생합니다.
* **작동 원리:**
  - `GameRoom.EndGameAsync()` 호출 시 `SaveQueue.Enqueue()`를 통해 **0.1ms 미만(논블로킹)**으로 큐에 적재 후 즉시 틱 루프 복귀
  - 백그라운드 단일 워커(`RunAsync`)가 큐를 소비하며 MySQL -> Redis -> MongoDB 순서로 분산 저장
  - 저장 실패 시 2초 대기 후 최대 3회 재시도(Retry) 로직 내장

---

### (6) 데이터베이스 접속 주소 및 환경 설정
* **MySQL:** `localhost:3306` (기본 DB명: `fishgame_db`)
* **Redis:** `127.0.0.1:6379`
* **MongoDB:** `127.0.0.1:27017`

### (7) MySQL 데이터베이스 초기화 순서
1. **데이터베이스 이름:** `fishgame_db`
2. **테이블/스키마 SQL 파일 위치:** `sql/schema.sql`
3. **초기화 명령어 (터미널 또는 MySQL Workbench):**
   ```bash
   mysql -u root -p < sql/schema.sql
   ```
   * 실행 시 `fishgame_db` 데이터베이스와 `users`, `match_records` 테이블이 자동 생성됩니다.

### (8) 서버 DB 설정 파일 (`dbsettings.json`) 설정
1. `FishGame.Server/dbsettings.sample.json`을 복사하여 동일 폴더에 `dbsettings.json`을 생성합니다.
2. 로컬 MySQL 계정 및 비밀번호를 입력합니다:
   ```json
   {
     "ConnectionString": "Server=127.0.0.1;Port=3306;Database=fishgame_db;User ID=root;Password=본인비밀번호;Connection Timeout=3;",
     "Redis": "127.0.0.1:6379",
     "Mongo": "mongodb://127.0.0.1:27017/?serverSelectionTimeoutMS=3000"
   }
   ```
   *(설정 파일이 없거나 DB 접속에 실패해도 기본 localhost 및 인메모리 폴백으로 안전하게 동작합니다)*

---

## 🚀 5. 교수님 로컬 PC 실행 및 채점 가이드

### 1단계: 서버 실행
터미널에서 아래 명령어를 실행하여 서버를 가동합니다.
```bash
dotnet run --project FishGame.Server/FishGame.Server.csproj
```
- TCP 서버: `0.0.0.0:7777`
- UDP 서버: `0.0.0.0:7778`
- 콘솔에 DB 헬스체크 및 서비스 시작 로그가 출력됩니다.

### 2단계: 클라이언트 실행 (2인 플레이 인터랙션 검증)
1. Unity 6 에디터에서 `FishGame.Client` 프로젝트를 열고 `Assets/Scenes/SampleScene.unity`를 엽니다.
2. **2인 동시 접속 검증 방법 (택 1):**
   - **방법 A (에디터 + 빌드):** Unity 메뉴 `File` → `Build and Run`으로 Standalone 실행 파일을 하나 생성한 뒤, 에디터 플레이 모드와 빌드 실행 파일을 동시에 실행합니다.
   - **방법 B (Unity 멀티플레이어 테스트 패키지 또는 빌드 2개):** 빌드된 `.exe`를 2개 실행합니다.
3. **로그인 및 방 매칭:**
   - **클라이언트 1:** 아이디 `player1` / 비밀번호 `123` 입력 후 **[로그인]**
   - **클라이언트 2:** 아이디 `player2` / 비밀번호 `123` 입력 후 **[로그인]**
   *(MySQL 미구동 시에도 인메모리 임시 계정으로 즉시 로그인됩니다)*
4. 양쪽 클라이언트에서 **[🎮 빠른 시작 (2인 이상 자동 매칭)]**을 클릭하면, 2인이 모이는 즉시 방이 생성되고 3초 카운트다운 후 인게임으로 동시 진입합니다.

### 3단계: 인게임 플레이 및 판정 검증 시나리오
- **이동 및 보간:** `W`, `A`, `S`, `D`로 유영 시 30fps UDP 동기화와 데드레커닝 보간으로 부드럽게 움직이는지 확인합니다.
- **먹이 습득 & 성장:** 필드에 생성되는 녹색 먹이에 닿으면 서버 권위 판정을 통해 점수와 몸집이 커지는 것을 확인합니다.
- **크기 비례 속도:** 점수가 올라 몸집이 커질수록 유영 속도와 선회력이 점진적으로 둔화되는 밸런스를 확인합니다.
- **포식 (PK) 판정:** 몸집이 더 큰 플레이어가 작은 플레이어의 30% 면적을 덮치면 처치 판정이 발생하며 점수를 흡수합니다.
- **3초 무적 깜빡임:** 사망 후 5초 뒤 부활하거나 게임 시작 시, 3초 동안 스프라이트가 깜빡이며 무적 상태가 됨을 확인합니다.
- **실시간 순위표:** 인게임 우측 상단 리더보드 HUD에 1위~5위 플레이어 닉네임과 점수가 1초 주기로 실시간 동기화되는지 확인합니다 (내 닉네임 하늘색 강조).
- **방 나가기 / 기권:** 인게임 중 **[🏠 로비로 나가기 (기권)]**를 누르면 탈주자는 기권, 상대방은 부전승 처리되며, 로비의 **[📊 내 전적]** 팝업에서 승/패 및 상태가 기록되었음을 확인합니다.

### 4단계: 단위 테스트 검증
솔루션 루트 경로에서 아래 명령어를 실행합니다.
```bash
dotnet test FishGame.sln
```
- xUnit 단위 테스트 16종(원 교차 적분 물리 판정, 채널 기반 비동기 세이브 큐, TCP/UDP 패킷 직렬화 및 헬퍼, 멀티스레드 파일 로거)이 모두 성공하는 것을 확인합니다.
