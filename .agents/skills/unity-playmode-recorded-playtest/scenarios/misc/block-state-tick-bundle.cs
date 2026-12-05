using Client.Game.InGame.Context;
using Client.Playtest;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using Client.Game.InGame.GearNetwork;
using Server.Event.EventReceive;
using UnityEngine;
using VContainer;

return PlaytestRunner.Run("block-state-tick-bundle", new PlaytestRunOptions { Record = true }, async p =>
{
    await p.SetupFlatGround();
    // 開幕スキットは画面を塞ぐので先に飛ばす
    // Skip the opening skit first since it covers the screen
    await p.SkipOpeningSkit();

    // 束イベントの受信回数を数える
    // Count received bundle events
    var bundleCount = 0;
    var bundleSubscription = ClientContext.VanillaApi.Event.SubscribeEventResponse(ChangeBlockStateEventPacket.EventTag, _ => bundleCount++);

    var origin = new Vector3Int(3, 32, 3);
    await PlaceGearAndCheckState(origin, "1回目");

    // 撤去して同じ座標に置き直しても歯車の複製に現れる
    // The gear still appears in the gear replica after removing and re-placing at the same position
    p.RemoveBlock(origin);
    await p.Until(() => p.GetBlock(origin) == null, 10f, "歯車撤去");
    await p.WaitSeconds(1f);
    await PlaceGearAndCheckState(origin, "再設置後");

    // 歯車はブロック状態を持たなくなった(ADR 0109)ので、束が来るかは他のブロック次第。回数は記録だけ残す
    // Gears no longer carry block state (ADR 0109), so whether a bundle arrives depends on other blocks; only record the count
    p.Note($"[BUNDLE] received={bundleCount}");
    bundleSubscription.Dispose();

    #region Internal
    async UniTask PlaceGearAndCheckState(Vector3Int pos, string label)
    {
        // 新しく置いた歯車は、ブロック状態ではなく歯車の複製(網の作り直しの全量か差分)に現れるのを待つ
        // A newly placed gear is awaited in the gear replica (rebuild full state or diff), not in the block state
        p.PlaceBlockDirect("鉄の歯車", pos, BlockDirection.East);
        var view = await p.WaitBlockGameObject(pos);
        await p.Until(() => ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>().TryReadGear(view.BlockInstanceId, out _), 15f, $"{label} 歯車の複製に反映");
        await p.Screenshot($"gear-{label}");
    }
    #endregion
});
