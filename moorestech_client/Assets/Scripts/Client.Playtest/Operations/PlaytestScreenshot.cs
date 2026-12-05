using System;
using System.IO;
using System.Threading;
using Client.Playtest.Overlay;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Client.Playtest.Operations
{
    /// <summary>
    ///     GameViewのスクリーンショットを撮影して実行ディレクトリへ保存する
    ///     Captures a GameView screenshot into the run directory
    /// </summary>
    public static class PlaytestScreenshot
    {
        // 操作ログがゲーム画面を隠さないよう、静止画の撮影中だけ表示を一時停止する
        // Suspend the action overlay for the still capture so game UI remains visible
        public static async UniTask ScreenshotWithoutOverlay(this PlaytestDriver driver, string name)
        {
            var token = driver.CancellationToken;
            token.ThrowIfCancellationRequested();
            using var hidden = PlaytestOverlay.HideForScreenshot();
            using var cancellation = token.Register(hidden.Dispose);
            await UniTask.DelayFrame(1, cancellationToken: token);
            await driver.Screenshot(name);
        }

        public static UniTask<string> Capture(string runDirectory, string name) => Capture(runDirectory, name, CancellationToken.None);

        internal static async UniTask<string> Capture(string runDirectory, string name, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(runDirectory, $"{name}.png");
            if (File.Exists(path)) File.Delete(path);

            // ScreenCaptureはUIオーバーレイ込みのGameViewを撮る（フォーカス不要）
            // ScreenCapture takes the GameView including UI overlays (no focus needed)
            ScreenCapture.CaptureScreenshot(path);

            // 書き出しは非同期なのでファイル出現をフレームポーリングで待つ
            // The write is asynchronous, so poll per frame until the file appears
            var startTime = Time.realtimeSinceStartup;
            while (!File.Exists(path))
            {
                if (10f < Time.realtimeSinceStartup - startTime)
                {
                    throw new TimeoutException($"screenshot '{name}' was not written within 10s");
                }
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }
            return path;
        }
    }
}
