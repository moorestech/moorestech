using System;
using Game.Gear.Sync.State;
using UniRx;

namespace Game.Gear.Sync
{
    // 歯車網を読むだけの契約。可変な網そのものは出さず、全量の切り出しと現在のハッシュだけを渡す（流体のIFluidNetworkLookupと同型）
    // Read-only contract for the gear networks; the mutable graph stays hidden, only the full state and the current hash are handed out (same shape as the fluid's IFluidNetworkLookup)
    public interface IGearNetworkLookup
    {
        // 網を作り直した直後に流れる。全量の送信がこれを購読する
        // Fires right after the networks are rebuilt; the full-state send subscribes to it
        IObservable<Unit> OnTopologyRebuilt { get; }
        GearNetworkFullState CaptureFullState();

        // 今の網を走査してハッシュを出す。本物のハッシュを送るtick(4tickに1回)だけ呼ばれる
        // Walks the current graph for its hash; called only on ticks that send a real hash (once per four ticks)
        uint ComputeStateHash();
    }
}
