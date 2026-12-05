using Client.Game.Common;
using Client.Playtest.Boot;
using Client.Playtest.Core;
using UniRx;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Client.Playtest
{
    /// <summary>
    ///     execute-dynamic-code 1回でPlayModeを立ち上げる入口。ゲーム初期化完了でreadyマーカーを書く
    ///     One-shot entry to boot PlayMode from a single execute-dynamic-code call; writes a ready marker on init
    /// </summary>
    public static class PlaytestBoot
    {
        private const string GameInitializerScenePath = "Assets/Scenes/Game/GameInitialaizer.unity";
        // PlayMode 中に起動を頼まれたときの応答。run-scenario.sh 等のシェルがこの文字列で回収の分岐をする
        // Reply when asked to boot during PlayMode; shell drivers such as run-scenario.sh branch on this exact string
        public const string AlreadyPlayingReply = "ERROR: already playing";

        public static string PrepareAndEnterPlayMode(string serverDirectory, bool noSave, bool playStory, string requestId)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return AlreadyPlayingReply;
            if (string.IsNullOrWhiteSpace(requestId)) return "ERROR: boot request ID is required";

            PlaytestBootLifecycle.PrepareLegacyBootSession(serverDirectory, noSave, playStory, requestId);
            EnterPlayMode();
            return PlaytestPaths.SessionDirectory;
        }

        public static string PrepareWorldAndEnterPlayMode(string serverDirectory, string worldDirectory, string mapMode, int seed, bool playStory, string requestId)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return AlreadyPlayingReply;
            if (string.IsNullOrWhiteSpace(requestId)) return "ERROR: boot request ID is required";
            if (string.IsNullOrWhiteSpace(serverDirectory)) return "ERROR: server directory is required";
            if (string.IsNullOrWhiteSpace(worldDirectory)) return "ERROR: world directory is required";
            if (string.IsNullOrWhiteSpace(mapMode)) return "ERROR: map mode is required";

            PlaytestBootLifecycle.PrepareWorldBootSession(serverDirectory, worldDirectory, mapMode, seed, playStory, requestId);
            EnterPlayMode();
            return PlaytestPaths.SessionDirectory;
        }

        // 応答を失ったランナーには、自分が起動したセッションの置き場だけを返す
        // A runner that lost its reply may recover only the directory of the session it started
        public static string RecoverBootSession(string requestId, bool playStory)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode && PlaytestBootLifecycle.MatchesBootRequest(requestId, playStory))
                return PlaytestPaths.SessionDirectory;

            // silent-ok: 一致なしは回収失敗を示す / ランナーが起動失敗を表示する
            return string.Empty;
        }

        private static void EnterPlayMode()
        {
            // ゲーム初期化シーンから再生を開始する
            // Start play mode from the game initializer scene
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(GameInitializerScenePath);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void HookAfterDomainReload()
        {
            // PlayMode突入後のドメインリロードで再実行され、ここで初期化完了イベントを購読する
            // Re-runs after the play-mode domain reload; subscribe to the game-initialized event here
            if (!PlaytestBootLifecycle.RestoreAfterDomainReload(EditorApplication.isPlayingOrWillChangePlaymode)) return;
            // 出展モードの言語ゲートで止まる起動は初期化完了が来ないので、MainGame の読み込みを ready にする
            // A boot held at the exhibition language gate never reports initialization, so MainGame's load counts as ready
            if (PlaytestEventLanguageGateBoot.ApplyIfArmed()) return;
            GameInitializedEvent.OnGameInitialized.First().Subscribe(_ => PlaytestPaths.WriteReadyMarker());
        }
    }
}
