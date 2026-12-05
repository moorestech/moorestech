using System;
using System.Collections.Generic;
using Core.Item.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using UnityEngine;

namespace Game.Block.Blocks.RocketLaunchPad.Stage
{
    // 上昇中の1便。資材は打ち上げで使い切り、積荷だけを軌道到着まで持つ
    // A rocket in ascent; materials were consumed at launch and only the payload is held until orbital arrival
    public sealed class LaunchingStage : RocketLaunchPadStage, IProgressingStage
    {
        public override RocketLaunchPadPhase Phase => RocketLaunchPadPhase.Launching;
        public uint RemainingTicks { get; }
        public readonly IItemStack Payload;

        public LaunchingStage(IItemStack payload, uint remainingTicks)
        {
            // 積荷の無い上昇と残り0の進行段階は作れない
            // Ascent without payload and a progressing stage with zero remaining are invalid
            if (payload.Count == 0) throw new ArgumentException("積荷の無いロケットで打ち上げ中の段階を作ろうとしました", nameof(payload));
            if (remainingTicks == 0) throw new ArgumentOutOfRangeException(nameof(remainingTicks), "進行段階は残りtickが1以上です");
            Payload = payload;
            RemainingTicks = remainingTicks;
        }

        internal override void Advance(RocketLaunchPadStageExecution execution, float tickPower, bool reevaluateWait)
        {
            // 上昇が続く間は残り時間だけ減らす
            // While ascending, only count down the remaining time
            if (1 < RemainingTicks)
            {
                execution.SetStage(new LaunchingStage(Payload, RemainingTicks - 1));
                return;
            }

            // 上昇し終えたら軌道到着。入りきらなければ出力口が変わるまでここで待つ
            // On finishing the ascent arrive in orbit; if outputs do not fit, wait here until the output slots change
            if (!reevaluateWait) return; // silent-ok: 出力口の空きが変わるまで再検査不要 / UIは出力満杯を表示する
            if (!execution.OutputSlots.TryCompleteArrival(Payload.Id, Payload.Count, out var denyReason))
            {
                execution.SetWaitReason(denyReason);
                return; // silent-ok: 出力口の空き待ちは通常の待機 / UIの待ち理由でプレイヤーに伝える
            }
            execution.SetWaitReason(RocketLaunchPadWaitReason.None);
            execution.SetStage(IdleStage.Instance);
        }

        // 不適合な合図は呼出側が理由付きで通知する
        // The caller reports incompatible commands with their reasons
        internal override RocketLaunchPadCommandResult RequestBuild(RocketLaunchPadStageExecution execution) => RocketLaunchPadCommandResult.NotAwaitingBuildCommand;
        internal override RocketLaunchPadCommandResult RequestLaunch(RocketLaunchPadStageExecution execution) => RocketLaunchPadCommandResult.NotAwaitingLaunchCommand;
        internal override void OnFirstLaunch(RocketLaunchPadStageExecution execution) { } // silent-ok: この段階の初発射反応は不要 / UIは段階を維持し、建造待ちは次tickで再評価する
        internal override float GetRequestPower(RocketLaunchPadStageExecution execution) => 0f;
        internal override RocketCargo CargoOnBoard() => new(Payload, new List<IItemStack>());
        internal override float CalculateProgress(RocketLaunchPadStageExecution execution) => Mathf.Clamp01(1f - RemainingTicks / (float)execution.LaunchTotalTicks);
    }
}
