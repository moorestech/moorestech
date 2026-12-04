using System;
using Game.Gear.Sync.Diff;
using UniRx;

namespace Game.Gear.Common
{
    // 歯車tickの唯一の入口。溜まった外部入力を網へ書いて需給を計算し、過負荷判定・発電機の毎tick駆動・状態通知を順に行う
    // Sole entry point of the gear tick: writes accumulated inputs into the graph and settles supply-demand, then overload checks, per-tick generator driving and state notification
    public class GearTickUpdater
    {
        private readonly GearNetworkDatastore _gearNetworkDatastore;
        private readonly Subject<GearTickDiff> _onTickDiffPublished = new();

        // このtickの計算に使った外部入力の変化。記録器の入れ物をそのまま持つので、次のUpdateまで有効
        // The input changes used by this tick's computation; it is the recorder's own instance, valid until the next Update
        private GearTickDiff _tickDiff = new();

        // tick本体の最後に1回流れる。差分を送る側はこれを購読し、連番つきで送る
        // Fires once at the end of the tick body; the sender subscribes and sends the diff with a sequence id
        public IObservable<GearTickDiff> OnTickDiffPublished => _onTickDiffPublished;

        public GearTickUpdater(GearNetworkDatastore gearNetworkDatastore)
        {
            _gearNetworkDatastore = gearNetworkDatastore;
        }

        public void Update()
        {
            // 網は前tickの末尾で作り直し済み。ここでは適用済みの網だけを計算する
            // Networks were rebuilt at the previous tick end; only applied networks are computed here
            _tickDiff = _gearNetworkDatastore.StepWithPendingInputs();

            // 需給確定後に過負荷を判定し、発電機の燃料消費と出力更新を進める(ここでの出力変化は次tickの差分に載る)
            // Check overloads on settled values, then advance generator fuel and output (output changes here ride the next tick's diff)
            _gearNetworkDatastore.TickOverloadChecks();
            _gearNetworkDatastore.ConsumeContinuousGeneratorTicks();
            _gearNetworkDatastore.NotifySteppedGearStates();
        }

        public void PublishTickDiff()
        {
            _onTickDiffPublished.OnNext(_tickDiff);
        }
    }
}
