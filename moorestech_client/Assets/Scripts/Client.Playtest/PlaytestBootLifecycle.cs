using System.IO;
using Client.Game;
using Client.Game.InGame.BugReport.Playtest;
using Client.DebugSystem.Environment;
using Client.Playtest.Core;
using Client.Starter;
using Client.Starter.Editor;
using Common.Debug;
using Game.MapGeneration.Transfer;
using Server.Boot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Client.Playtest
{
    internal static class PlaytestBootLifecycle
    {
        private const string BootRequestIdKey = "Playtest_BootRequestId";
        private const string BootedWithoutStoryKey = "Playtest_BootedWithoutStory";
        private const string DebugEnvironmentTypeKey = "DebugEnvironmentTypeKey";
        private static bool _worldBootSceneHookRegistered;
        private static bool _environmentSceneHookRegistered;

        internal static void PrepareLegacyBootSession(string serverDirectory, bool noSave, bool playStory, string requestId)
        {
            PrepareCommonBootSession(serverDirectory, playStory, null);
            PlaytestWorldBootSession.Clear();
            CommitBootSession(noSave, playStory, requestId, false);
        }

        internal static void PrepareWorldBootSession(string serverDirectory, string worldDirectory, string mapMode, int seed, bool playStory, string requestId)
        {
            ValidateMapMode(mapMode);
            PrepareCommonBootSession(serverDirectory, playStory, mapMode);
            PlaytestWorldBootSession.Save(serverDirectory, worldDirectory, mapMode, seed);
            CommitBootSession(false, playStory, requestId, true);
        }

        private static void CommitBootSession(bool noSave, bool playStory, string requestId, bool fixedWorld)
        {
            // ディスク準備の成功後にだけ、ドメインリロードを跨ぐ起動情報を公開する
            // Publish boot state that survives domain reload only after disk preparation succeeds
            SessionState.SetBool(SkipSaveLoadPlayModeSettings.SessionStateKey, noSave);
            SessionState.SetBool(GeneratedWorldPlayModeSettings.SessionStateKey, false);
            SessionState.SetString(BootRequestIdKey, requestId);
            SessionState.SetBool(BootedWithoutStoryKey, !playStory);

            // 固定 QA はデバッグ環境を使い、通常の自動起動はデバッグオブジェクトを止める
            // Fixed-world QA needs its debug environment, while ordinary automated boots disable debug objects
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", !fixedWorld);
            PlaytestStartGateBypass.Apply();
        }

        internal static void ConfigureFixedWorldDebugSettings(string mapMode)
        {
            // generatedはオーサリング済み地形を全て除外し、templateは外周mapobjectを含む既存地形を維持する
            // Generated excludes every authored terrain, while template preserves existing terrain with outer map objects
            var environmentType = mapMode switch
            {
                WorldMapMode.Generated => DebugEnvironmentType.Runtime,
                WorldMapMode.Template => DebugEnvironmentType.Other,
                _ => throw new System.ArgumentException($"Unknown map mode: '{mapMode}'", nameof(mapMode)),
            };

            DebugParameters.SaveInt(DebugEnvironmentTypeKey, (int)environmentType);
        }

        internal static bool RestoreAfterDomainReload(bool isPlayingOrWillChangePlaymode)
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            UnsubscribeWorldBootScene();
            UnsubscribeEnvironmentScene();

            // pending中のPlayModeだけを復元し、固定worldの場合に限ってsceneLoadedを購読する
            // Restore only a pending PlayMode boot and subscribe to sceneLoaded solely for fixed worlds
            if (string.IsNullOrEmpty(SessionState.GetString(BootRequestIdKey, string.Empty))) return false;
            if (!isPlayingOrWillChangePlaymode) return false;
            if (!PlaytestWorldBootSession.IsPending()) return true;

            SceneManager.sceneLoaded += HandleWorldBootSceneLoaded;
            _worldBootSceneHookRegistered = true;
            SceneManager.sceneLoaded += HandleEnvironmentSceneLoaded;
            _environmentSceneHookRegistered = true;
            return true;
        }

        internal static bool IsWorldBootSceneHookRegistered() => _worldBootSceneHookRegistered;

        internal static bool IsEnvironmentSceneHookRegistered() => _environmentSceneHookRegistered;

        internal static bool WasBootedWithoutStory() => SessionState.GetBool(BootedWithoutStoryKey, false);

        internal static bool MatchesBootRequest(string requestId, bool playStory) =>
            !string.IsNullOrEmpty(requestId)
            && SessionState.GetString(BootRequestIdKey, string.Empty) == requestId
            && WasBootedWithoutStory() == !playStory;

        internal static bool ApplyFixedWorldEnvironment()
        {
            // MainGameのsceneLoadedで保存済み環境を適用し、地形構築より先にauthored地形を除外する
            // Apply the saved environment on MainGame sceneLoaded, excluding authored terrain before terrain building
            var savedValue = DebugParameters.GetValueOrDefaultInt(
                DebugEnvironmentTypeKey, (int)DebugEnvironmentType.Debug);
            return DebugEnvironmentController.TrySetEnvironment((DebugEnvironmentType)savedValue);
        }

        internal static bool InjectWorldBootSettings(InitializeScenePipeline pipeline)
        {
            UnsubscribeWorldBootScene();
            if (!PlaytestWorldBootSession.TryCreateInitializeProprieties(out var proprieties)) return false;

            // sceneLoadedはStartより前に発火するため、初期化が読む前に固定引数を注入する
            // sceneLoaded fires before Start, so inject fixed arguments before initialization reads them
            pipeline.SetProperty(proprieties);
            return true;
        }

        internal static void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;

            // 通常再生へ設定を漏らさないよう起動状態と購読を一括解除する
            // Clear boot state and subscriptions together so nothing leaks into normal play
            SessionState.SetBool(SkipSaveLoadPlayModeSettings.SessionStateKey, false);
            SessionState.SetBool(GeneratedWorldPlayModeSettings.SessionStateKey, false);
            SessionState.EraseBool(BootedWithoutStoryKey);
            SessionState.EraseString(BootRequestIdKey);
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", false);
            PlaytestWorldBootSession.Clear();
            UnsubscribeWorldBootScene();
            UnsubscribeEnvironmentScene();
            EditorSceneManager.playModeStartScene = null;
            // このPlaytestが設定した隔離だけを外し、テストfixture側の隔離を守る
            // Clear only this playtest's isolation, preserving any test-fixture isolation
            var sessionDebugCache = PlaytestPaths.DebugCacheDirectory;
            if (!string.IsNullOrEmpty(sessionDebugCache) && DebugParametersCacheDirectory.GetOverride() == sessionDebugCache) DebugParametersCacheDirectory.SetOverride(null);
        }

        private static void PrepareCommonBootSession(string serverDirectory, bool playStory, string fixedWorldMapMode)
        {
            var sessionDirectory = PlaytestPaths.CreateSessionDirectory();
            var debugCache = Path.Combine(sessionDirectory, "debug-cache");
            DebugParametersCacheDirectory.CopyDefaultTo(debugCache);

            // ディスク書き込みに失敗したら、次の手動起動が今回のキャッシュを使わないように戻す
            // Restore the cache override if disk writes fail so the next manual boot never inherits it
            var previousOverride = DebugParametersCacheDirectory.GetOverride();
            var configured = false;
            try
            {
                DebugParametersCacheDirectory.SetOverride(debugCache);
                DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, !playStory);
                if (!string.IsNullOrEmpty(serverDirectory)) DebugParameters.SaveString(ServerDirectory.DebugServerDirectorySettingKey, serverDirectory);
                if (fixedWorldMapMode != null) ConfigureFixedWorldDebugSettings(fixedWorldMapMode);
                configured = true;
            }
            finally
            {
                if (!configured) DebugParametersCacheDirectory.SetOverride(previousOverride);
            }
            PlaytestPaths.SetSessionDirectory(sessionDirectory);
        }

        private static void ValidateMapMode(string mapMode)
        {
            if (mapMode != WorldMapMode.Generated && mapMode != WorldMapMode.Template)
                throw new System.ArgumentException($"Unknown map mode: '{mapMode}'", nameof(mapMode));
        }

        private static void HandleWorldBootSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            var pipeline = Object.FindFirstObjectByType<InitializeScenePipeline>();
            InjectWorldBootSettings(pipeline);
        }

        private static void HandleEnvironmentSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 環境ルートを含まない起動シーンでは購読を維持し、MainGameロード時にだけ解除する
            // Keep listening through the boot scene and unsubscribe only when MainGame roots become available
            if (!ApplyFixedWorldEnvironment()) return;
            UnsubscribeEnvironmentScene();
        }

        private static void UnsubscribeWorldBootScene()
        {
            SceneManager.sceneLoaded -= HandleWorldBootSceneLoaded;
            _worldBootSceneHookRegistered = false;
        }

        private static void UnsubscribeEnvironmentScene()
        {
            SceneManager.sceneLoaded -= HandleEnvironmentSceneLoaded;
            _environmentSceneHookRegistered = false;
        }
    }
}
