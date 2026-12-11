# 📐 FishGame Project Architecture & Navigation Map

> **문서 목적:** 프로젝트의 아키텍처, 네트워크 파이프라인, 파일별 책임(Navigation Map)을 단일 문서로 정의하여, 향후 AI 작업 시 불필요한 파일 탐색 및 토큰 낭비를 방지하고 일관된 컨텍스트를 유지합니다.

---

## 🏛 1. 시스템 아키텍처 개요

FishGame은 **서버 권위(Server-Authoritative) 2D 멀티플레이어 생존/성장 게임**입니다.

```
                           [Unity Client]
                             │        │
             TCP (Port 7777) │        │ UDP (Port 7778)
     (인증, 방입장, 판정이벤트)│        │ (MOVE / STATE 실시간 동기화)
                             ▼        ▼
┌─────────────────────────────────────────────────────────────────┐
│                    FishGame Dedicated Server                    │
│                                                                 │
│  [Network Layer]                                                │
│   ├── TcpServer (길이 머리말 2바이트 기반 세션/패킷 수신 루프)       │
│   └── UdpServer (초당 30fps STATE 브로드캐스트 & MOVE 패킷 처리)     │
│                                                                 │
│  [Game Core]                                                    │
│   ├── SessionManager (접속 세션 관리 & TCP/UDP 엔드포인트 매핑)     │
│   ├── RoomManager (매칭 큐, 룸 생성 및 라이프사이클 관리)            │
│   └── GameRoom (룸별 독립 30fps 틱 루프, 충돌/포식/아이템 서버 판정)│
│                                                                 │
│  [Data Persistence]                                             │
│   ├── MySqlManager (유저 계정 인증, 경기 전적 비동기 큐 배치 저장)   │
│   ├── RedisManager (실시간 인게임 순위표 ZSET, 세션 캐싱)           │
│   └── MongoManager (매치별 상세 이벤트 타임라인 로그 문서 저장)     │
└─────────────────────────────────────────────────────────────────┘
```

---

## 🗺 2. 디렉터리 및 파일 네비게이션 맵 (Navigation Map)

개발 시 필요한 작업 영역을 빠르게 찾을 수 있도록 파일과 역할을 정의합니다.

```text
FishGame.Server/
│
├── FishGame.sln                  # [솔루션] 전체 C# 솔루션 파일
├── README.md                     # [공식 문서] 기말 제출용 프로젝트 소개 & 패킷 명세
├── rules.md                      # [과제 가이드] 교수님 평가 기준 및 제출 체크리스트
├── prompts.md                    # [AI 기록] 프롬프트 자동 기록 의무 문서
├── GEMINI.md                     # [AI 지침] 프로젝트 작업 원칙 & prompts.md 자동화 지침
├── Project_Architecture.md       # [본 문서] 아키텍처 및 네비게이션 맵 (AI 컨텍스트 최적화)
│
├── sql/
│   └── schema.sql                # [DB] MySQL DB(fishgame_db) 및 테이블 DDL 스크립트
│
├── FishGame.Server/              # [서버 메인 프로젝트] (C# .NET 8)
│   ├── FishGame.Server.csproj    # 서버 프로젝트 설정 (MySql, Redis, Mongo, Json 패키지 참조)
│   ├── Program.cs                # [엔트리포인트] 서버 시작점 및 서비스 초기화
│   ├── dbsettings.sample.json    # [설정 샘플] localhost DB 설정 템플릿
│   ├── dbsettings.json           # [로컬 설정] 실제 실행용 DB 접속 정보 (Git Ignore 대상)
│   │
│   ├── Protocol/                 # [구현 완료] 패킷 및 네트워크 데이터 구조
│   │   ├── Packets.cs            # C2S, S2C TCP 직렬화 데이터 모델
│   │   └── PacketHelper.cs       # 2바이트 길이 머리말 인코딩/디코딩 헬퍼
│   │
│   ├── Network/                  # [구현 완료] 네트워크 전송 계층
│   │   ├── TcpServer.cs          # TCP 소켓 Listen & Accept 루프
│   │   ├── ClientSession.cs      # 클라이언트별 비동기 TCP 수발신 버퍼 처리
│   │   └── UdpServer.cs          # UDP 소켓 수신 및 30fps 브로드캐스트 루프
│   │
│   ├── Game/                     # [구현 완료] 게임 도메인 및 틱 루프 로직
│   │   ├── SessionManager.cs     # 접속자 목록 및 세션 매핑
│   │   ├── RoomManager.cs        # 방 생성, 매칭 큐, 난입 관리
│   │   ├── GameRoom.cs           # 틱 루프(33ms), 상태 관리, 게임 타이머(3분)
│   │   ├── Item.cs               # 먹이 아이템 좌표, 점수 가치, 스폰/소멸 상태
│   │   └── PhysicsJudge.cs       # [서버 권위] 아이템 반경 체크, 30% 겹침 포식 판정
│   │
│   ├── Storage/                  # [구현 완료] DB 3대장 연동 및 비동기 저장 큐
│   │   ├── DbConfig.cs           # dbsettings.json / 샘플 로더 및 연결문자열 관리
│   │   ├── MySqlManager.cs       # 회원가입, SHA256 로그인 검증, 트랜잭션 전적 저장
│   │   ├── RedisManager.cs       # 실시간 랭킹 순위표 (Sorted Set: ZADD, ZREVRANGE)
│   │   ├── MongoManager.cs       # 경기별 전체 플레이 이벤트 BSON 로그 저장 (match_logs)
│   │   └── SaveQueue.cs          # Channel 기반 비동기 배치 전적 저장 큐
│   │
│   └── Logging/                  # [구현 완료] 고성능 논블로킹 파일 및 콘솔 로거
│       └── Logger.cs             # Channel 기반 비동기 큐, 일별 파일 자동 롤링, 밀리초 타임스탬프
│
├── FishGame.Tests/               # [테스트 프로젝트] 서버 권위 판정, 스토리지, 로거 및 클라 프로토콜 단위 테스트 (xUnit 16종)
│   ├── PhysicsJudgeTests.cs      # 스케일 계산, 아이템 충돌, 30% 겹침 포식 단위 검증
│   ├── StorageTests.cs           # SHA256 해시 일관성, BSON 문서 변환, SaveQueue 검증
│   ├── LoggerTests.cs            # 로거 타임스탬프 포맷, 파일 저장/예외 기록 및 멀티스레드 안전성 검증
│   └── ClientProtocolTests.cs    # UDP MOVE/STATE 대칭성, JSON 헤더 타입 추출 검증
│
└── FishGame.Client/              # [클라이언트] Unity 6 (6000.3.11f1) 프로젝트
    ├── Assets/
    │   └── Scripts/
    │       ├── Bootstrap.cs      # [구현 완료] 씬 로드 시 Network/GameManager 자동 부팅
    │       ├── Config/           # [구현 완료] GameConfig.cs (서버 IP, 포트, 맵 경계)
    │       ├── Protocol/         # [구현 완료] Packets.cs, PacketHelper.cs (서버와 100% 동일 규격)
    │       ├── Network/          # [구현 완료] NetworkManager.cs, TcpNetworkClient.cs, UdpNetworkClient.cs
    │       └── Game/             # [구현 완료] GameManager, FishController, ItemView, SpriteFactory
    └── README.md                 # 유니티 프로젝트 설정 안내
```

