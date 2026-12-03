using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Client.Playtest.Overlay
{
    /// <summary>
    ///     オーバーレイへの静的窓口。View未生成でも状態更新は安全に受け付ける
    ///     Static entry point to the overlay; state updates are safe even before the view exists
    /// </summary>
    public static class PlaytestOverlay
    {
        public static readonly PlaytestOverlayState State = new();
        private static PlaytestOverlayView _view;
        private static int _hiddenCaptures;
        private static bool _previouslyEnabled;

        public static void EnsureCreatedAndReset()
        {
            // ラン開始ごとに状態を初期化し、Viewは1つだけ生成して使い回す
            // Reset state per run; create the view once and reuse it
            State.Reset();
            if (!Application.isPlaying || _view != null) return;
            var overlayObject = new GameObject("PlaytestOverlay");
            UnityEngine.Object.DontDestroyOnLoad(overlayObject);
            _view = overlayObject.AddComponent<PlaytestOverlayView>();
        }

        public static IDisposable HideForScreenshot()
        {
            // Viewのない撮影はカウントを変えずに拒否する
            // Reject captures without a view before changing the counter.
            if (_view == null) throw new InvalidOperationException("The playtest overlay has not been initialized.");
            if (_hiddenCaptures == 0)
            {
                _previouslyEnabled = _view.enabled;
                _view.enabled = false;
            }
            _hiddenCaptures++;
            return new HiddenCapture();
        }

        private sealed class HiddenCapture : IDisposable
        {
            private bool _released;

            public void Dispose()
            {
                // キャンセルと撮影完了の両方が呼んでも一度だけ返し、最後の撮影が元へ戻す
                // Release once across both cancellation and completion; the last capture restores the original state.
                if (_released) return;
                _released = true;
                if (--_hiddenCaptures == 0) _view.enabled = _previouslyEnabled;
            }
        }

        public static void PushStep(string text) => State.PushLog(PlaytestOverlayLogKind.Step, text);
        public static void PushNote(string text) => State.PushLog(PlaytestOverlayLogKind.Note, text);
        public static PlaytestOverlayLogEntry PushWait(string text) => State.PushLog(PlaytestOverlayLogKind.Wait, text);
        public static void PushAssert(string label, bool passed) => State.PushLog(passed ? PlaytestOverlayLogKind.AssertPass : PlaytestOverlayLogKind.AssertFail, $"{(passed ? "✔" : "✘")} {label}");

        // Digit1→1のように表示ラベルを短縮する
        // Shorten display labels, e.g. Digit1 -> 1
        public static void NotifyKey(Key key, bool down) => State.NotifyKey(key.ToString().Replace("Digit", ""), down);
        public static void NotifyMouseButton(int button, bool down) => State.NotifyMouseButton(button, down);
        public static void NotifyAllKeysReleased() => State.HeldKeys.Clear();
    }
}
