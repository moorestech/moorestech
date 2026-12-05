using System;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;

namespace Game.Block.Blocks.RocketLaunchPad.Stage
{
    // 段階ごとの振る舞いを必須にして追加時の実装漏れを防ぐ
    // Require behavior on every stage so additions cannot omit an operation
    public abstract class RocketLaunchPadStage
    {
        public abstract RocketLaunchPadPhase Phase { get; }
        internal abstract void Advance(RocketLaunchPadStageExecution execution, float tickPower, bool reevaluateWait);
        internal abstract RocketLaunchPadCommandResult RequestBuild(RocketLaunchPadStageExecution execution);
        internal abstract RocketLaunchPadCommandResult RequestLaunch(RocketLaunchPadStageExecution execution);
        internal abstract void OnFirstLaunch(RocketLaunchPadStageExecution execution);
        internal abstract float GetRequestPower(RocketLaunchPadStageExecution execution);
        internal abstract float CalculateProgress(RocketLaunchPadStageExecution execution);
        internal abstract RocketCargo CargoOnBoard();
    }

    // 積荷と資材は打ち上げ前の段階だけ、上昇中の積荷は `LaunchingStage` が持つ。残り時間は進行段階だけ
    // Cargo and materials are held only before launch, the ascending payload is held by LaunchingStage, and only progressing stages hold remaining time
    public abstract class LoadedRocketStage : RocketLaunchPadStage
    {
        public readonly RocketCargo Cargo;
        protected LoadedRocketStage(RocketCargo cargo)
        {
            if (!cargo.IsLoaded) throw new ArgumentException("積荷の無いロケットで積載中の段階を作ろうとしました", nameof(cargo));
            Cargo = cargo;
        }

        internal sealed override RocketCargo CargoOnBoard() => Cargo;
    }

    // 残り時間を持つ段階。打ち上げ中の残り0は上昇し終えた到着待ちを表す
    // A stage holding remaining time; zero while launching means the ascent finished and arrival is waiting
    public interface IProgressingStage
    {
        uint RemainingTicks { get; }
    }
}
