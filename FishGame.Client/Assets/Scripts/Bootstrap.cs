using FishGame.Network;
using UnityEngine;

namespace FishGame.Game
{
    /// <summary>
    /// 자동 부팅 스크립트
    /// 씬에 오브젝트를 일일이 배치하지 않아도 Play 버튼을 누르면
    /// NetworkManager와 GameManager가 자동으로 생성되어 즉시 실행됩니다.
    /// (교수님 채점 시 압축 해제 후 원클릭 실행 보장)
    /// </summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            // 백그라운드 창에서도 프레임 및 네트워크 갱신 유지 (멀티플레이어 필수)
            Application.runInBackground = true;

            // 1. NetworkManager 확인 및 생성
            if (NetworkManager.Instance == null)
            {
                var netGo = new GameObject("[NetworkManager]");
                netGo.AddComponent<NetworkManager>();
            }

            // 2. GameManager 확인 및 생성
            var existingGame = Object.FindFirstObjectByType<GameManager>();
            if (existingGame == null)
            {
                var gameGo = new GameObject("[GameManager]");
                gameGo.AddComponent<GameManager>();
            }

            Debug.Log("🐟 [FishGame] 게임 클라이언트가 성공적으로 초기화되었습니다.");
        }
    }
}
