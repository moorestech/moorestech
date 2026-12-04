using System.Collections.Generic;
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V14ToV15
{
    /// <summary>
    /// 版14の打ち上げ中の発射台を待機へ直す（冪等）。版14は打ち上げ開始時に成果を出し終え積荷を持たないため、待機にしても二重取りも欠落も起きない
    /// Turn version-14 launching pads into idle (idempotent); version 14 delivered outputs at launch start and holds no payload, so idling neither duplicates nor loses anything
    /// </summary>
    internal sealed class RocketLaunchingPhaseNormalizer : ISaveMigrationPart
    {
        // 発射台コンポーネントのSaveKey(typeof FullName)。ステップは現行の型を参照しないので文字列で持つ
        // The launch pad component's SaveKey (typeof FullName); the step never references live types, so it is kept as a string
        private const string LaunchPadSaveKey = "Game.Block.Blocks.RocketLaunchPad.RocketLaunchPadProcessorComponent";
        private const string PhaseKey = "phase";
        private const string RemainingSecondsKey = "remainingSeconds";
        private const int LaunchingPhase = 5;
        private const int IdlePhase = 0;

        private readonly List<JObject> _targets = new();

        public bool TryPrepare(JObject save, out string failureReason)
        {
            if (!MigrationSaveJson.TryCollectBlockStates(save, out var states, out failureReason)) return false;
            foreach (var state in states)
            {
                // 発射台以外と明示nullは対象外。nullはロード側の欠損検査が理由を出す
                // Skip non-pads and explicit null; the loader's absence check reports null
                var padToken = state[LaunchPadSaveKey];
                if (MigrationSaveJson.IsAbsentOrNull(padToken)) continue; // silent-ok: 発射台でないブロックはキーが無い。明示nullはロードの欠損検査が拒否する / BlockComponentStateReader の例外
                if (!(padToken is JObject padState)) return MigrationSaveJson.Reject($"{LaunchPadSaveKey} がオブジェクトではありません。 type={padToken.Type}", out failureReason);

                // 版14の打ち上げ中は成果を出し終えているので全部待機へ直す。このステップは版14のセーブにだけ走る
                // Version-14 launching pads already delivered outputs, so all become idle; this step runs only on version-14 saves
                if (padState[PhaseKey]?.Type != JTokenType.Integer || padState[PhaseKey].Value<int>() != LaunchingPhase) continue; // silent-ok: 打ち上げ中以外は版15でも同じ意味 / 段階値の破損は復元側が警告して待機へ戻す
                _targets.Add(padState);
            }
            return true;
        }

        public string ApplyAndSummarize()
        {
            foreach (var padState in _targets)
            {
                padState[PhaseKey] = IdlePhase;
                padState[RemainingSecondsKey] = 0d;
            }
            return $"打ち上げ中から待機へ直した発射台={_targets.Count}台";
        }
    }
}
