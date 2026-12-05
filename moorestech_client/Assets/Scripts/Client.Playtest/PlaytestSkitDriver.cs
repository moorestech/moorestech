using System;
using Client.Playtest.Core;
using Client.Playtest.Operations.Ui;
using Cysharp.Threading.Tasks;

namespace Client.Playtest
{
    /// <summary>
    ///     開幕スキットの任意スキップ
    ///     Optional skip for the opening skit
    /// </summary>
    internal class PlaytestSkitDriver
    {
        private readonly PlaytestReporter _reporter;

        public PlaytestSkitDriver(PlaytestReporter reporter)
        {
            _reporter = reporter;
        }

        public async UniTask SkipOpeningSkitIfPlaying()
        {
            // ストーリーなしの起動で呼ぶと出ないスキットを10秒待って静止画を録るので、待たずに理由を出して落とす
            // Under a story-suppressed boot this would wait 10s for a skit that never comes, so fail fast with the reason
            if (PlaytestBootLifecycle.WasBootedWithoutStory())
                throw new InvalidOperationException("この実行はストーリーを流さずに起動している（ADR 0112）。開幕スキットを確かめるならシナリオの行頭に // playtest-boot: play-story を書き、そうでなければ SkipOpeningSkitIfPlaying の呼び出しを消す");
            await _reporter.Act("開幕スキットを再生中なら飛ばす", () => PlaytestSkitOps.SkipOpeningSkitIfPlaying(PlaytestSkitOps.OptionalSkipTimeoutSeconds));
        }
    }
}
