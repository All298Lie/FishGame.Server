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
