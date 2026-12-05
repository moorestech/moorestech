using System;
using System.Threading;
using Client.Playtest.Core;
using Client.Playtest.Operations.Ui;
using Cysharp.Threading.Tasks;

namespace Client.Playtest
{
    /// <summary>
    ///     開幕スキットのスキップ
    ///     Skip operations for the opening skit
    /// </summary>
    internal class PlaytestSkitDriver
    {
        private const float RequiredSkipTimeoutSeconds = 30f;
        private const float GameScreenTimeoutSeconds = 15f;

        private readonly PlaytestReporter _reporter;
        private readonly CancellationToken _cancellationToken;

        public PlaytestSkitDriver(PlaytestReporter reporter, CancellationToken cancellationToken)
        {
            _reporter = reporter;
            _cancellationToken = cancellationToken;
        }

        public async UniTask SkipOpeningSkitIfPlaying()
        {
            EnsureStoryEnabled();
            await _reporter.Act("開幕スキットを再生中なら飛ばす", () => PlaytestSkitOps.SkipOpeningSkitIfPlaying(PlaytestSkitOps.OptionalSkipTimeoutSeconds, _cancellationToken));
        }

        public async UniTask SkipRequiredOpeningSkit()
        {
            EnsureStoryEnabled();
            await _reporter.Act("開幕スキットを飛ばす", () => PlaytestSkitOps.SkipRequiredOpeningSkit(RequiredSkipTimeoutSeconds, GameScreenTimeoutSeconds, _cancellationToken));
        }

        private static void EnsureStoryEnabled()
        {
            // 起動時に抑止したスキットは発火済みの機会を取り戻せない
            // A skit suppressed at boot has already missed its trigger
            if (PlaytestBootLifecycle.WasBootedWithoutStory())
                throw new InvalidOperationException("この実行はストーリーを流さずに起動している（ADR 0112）。開幕スキットを確かめるならシナリオの行頭に // playtest-boot: play-story を書き、そうでなければ開幕スキットを飛ばす操作を消す");
        }
    }
}
