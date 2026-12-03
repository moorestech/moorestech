using System.Collections;
using System.Threading;
using Client.Playtest;
using Client.Playtest.Core;
using Client.Playtest.Operations;
using Client.Playtest.Overlay;
using Client.Tests.EditModeInPlayingTest.Util;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.EditModeInPlayingTest.Playtest
{
    [Category("CiShardClientPlay3")]
    public class PlaytestScreenshotCancellationTest
    {
        [UnityTest]
        public IEnumerator 重なった撮影を順に取り消すと最後に操作ログの表示が戻る()
        {
            EditModeInPlayingTestUtil.EnterPlayModeUtil();
            yield return new EnterPlayMode(expectDomainReload: true);
            PlaytestOverlay.EnsureCreatedAndReset();
            var view = Object.FindFirstObjectByType<PlaytestOverlayView>();
            using var first = new CancellationTokenSource();
            using var second = new CancellationTokenSource();
            var result = new PlaytestResult();

            // 撮影要求はフレームを待つ。どちらも書き出す前に終了させる
            // Both captures wait for the next frame. Cancel before either starts writing a file.
            var a = new PlaytestDriver(result, Application.temporaryCachePath, first.Token);
            var b = new PlaytestDriver(result, Application.temporaryCachePath, second.Token);
            var firstCapture = a.ScreenshotWithoutOverlay("cancelled-first").SuppressCancellationThrow();
            var secondCapture = b.ScreenshotWithoutOverlay("cancelled-second").SuppressCancellationThrow();
            Assert.IsFalse(view.enabled);
            first.Cancel();
            Assert.IsFalse(view.enabled);
            second.Cancel();
            Assert.IsTrue(view.enabled);
            yield return firstCapture.ToCoroutine(cancelled => Assert.IsTrue(cancelled));
            yield return secondCapture.ToCoroutine(cancelled => Assert.IsTrue(cancelled));
            Assert.IsEmpty(result.Screenshots);

            yield return new ExitPlayMode();
            UnityEditor.SessionState.SetBool("DebugObjectsBootstrap_Disabled", false);
        }
    }
}
