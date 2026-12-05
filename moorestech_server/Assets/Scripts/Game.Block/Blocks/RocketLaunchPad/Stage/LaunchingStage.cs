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
            // 積荷の無い上昇は作れない。残り0は上昇し終えて到着待ち（宇宙エレベーター昇降機の頂上待ちと同じ）
            // Ascent without payload is invalid; zero remaining means ascent finished and arrival is waiting (as the climber waits at the top)
            if (payload.Count == 0) throw new ArgumentException("積荷の無いロケットで打ち上げ中の段階を作ろうとしました", nameof(payload));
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

            // 上昇し終えたtickに到着を試み、入りきらなければ残り0の到着待ちへ移る
            // Try arrival on the tick the ascent ends; if outputs do not fit, move to the zero-remaining arrival wait
            if (RemainingTicks == 1)
            {
                if (TryArrive(execution)) return;
                execution.SetStage(new LaunchingStage(Payload, 0));
                return; // silent-ok: 出力口の空き待ちは通常の待機 / UIの待ち理由でプレイヤーに伝える
            }

            // 到着待ちは出力口が変わったときだけ到着を試す
            // While waiting for arrival, retry only when the output slots change
            if (!reevaluateWait) return; // silent-ok: 出力口の空きが変わるまで再検査不要 / UIは出力満杯を表示する
            TryArrive(execution);
        }

        // 到着できれば待機へ、できなければ待ち理由を立てて段階はそのまま
        // On arrival move to idle; otherwise set the wait reason and keep the stage
        private bool TryArrive(RocketLaunchPadStageExecution execution)
        {
            if (!execution.OutputSlots.TryCompleteArrival(Payload.Id, Payload.Count, out var denyReason))
            {
                execution.SetWaitReason(denyReason);
                return false; // silent-ok: 出力口の空き待ちは通常の待機 / UIの待ち理由でプレイヤーに伝える
            }
            execution.SetWaitReason(RocketLaunchPadWaitReason.None);
            execution.SetStage(IdleStage.Instance);
            return true;
        }

        // 不適合な合図は呼出側が理由付きで通知する
        // The caller reports incompatible commands with their reasons
        internal override RocketLaunchPadCommandResult RequestBuild(RocketLaunchPadStageExecution execution) => RocketLaunchPadCommandResult.NotAwaitingBuildCommand;
        internal override RocketLaunchPadCommandResult RequestLaunch(RocketLaunchPadStageExecution execution) => RocketLaunchPadCommandResult.NotAwaitingLaunchCommand;
        internal override void OnFirstLaunch(RocketLaunchPadStageExecution execution) { } // silent-ok: この段階の初発射反応は不要 / UIは段階を維持し、建造待ちは次tickで再評価する
        internal override float GetRequestPower(RocketLaunchPadStageExecution execution) => 0f;
        internal override RocketCargo CargoOnBoard() => new(Payload, new List<IItemStack>());
        internal override float CalculateProgress(RocketLaunchPadStageExecution execution) => RemainingTicks == 0 ? 1f : Mathf.Clamp01(1f - RemainingTicks / (float)execution.LaunchTotalTicks);
    }
}
