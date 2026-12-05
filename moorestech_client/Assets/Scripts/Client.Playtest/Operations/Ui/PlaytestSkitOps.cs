using System;
using System.Threading;
using Client.Game.InGame.UI.UIState;
using Client.Skit.UI;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Client.Playtest.Operations.Ui
{
    /// <summary>
    ///     開幕スキットを飛ばしてゲーム画面へ抜けるための前提操作
    ///     Precondition operations for skipping the opening skit and landing on the game screen
    /// </summary>
    public static class PlaytestSkitOps
    {
        // 再生されないワールドでも待ちすぎないための、任意スキップの上限
        // Upper bound for the optional skip so worlds without a skit do not stall
        internal const float OptionalSkipTimeoutSeconds = 10f;

        internal static async UniTask SkipRequiredOpeningSkit(float skipTimeoutSeconds, float uiStateTimeoutSeconds, CancellationToken cancellationToken)
        {
            var skitStore = SkitPresentationStateStore.Instance;
            var deadline = Time.realtimeSinceStartup + skipTimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = skitStore.GetCurrent();
                if (current != null && SkitPresentationData.IsIntentAllowed(current.AllowedIntents, SkitPresentationData.SkipIntent)
                                    && skitStore.TrySkip(current.SessionId, current.SceneRevision).Ok)
                {
                    await PlaytestUiOps.WaitUiState(UIStateEnum.GameScreen, uiStateTimeoutSeconds, cancellationToken);
                    return;
                }
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }

            throw new TimeoutException("Opening skit's skip intent was never accepted");
        }

        // スキットが再生されないワールドもあるため、最大timeoutSecondsまで再生開始を待ち、始まっていれば飛ばして終わりを待つ
        // Some worlds never play the opening skit, so wait up to timeoutSeconds for it to start, then skip it and wait for it to end
        public static UniTask SkipOpeningSkitIfPlaying(float timeoutSeconds) =>
            SkipOpeningSkitIfPlaying(timeoutSeconds, CancellationToken.None);

        internal static async UniTask SkipOpeningSkitIfPlaying(float timeoutSeconds, CancellationToken cancellationToken)
        {
            var skitStore = SkitPresentationStateStore.Instance;
            var deadline = Time.realtimeSinceStartup + timeoutSeconds;
            var skitSkipped = false;
            while (Time.realtimeSinceStartup < deadline)
            {
                var current = skitStore.GetCurrent();
                var canSkip = current != null && SkitPresentationData.IsIntentAllowed(current.AllowedIntents, SkitPresentationData.SkipIntent);

                // 飛ばし終えたあとにskipが引けなくなったら完了。まだ一度も出ていないなら再生開始を待ち続ける
                // Once skipped, losing the skip intent means it ended; before that, keep waiting for it to start
                if (!canSkip && skitSkipped) break;
                cancellationToken.ThrowIfCancellationRequested();
                if (canSkip) skitSkipped |= skitStore.TrySkip(current.SessionId, current.SceneRevision).Ok;
                await UniTask.Delay(TimeSpan.FromSeconds(0.25f), ignoreTimeScale: true, cancellationToken: cancellationToken);
            }

            Debug.Log(skitSkipped ? "[Playtest] 開幕スキットをSkipインテントで飛ばした" : "[Playtest] 開幕スキットは再生されなかった");
        }
    }
}
