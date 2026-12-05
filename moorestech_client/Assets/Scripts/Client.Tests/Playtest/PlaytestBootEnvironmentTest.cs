using System;
using System.IO;
using System.Threading;
using Client.DebugSystem.Environment;
using Client.Game;
using Client.Playtest;
using Client.Playtest.Core;
using Common.Debug;
using Cysharp.Threading.Tasks;
using Game.MapGeneration.Transfer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Client.Tests.Playtest
{
    public class PlaytestBootEnvironmentTest
    {
        private string _previousWorkingDirectory;
        private string _previousDebugCacheOverride;
        private string _fixtureRoot;

        [SetUp]
        public void SetUp()
        {
            // 既定キャッシュの相対パスを一時領域に向け、開発者の設定を隔離する
            // Resolve the default relative cache path inside a temporary root
            _previousWorkingDirectory = Directory.GetCurrentDirectory();
            _previousDebugCacheOverride = DebugParametersCacheDirectory.GetOverride();
            _fixtureRoot = Path.Combine(Path.GetTempPath(), $"playtest-boot-{Guid.NewGuid():N}");
            var workingDirectory = Directory.CreateDirectory(Path.Combine(_fixtureRoot, "project")).FullName;
            Directory.SetCurrentDirectory(workingDirectory);
            DebugParametersCacheDirectory.SetOverride(null);
        }

        [TearDown]
        public void TearDown()
        {
            PlaytestBootLifecycle.HandlePlayModeStateChanged(PlayModeStateChange.EnteredEditMode);
            DebugParametersCacheDirectory.SetOverride(_previousDebugCacheOverride);
            Directory.SetCurrentDirectory(_previousWorkingDirectory);
            Directory.Delete(_fixtureRoot, true);
            DestroyRoot<DebugEnvironmentObjectRoot>();
            DestroyRoot<PureNatureEnvironmentObjectRoot>();
            DestroyRoot<OtherEnvironmentObjectRoot>();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PrepareLegacyBootSession_複製したストーリー設定を上書きする(bool playStory)
        {
            // 複製元に逆の値を保存し、既定値や複製だけでは通らないようにする
            // Seed the opposite value so neither the fallback nor the copy can satisfy the assertion
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, playStory);
            PlaytestBootLifecycle.PrepareLegacyBootSession("/master/server_v8", true, playStory, "test-request");

            Assert.That(DebugParametersCacheDirectory.GetOverride(), Is.EqualTo(PlaytestPaths.DebugCacheDirectory));
            Assert.That(DebugParameters.GetValueOrDefaultBool(DebugConst.SkitPlaySettingsKey, playStory), Is.EqualTo(!playStory));
        }

        [TestCase(WorldMapMode.Generated, false)]
        [TestCase(WorldMapMode.Generated, true)]
        [TestCase(WorldMapMode.Template, false)]
        [TestCase(WorldMapMode.Template, true)]
        public void PrepareWorldBootSession_複製したストーリー設定を上書きする(string mapMode, bool playStory)
        {
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, playStory);
            PlaytestBootLifecycle.PrepareWorldBootSession("/master/server_v8", "/tmp/fixed-world", mapMode, 0, playStory, "test-request");

            Assert.That(DebugParametersCacheDirectory.GetOverride(), Is.EqualTo(PlaytestPaths.DebugCacheDirectory));
            Assert.That(DebugParameters.GetValueOrDefaultBool(DebugConst.SkitPlaySettingsKey, playStory), Is.EqualTo(!playStory));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BootPreparationFailure_RestoresCacheAndLeavesNoPendingBoot(bool fixedWorld)
        {
            var previousDirectory = PlaytestPaths.SessionDirectory;
            var fixtureOverride = Path.Combine(_fixtureRoot, "override");
            DebugParametersCacheDirectory.SetOverride(fixtureOverride);
            var defaultCache = Directory.CreateDirectory(DebugParametersCacheDirectory.GetDefault()).FullName;
            var boolParametersPath = Path.Combine(defaultCache, DebugParametersCacheDirectory.BoolFileName);
            File.WriteAllText(boolParametersPath, "{ broken");

            // 既定キャッシュの破損を複製し、隔離先へ切り替えた後の失敗を起こす
            // Copy the malformed default cache so preparation fails after switching the override
            Assert.Throws<ArgumentException>(() =>
            {
                if (fixedWorld)
                    PlaytestBootLifecycle.PrepareWorldBootSession("/master/server_v8", "/tmp/fixed-world", WorldMapMode.Generated, 0, false, "failed");
                else
                    PlaytestBootLifecycle.PrepareLegacyBootSession(string.Empty, true, false, "failed");
            });

            Assert.That(DebugParametersCacheDirectory.GetOverride(), Is.EqualTo(fixtureOverride));
            Assert.That(PlaytestPaths.SessionDirectory, Is.EqualTo(previousDirectory));
            Assert.That(PlaytestBootLifecycle.WasBootedWithoutStory(), Is.False);
            Assert.That(PlaytestBootLifecycle.RestoreAfterDomainReload(true), Is.False);
            Assert.That(PlaytestWorldBootSession.IsPending(), Is.False);

            File.Delete(boolParametersPath);
            PlaytestBootLifecycle.PrepareLegacyBootSession(string.Empty, true, true, "retry");
            Assert.That(PlaytestBootLifecycle.MatchesBootRequest("retry", true), Is.True);
        }

        [Test]
        public void SkipOpeningSkitIfPlaying_抑止起動では操作を記録せず即時失敗する()
        {
            PlaytestBootLifecycle.PrepareLegacyBootSession("/master/server_v8", true, false, "test-request");
            // 起動後に抑止を解除しても、発火済みのはずだった開幕を待たない
            // Turning suppression off after boot must not wait for the missed opening skit
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, false);
            var result = new PlaytestResult();
            var driver = new PlaytestDriver(result, PlaytestPaths.SessionDirectory, CancellationToken.None);

            var skip = driver.SkipOpeningSkitIfPlaying();
            Assert.That(skip.Status, Is.EqualTo(UniTaskStatus.Faulted));
            var exception = Assert.Throws<InvalidOperationException>(() => skip.GetAwaiter().GetResult());
            Assert.That(exception.Message, Does.Contain("ADR 0112").And.Contain("// playtest-boot: play-story"));
            Assert.That(result.Timeline, Is.Empty);
        }

        [Test]
        public void WasBootedWithoutStory_宣言付き起動では後から抑止しても拒否しない()
        {
            PlaytestBootLifecycle.PrepareLegacyBootSession("/master/server_v8", true, true, "test-request");
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, true);

            Assert.That(PlaytestBootLifecycle.WasBootedWithoutStory(), Is.False);
        }

        [Test]
        public void WasBootedWithoutStory_EditMode復帰後の通常起動へ抑止を持ち越さない()
        {
            PlaytestBootLifecycle.PrepareLegacyBootSession("/master/server_v8", true, false, "test-request");
            Assert.That(PlaytestBootLifecycle.WasBootedWithoutStory(), Is.True);

            // EditMode 復帰後、開発者のデバッグ設定で抑止された通常 PlayMode を想定する
            // After returning to Edit Mode, model normal Play Mode with suppression enabled by the developer
            PlaytestBootLifecycle.HandlePlayModeStateChanged(PlayModeStateChange.EnteredEditMode);
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, true);

            Assert.That(PlaytestBootLifecycle.WasBootedWithoutStory(), Is.False);
        }

        [Test]
        public void Generated固定起動_MainGame初期化前に全authored環境を無効化する()
        {
            // MainGameシーンロード直後と同じ構成を作り、地形構築前の環境適用を検証する
            // Recreate the state right after MainGame loads and verify environment application before terrain building
            CreateActiveRoot<DebugEnvironmentObjectRoot>();
            CreateActiveRoot<PureNatureEnvironmentObjectRoot>();
            CreateActiveRoot<OtherEnvironmentObjectRoot>();
            PlaytestBootLifecycle.PrepareWorldBootSession(
                "/master/server_v8", "/tmp/fixed-world", WorldMapMode.Generated, 12345, false, "test-request");

            var applied = PlaytestBootLifecycle.ApplyFixedWorldEnvironment();

            Assert.That(applied, Is.True);
            Assert.That(Object.FindFirstObjectByType<DebugEnvironmentObjectRoot>(FindObjectsInactive.Include).gameObject.activeSelf, Is.False);
            Assert.That(Object.FindFirstObjectByType<PureNatureEnvironmentObjectRoot>(FindObjectsInactive.Include).gameObject.activeSelf, Is.False);
            Assert.That(Object.FindFirstObjectByType<OtherEnvironmentObjectRoot>(FindObjectsInactive.Include).gameObject.activeSelf, Is.False);
        }

        private static void CreateActiveRoot<TRoot>() where TRoot : Component
        {
            new GameObject(typeof(TRoot).Name).AddComponent<TRoot>();
        }

        private static void DestroyRoot<TRoot>() where TRoot : Component
        {
            var root = Object.FindFirstObjectByType<TRoot>(FindObjectsInactive.Include);
            if (root != null) Object.DestroyImmediate(root.gameObject);
        }
    }
}