---

## ⚡ 3. 데이터 파이프라인 & 라이프사이클

```
1. [접속/인증]
   클라 -> TCP -> Server.TcpServer -> ClientSession -> MySqlManager 로그인 검증
   성공 시 S2C_LoginRes 전송 (PlayerId 할당)

2. [매칭/방 생성]
   클라 -> TCP C2S_MatchMakingReq -> RoomManager
   최소 2인 도달 시 GameRoom 생성 -> S2C_MatchNoti 통지

3. [인게임 시작]
   GameRoom 3초 카운트다운 -> S2C_GameStartNoti 통지 -> 30fps 틱 루프 및 3분 타이머 시작

4. [실시간 유영 (UDP)]
   클라 -> UDP MOVE|ID|seq|X|Y -> Server.UdpServer
   Server.GameRoom 33ms 주기 -> STATE|... 문자열 조립 -> 클라 전체 브로드캐스트

5. [서버 권위 인게임 판정 (GameRoom 틱 루프)]
   - 아이템 획득 판정: 플레이어 반경 ∩ 아이템 좌표 -> S2C_GetItemNoti 브로드캐스트 + 크기/점수 증가
   - 30% 겹침 포식 판정: 점수 높은 물고기가 30% 이상 덮침 -> S2C_KillPlayerNoti + 점수 흡수
   - 실시간 순위표 갱신: Redis ZADD 갱신 -> S2C_ScoreUpdateNoti

6. [게임 종료 및 결과 저장]
   300점 도달 or 3분 만료 -> S2C_GameEndNoti 브로드캐스트
   - MySQL: match_records 테이블에 킬/데스/점수 비동기 배치 저장
   - MongoDB: game_logs 컬렉션에 매치 전체 이벤트 BSON 문서 저장
```

---

## 🎯 4. AI 작업 시 토큰 절약 가이드 (Quick Index)

AI 에이전트와 협업할 때는 전체 프로젝트를 탐색할 필요 없이 아래 표를 참고하여 **해당 기능에 필요한 파일만 핀포인트로 읽고 수정**합니다.

| 작업 목표 | 참조할 실습 주차 | 생성/수정할 핵심 파일 |
|:---|:---:|:---|
| **프로토콜/패킷 추가** | 4주차 | `Protocol/Packets.cs`, `Protocol/PacketId.cs`, `Protocol/UdpProtocol.cs` |
| **패킷 직렬화/역직렬화** | 4주차 | `Protocol/PacketHelper.cs` |
| **TCP 접속/수발신** | 4주차 | `Network/TcpServer.cs`, `Network/ClientSession.cs` |
| **UDP 위치 동기화** | 5주차 | `Network/UdpServer.cs`, `Game/GameRoom.cs` |
| **서버 권위 판정 (충돌/포식)**| 6주차 | `Game/PhysicsJudge.cs`, `Game/GameRoom.cs` |
| **방 매칭 & 룸 관리** | 6주차 | `Game/RoomManager.cs`, `Game/GameRoom.cs` |
| **MySQL 계정 & 전적 큐** | 8주차 | `Storage/MySqlManager.cs`, `sql/schema.sql` |
| **Redis 실시간 순위표** | 9주차 | `Storage/RedisManager.cs` |
| **MongoDB 판 로그** | 10주차 | `Storage/MongoManager.cs` |
| **유니티 네트워크 연동** | 5, 6주차 | `FishGame.Client/Assets/Scripts/Network/` |
