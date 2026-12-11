# FishGame.Client (Unity 프로젝트 가이드)

이 폴더는 **물고기 게임의 Unity 클라이언트**를 위한 작업 디렉터리입니다.

---

## 🛠 유니티 프로젝트 생성 가이드

1. **Unity Hub**를 실행합니다.
2. **[New project]**를 클릭합니다.
   * **템플릿:** 2D (URP 권장 또는 Standard 2D)
   * **프로젝트 이름:** `FishGame.Client` (또는 이 폴더 내에 생성)
   * **위치:** `FishGame.Server` 레포지토리 내의 이 폴더(`FishGame.Client`)를 선택
3. **버전 권장 사항:**
   * Unity 2022.3 LTS 또는 Unity 6
4. **Git 관리 주의사항:**
   * 이미 루트의 `.gitignore`에 `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Build/` 등 불필요한 대용량 파일들이 제외 처리되어 있으므로 안심하고 커밋하실 수 있습니다.
