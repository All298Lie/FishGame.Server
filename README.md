# FishGame.Server
DYU 게임서버프로그래밍 학기작 서버

# 물고기 게임 - 1조

## 장르 및 인원
- **장르:** 2D 캐주얼 실시간 멀티플레이어 생존/성장
- **인원:** 2~10명 (최소 2인 이상 플레이)

## 게임 규칙
- **제한 시간 및 승리 조건:** 3분 내에 300점을 달성하거나, 제한 시간 종료 시 가장 높은 점수를 유지한 플레이어가 승리
- **포식 (PK) 규칙 (서버 권위 판정):**
  - 점수가 낮은 플레이어의 캐릭터를 내 캐릭터로 30% 이상 겹치게 덮을 경우 해당 플레이어를 처치
  - 처치 시 상대방의 점수를 흡수하고, 사망한 플레이어는 점수가 1점으로 초기화된 후 5초 뒤 랜덤 위치에 리스폰
- **아이템 획득:**
  - 맵에 주기적으로 생성되는 먹이 아이템을 먹으면 점수가 증가하고 캐릭터 크기가 비례하여 커짐

## 조작법
- `W`, `A`, `S`, `D` - 2D 상하좌우 유영/이동

## 팀원 목록
- 윤태희, 임준, 조영래

---

## 🌐 네트워크 프로토콜 구조 (TCP & UDP 분담)

본 프로젝트는 강의 실습 내용을 바탕으로 **TCP(신뢰성 보장)**와 **UDP(초저지연 위치 동기화)**를 명확히 분담합니다.

```
[클라이언트] ──(TCP: 인증 / 매칭 / 방입장 / 인게임 이벤트)──> [TCP 포트 7777]
[클라이언트] ──(UDP: 실시간 MOVE 입력)──────────────────> [UDP 포트 7778]
[클라이언트] <──(UDP: 30fps STATE 위치 브로드캐스트)─────── [서버 틱 루프]
```

### 1. UDP 프로토콜 (실시간 위치 동기화 - 초고속 문자열 구분자 방식)
수업 5주차 실습(`UdpServer.cs`) 표준 규격을 준수하여 별도 직렬화 오버헤드 없이 구분자(`|`, `,`) 기반으로 처리합니다.

* **C2S 이동 입력 (`MOVE`):**
  * **포맷:** `MOVE|플레이어ID|시퀀스(seq)|X|Y`
  * **서버 처리:** 첫 수신 시 UDP EndPoint 자동 등록, `seq <= LastSeq` 패킷 드랍(순서 역전 방지)
* **S2C 전체 위치 브로드캐스트 (`STATE`):**
  * **포맷:** `STATE|ID,닉네임,X,Y,점수|ID,닉네임,X,Y,점수|...`
  * **전송 방식:** 서버 틱 루프에서 30fps(약 33ms) 주기로 `StringBuilder`를 이용해 한 패킷으로 묶어 브로드캐스트 ➔ 클라이언트에서 데드레커닝 및 보간(Interpolation)

---

### 2. TCP 프로토콜 (이벤트 & 라이프사이클 - 길이 머리말 패킷)
4주차 실습 표준 규격(2바이트 패킷 크기 + 2바이트 패킷 ID + 바이트 본문)을 사용하여 유실 없는 통신을 보장합니다.

#### [클라이언트 → 서버 (C2S)]
| 패킷 ID | 패킷 이름 | 데이터 내용 | 기능 설명 |
|:---:|:---|:---|:---|
| 1001 | `C2S_LoginReq` | `string ID, string Password` | 로그인 요청 (MySQL 검증) |
| 1002 | `C2S_RegisterReq` | `string ID, string Password, string Nickname` | 회원가입 요청 (MySQL 저장) |
| 1003 | `C2S_CheckNicknameReq` | `string Nickname` | 닉네임 중복 검사 |
| 1004 | `C2S_MatchMakingReq` | - | 방 매칭 요청 (최소 2인 이상 시 방 시작) |
| 1005 | `C2S_DropInReq` | `string TargetPlayerName` | 특정 유저가 플레이 중인 방에 난입 요청 |
| 1006 | `C2S_TotalHistoryReq` | - | 전적 조회 요청 (MySQL) |

#### [서버 → 클라이언트 (S2C)]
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
| 2009 | `S2C_GetItemNoti` | `int ItemId, int PlayerId, int CurrentScore, float Scale` | 유저의 아이템 습득 및 크기/점수 증가 통지 (서버 권위 판정) |
| 2010 | `S2C_KillPlayerNoti` | `int MurdererId, int DeadPlayerId, int GainedScore` | 30% 겹침 포식 처치 발생 통지 (서버 권위 판정) |
| 2011 | `S2C_RespawnPlayerNoti`| `int PlayerId, float X, float Y` | 사망 플레이어 5초 후 리스폰 통지 |
| 2012 | `S2C_ScoreUpdateNoti` | `int PlayerId, int Score, float Scale` | 점수/크기 변동 통지 (Redis 실시간 랭킹 연동) |
| 2013 | `S2C_GameEndNoti` | `int WinnerId, string WinnerNickname, int FinalScore` | 게임 종료 및 최종 순위 통지 |
| 2014 | `S2C_TotalHistoryRes` | `List<GameHistory> Histories` | 유저의 누적 전적 목록 전달 |

---

## 💾 데이터베이스 및 캐시 연동 (6대 핵심 요소)
1. **MySQL (RDBMS):**
   * 유저 계정 인증(`users` 테이블)
   * 게임 종료 시 유저별 킬, 데스, 최대 점수, 등수 비동기 큐(`match_records`) 저장
2. **Redis (In-Memory):**
   * 인게임 실시간 점수 순위표(Sorted Set, `ZADD`/`ZREVRANGE`)
   * 빠른 유저 온라인 세션 및 랭킹 조회
3. **MongoDB (Document DB):**
   * 매치별 전체 타임라인 이벤트 로그(언제 누가 누구를 포식했는지, 아이템 획득 이벤트 등 BSON 문서 저장)

---

## 🚀 개발 우선순위
1. **1순위 (핵심 루프):**
   * TCP 로그인 및 기본 방 매칭 (2인 접속)
   * 게임 시작 카운트다운 및 타이머 (3분)
   * UDP 캐릭터 이동 좌표 동기화 (MOVE / STATE)
2. **2순위 (서버 권위 인게임 로직):**
   * 서버 틱 루프 기반 아이템 스폰 및 습득 판정
   * 30% 겹침 포식(PK) 판정 및 리스폰
   * 승리 조건(300점 달성 또는 시간 만료) 처리
3. **3순위 (영속성 & 추가 기능):**
   * MySQL 계정/전적 저장
   * Redis 실시간 순위표 연동
   * MongoDB 매치 로그 저장
   * 난입(Drop-in) 처리
