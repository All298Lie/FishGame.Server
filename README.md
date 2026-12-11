# 🐟 FishGame (물고기 게임) - Dedicated Server & Unity Client

> **동양미래대학교 게임서버프로그래밍 기말 프로젝트 (1조)**  
> **GitHub 저장소:** [https://github.com/All298Lie/FishGame.Server.git](https://github.com/All298Lie/FishGame.Server.git)  
> **팀원:** 윤태희, 임준, 조영래

---

## 🎮 게임 개요 및 규칙

- **장르:** 2D 캐주얼 실시간 멀티플레이어 생존 및 성장 (Server-Authoritative)
- **플레이 인원:** 최소 2인 ~ 최대 10인 실시간 멀티플레이
- **조작법:** `W`, `A`, `S`, `D` (Unity 6 New Input System 기반 360도 유영 및 회전)
- **승리 조건:** 제한 시간 3분(180초) 내 300점을 달성하거나, 종료 시 최고 점수 보유자가 승리
- **서버 권위 포식 (PK) 판정:**
  - 점수가 높은 플레이어가 낮은 플레이어의 면적 대비 30% 이상 겹치도록 덮칠 경우 포식(처치) 발생
  - 포식자는 상대 점수를 전량 흡수하여 거대화되며, 피식자는 점수가 1점으로 리셋된 후 5초 뒤 랜덤 위치에 리스폰
- **먹이 습득 판정:**
  - 맵에 주기적으로 생성되는 먹이와 플레이어 간의 충돌을 서버 틱 루프에서 판정하여 안전하게 점수 및 크기 확장

---

## 🛠 2. 강의 학습 내용 반영 체크리스트 (핵심 6대 요소)

| No. | 강의 주제 | 세부 핵심 기술 | 우리 게임 적용 위치 및 상세 구현 내용 | 반영 여부 |
|:---:|:---|:---|:---|:---:|
| **1** | **TCP 서버** | • 길이 머리말(Length-prefixed) 패킷<br>• `async`/`await` 다중 접속 처리 | • `Protocol/PacketHelper.cs`: 4바이트 길이 + 2바이트 패킷ID + JSON 본문 규격<br>• `Network/TcpServer.cs`, `ClientSession.cs`: 비동기 세션 수발신<br>• 로그인/회원가입, 닉네임 중복검사, 룸 매칭, 난입, 인게임 이벤트, 방 나가기/기권, 전적/랭킹 조회 | **[완료]** |
| **2** | **UDP 통신** | • 위치 동기화<br>• 데드레커닝 및 보간(Interpolation) | • `Network/UdpServer.cs`: 30fps `STATE` 패킷 묶음 브로드캐스트, `seq` 역전 방어<br>• `FishController.cs`: 위치(`Vector2.Lerp`), 회전각(`Mathf.LerpAngle`), 크기 보간 구현 | **[완료]** |
| **3** | **서버 권위 판정** | • 서버 틱 루프 (Tick Loop)<br>• 치팅 방어 (서버 권위 판정)<br>• 클라이언트 예측 (Prediction) | • `Game/GameRoom.cs`: 33ms 독립 틱 루프, 3분 타이머, 5초 리스폰 큐<br>• `Game/PhysicsJudge.cs`: 먹이 충돌 반경 판정, 원 교차 면적 적분 기반 **30% 겹침 포식(PK) 판정**<br>• 클라이언트 로컬 이동 즉각 반영 후 서버 STATE로 오차 보정 | **[완료]** |
| **4** | **MySQL (RDBMS)** | • C# 연동 (`MySqlConnector`)<br>• 트랜잭션<br>• 저장 큐 (비동기 배치 저장) | • `Storage/MySqlManager.cs`: 계정 SHA-256 인증, 경기 전적 트랜잭션 저장<br>• `Storage/SaveQueue.cs`: Channel 기반 비동기 배치 저장 큐로 서버 틱 무지연 보장<br>• `sql/schema.sql`: 유저(`users`), 전적(`match_records` - 탈주/부전승 상태 포함) 영구 보관 | **[완료]** |
| **5** | **Redis (인메모리 DB)** | • Sorted Set (ZSET)<br>• 캐싱 (Cache) | • `Storage/RedisManager.cs`: 실시간 점수 순위표(`ZADD`, `ZREVRANGE`), 세션 및 상위 10인 랭킹 조회<br>• DB 미구동 시 인메모리 딕셔너리로 안전하게 폴백(Graceful Fallback) | **[완료]** |
| **6** | **MongoDB (문서 DB)** | • 판 로그(Match Log)<br>• BSON/JSON 문서 저장 | • `Storage/MongoManager.cs`: 매치별 플레이 타임라인(킬/데스, 아이템 습득, 리스폰, 탈주 이벤트, 최종 결과) BSON 문서 비동기 저장<br>• DB 미구동 시 인메모리 버퍼로 안전하게 폴백 | **[완료]** |

---

## 🌐 네트워크 프로토콜 구조 (TCP & UDP 분담)

```
[클라이언트] ──(TCP: 인증 / 매칭 / 방입장 / 랭킹 / 전적 / 방나가기)──> [TCP 포트 7777]
[클라이언트] ──(UDP: 실시간 MOVE 입력)──────────────────────────────> [UDP 포트 7778]
[클라이언트] <──(UDP: 30fps STATE 위치 브로드캐스트)───────────────── [서버 틱 루프]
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
| 1007 | `C2S_RankingReq` | - | 실시간 순위표 랭킹 요청 (Redis) |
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
| 2007 | `S2C_GameStartNoti` | `long StartUtcTicks, int LimitSeconds` | 카운트다운(3초) 후 인게임 시작 통지 |
| 2008 | `S2C_SetItemNoti` | `int ItemId, float X, float Y, int ScoreValue` | 서버가 맵에 아이템 생성 통지 |
| 2009 | `S2C_GetItemNoti` | `int ItemId, int PlayerId, int CurrentScore, float Scale` | 유저의 아이템 습득 통지 (서버 권위 판정) |
| 2010 | `S2C_KillPlayerNoti` | `int MurdererId, int DeadPlayerId, int GainedScore` | 30% 겹침 포식 처치 발생 통지 (서버 권위 판정) |
| 2011 | `S2C_RespawnPlayerNoti`| `int PlayerId, float X, float Y` | 사망 플레이어 5초 후 리스폰 통지 |
| 2012 | `S2C_ScoreUpdateNoti` | `int PlayerId, int Score, float Scale` | 점수/크기 변동 통지 (Redis 실시간 랭킹 연동) |
| 2013 | `S2C_GameEndNoti` | `int WinnerId, string WinnerNickname, int FinalScore, List<PlayerInfo> FinalRankings` | 게임 종료 및 최종 순위 통지 |
| 2014 | `S2C_TotalHistoryRes` | `List<GameHistory> Histories` | 유저의 누적 전적 목록 전달 (탈주/부전승 상태 포함) |
| 2015 | `S2C_RankingRes` | `List<RankingEntry> Rankings` | Redis 실시간 Top 10 순위표 전달 |
| 2016 | `S2C_LeaveRoomRes` | `bool Success, string Message` | 방 퇴장 결과 응답 |
| 2017 | `S2C_PlayerLeftNoti` | `int PlayerId, string Nickname, string Reason` | 다른 플레이어의 퇴장/탈주 통지 |
| 2018 | `S2C_RoomListRes` | `List<RoomSummary> Rooms` | 진행 중인 방 목록 전달 |

---

## 🚀 교수님 로컬 PC 실행 가이드

> **💡 데이터베이스 없이도 실행 가능:**  
> 본 서버는 Graceful Fallback이 구현되어 있어 MySQL, Redis, MongoDB가 설치되어 있지 않거나 꺼져 있어도 게스트/인메모리 모드로 즉시 2인 멀티플레이 테스트가 가능합니다.

### 1. 데이터베이스 환경 설정 (선택 사항)
1. **MySQL 스키마 생성:**
   ```bash
   mysql -u root -p < sql/schema.sql
   ```
2. **설정 파일 (`dbsettings.json`):**
   `FishGame.Server/dbsettings.sample.json`을 복사하여 동일 경로에 `dbsettings.json`을 생성하고 로컬 비밀번호를 입력합니다. (기본 localhost 바인딩)

### 2. 서버 실행
터미널에서 아래 명령을 실행합니다.
```bash
dotnet run --project FishGame.Server/FishGame.Server.csproj
```
- TCP 포트 `7777` 및 UDP 포트 `7778`에서 수신 대기합니다.

### 3. 클라이언트 실행 및 2인 플레이 테스트
1. Unity 6 에디터에서 `FishGame.Client` 프로젝트를 열고 `SampleScene.unity`를 실행합니다.
2. 상호작용 검증을 위해 클라이언트를 2개 띄웁니다.
   - 클라이언트 1: ID `player1` / PW `123` 입력 후 **[로그인]**
   - 클라이언트 2: ID `player2` / PW `123` 입력 후 **[로그인]**
3. 양쪽 클라이언트에서 **[🎮 2인 매칭 시작]**을 누르면 자동으로 방이 생성되고 3초 카운트다운 후 인게임이 시작됩니다.
4. `W`, `A`, `S`, `D`로 먹이를 먹어 점수를 올리고, 상대 물고기와 30% 이상 겹쳐 포식(PK)을 시도해 보세요.
5. 인게임 중 **[🏠 로비로 나가기 (기권)]**을 누르면 서버 권위 탈주 처리 및 상대방 부전승이 판정되며, 로비에서 **[📊 내 전적]**을 열어 기록된 상태를 확인할 수 있습니다.

### 4. 단위 테스트 실행
```bash
dotnet test FishGame.sln
```
- xUnit 단위 테스트 16종(물리 판정, 스토리지/비동기큐, 네트워크 프로토콜, 파일 로거)이 전체 통과합니다.
