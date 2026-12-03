using Game.Context;
// 出荷マスタで核融合炉を動かして宇宙エレベーター拠点へ給電し、ケーブルで接続して、ICチップLv1 が1回の昇降ぶん（500個）そろうまで昇らず、そろうと昇り切り出口に計算データが出ることを確かめる
// On the shipped master, power the space elevator base from a fusion reactor, connect it with cables, and see IC chips Lv1 wait until one climb (500) is in, then climb and deliver compute data
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.Block;
using Client.Game.InGame.Map.MapObject;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Block.Blocks.PowerGenerator;
using Game.Block.Blocks.SpaceElevator;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.EnergySystem;
using Game.Fluid;
using Game.Orbit;
using Game.Research;
using Game.SpaceElevator;
using Game.UnlockState;
using Mooresmaster.Model.BlocksModule;
using Server.Protocol.PacketResponse.Util.ElectricWire.Connection;
using UnityEngine;
using UnityEngine.InputSystem;

var research = new[] { "01a16291-4094-7369-a87f-5dfe2197d25e", "019e3af0-297f-726e-8a02-0a8518124e6d" }.Select(Guid.Parse).ToArray(); // 軌道エレベーターの建設・核融合炉
var (reactorPos, elevatorPos) = (new Vector3Int(-20, 32, 0), new Vector3Int(2, 32, 0));
return PlaytestRunner.Run("tier9-6-fusion-elevator", new PlaytestRunOptions { Record = true }, async p =>
{
    await p.SetupFlatGround();
    await p.SkipOpeningSkitIfPlaying();
    await p.Until(() => p.CurrentUiState == UIStateEnum.GameScreen && Camera.main != null, 15f, "GameScreen とメインカメラに戻った");
    // 地形(メサ・岩)が炉と拠点の手前に湧いて照準と画面を塞ぐので、地形の表示と生成を止める
    // Terrain (mesas, rocks) spawns in front of the reactor and base and blocks aim and view, so stop its display and spawning
    UnityEngine.Object.FindFirstObjectByType<MapObjectGameObjectDatastore>().SetActive(false);
    await PlaytestUiOps.PrepareBackgroundInputAndWaitEnabled(p);
    p.WarpPlayer(new Vector3(0f, 32.5f, -15f));
    var (deuteriumId, cableId) = (MasterHolder.FluidMaster.GetFluidId(Guid.Parse("01a167e9-21b2-7bb0-b6a3-0f17d349704e")), MasterHolder.ItemMaster.GetItemId(Guid.Parse("01a16290-f793-748b-a0b0-91d44be0d4ab")));
    var (payloadGuid, computeDataId) = (Guid.Parse("f6dd7835-0845-4877-87d0-b719d037ae7d"), PlaytestItemOps.ResolveItemId("計算データ")); // ICチップLv1
    var baseParam = (SpaceElevatorBaseBlockParam)MasterHolder.BlockMaster.Blocks.Data.Single(block => block.Name == "宇宙エレベーター拠点").BlockParam;
    var (payloadId, countPerClimb) = (MasterHolder.ItemMaster.GetItemId(payloadGuid), baseParam.CarriedPayloads.Single(x => x.PayloadItemGuid == payloadGuid).CountPerClimb);

    // 軌道エレベーターの建設と核融合炉を前提ごと完了扱いにし、拠点が研究から解放されたことを確かめる
    // Mark orbital elevator construction and fusion reactor done with prerequisites, then confirm the base is unlocked by research
    await p.RunOnServer("軌道エレベーターの建設と核融合炉を前提ごと完了扱いにする", () => ServerContext.GetService<IResearchDataStore>().LoadResearchData(new ResearchSaveJsonObject { CompletedResearchGuids = WithPrerequisites(research).Select(g => g.ToString()).ToList() }));
    await p.WaitForResearch(research, Array.Empty<Guid>(), 15f, "軌道エレベーターの建設と核融合炉が完了扱いになった");
    var baseUnlocked = false;
    await p.RunOnServer("サーバーの判定結果を読む", () => baseUnlocked = ServerContext.GetService<IGameUnlockStateDataController>().BlockUnlockStateInfos[Guid.Parse("01a162aa-cec0-738c-93c5-f58adc87fa7f")].IsUnlocked);
    p.Assert(baseUnlocked, "軌道エレベーターの建設で拠点が解放された");

    // 核融合炉に重水素を入れて開き、稼働表示と燃料タンクを確かめる
    // Fuel the fusion reactor with deuterium, open it and check the operating display and fuel tank
    p.Note("核融合炉に重水素を入れて開き、発電の稼働表示と燃料タンクが出ることを確かめる");
    var reactor = await p.PlaceBlockDirect("核融合炉", reactorPos, BlockDirection.North);
    await Refuel();
    await WaitPlaced(reactorPos);
    await OpenBlock(reactorPos, 9.5f, "generator-section");
    await p.UntilUiElement("generator-fluid-slots", 15f);
    await p.Screenshot("01-fusion-reactor-operating");
    await CloseUi();

    // 拠点を置き、炉から広範囲電柱経由で給電する
    // Place the base and power it from the reactor through a wide-range pole
    p.Note("宇宙エレベーター拠点を置き、核融合炉と電線でつなぐ");
    var elevator = await p.PlaceBlockDirect("宇宙エレベーター拠点", elevatorPos, BlockDirection.North);
    var pole = (await p.PlaceBlockDirect("広範囲電柱", new Vector3Int(0, 32, -3), BlockDirection.North)).GetComponent<IElectricWireConnector>();
    var free = new ConnectionLineRecord(Guid.Parse("872372d5-2998-4fb7-826c-593ceeafcfb2"), Array.Empty<ConnectToolMaterialCost>());
    var wired = new List<bool>();
    await p.RunOnServer("炉 → 電柱 → 拠点を配線する", () =>
    {
        wired.Add(ElectricWireSystemUtil.TryConnectBothSides(reactor.GetComponent<IElectricWireConnector>(), pole, free));
        wired.Add(ElectricWireSystemUtil.TryConnectBothSides(pole, elevator.GetComponent<IElectricWireConnector>(), free));
    });
    p.Assert(wired.Count == 2 && wired.All(w => w), "炉と拠点を電線でつないだ");
    var elevatorObject = await WaitPlaced(elevatorPos);

    // 未選択の拠点を開くと積荷の一覧が出る。ICチップLv1 の行を押して選ぶと、ケーブルが無いので接続できず理由が出る（ADR 0106 の 7「選んでから接続」）
    // Opening the unselected base shows the cargo list; after pressing the IC chip Lv1 row the base cannot connect without cables and shows why (ADR 0106 §7)
    var cargoRow = $"space-elevator-cargo-row-{payloadId.AsPrimitive()}";
    await OpenBlock(elevatorPos, 4.5f, cargoRow);
    await p.Screenshot("02a-elevator-cargo-list");
    await p.ClickUi(cargoRow);
    await p.Until(() => Detail().SelectedCargoItemId == payloadId && Detail().Status == SpaceElevatorBaseStatus.InsufficientCable, 10f, "ICチップLv1 を選び、サーバーがケーブル不足と判定した");
    await p.UntilUiElement("space-elevator-status", 15f);
    await p.Screenshot("02-elevator-not-enough-cable");
    // 1基目に要るケーブルの軌道到着でプールを満たし、接続する（本物の打ち上げは段4で確かめた）
    // Fill the pool with the first base's cables arriving in orbit, then connect (the real launch was covered in stage 4)
    var firstElevatorCableCount = ((SpaceElevatorBaseBlockParam)elevator.BlockMasterElement.BlockParam).FirstElevatorCableCount;
    var cableMultiplier = ((SpaceElevatorBaseBlockParam)elevator.BlockMasterElement.BlockParam).CableCountMultiplierPerConnectedElevator;
    p.Assert(Detail().RequiredCableCount == firstElevatorCableCount, $"接続前は次の1基に{firstElevatorCableCount}本が要る required={Detail().RequiredCableCount}");
    p.Note($"1基目に要るグラフェンケーブル（{firstElevatorCableCount}本）の軌道到着をサーバーで起こし、接続ボタンを押す");
    await p.RunOnServer("1基目のケーブルを軌道へ到着させる", () => ServerContext.GetService<IOrbitalArrivalService>().Arrive(cableId, firstElevatorCableCount));
    await p.Until(() => Detail().CablePoolAmount == firstElevatorCableCount, 10f, $"プールが{firstElevatorCableCount}本になった");
    await p.ClickUi("space-elevator-connect");
    await p.Until(() => Detail().IsConnected, 10f, "拠点が接続済みになった");
    await p.WaitForCableCount(0, 10f, "プールから1基目の本数が引かれた");
    await p.Until(() => Detail().RequiredCableCount == (long)firstElevatorCableCount * cableMultiplier, 10f, $"次の1基の本数が{(long)firstElevatorCableCount * cableMultiplier}本に増えた");
    var (cableObject, climberObject) = (elevatorObject.GetComponentsInChildren<Transform>(true).First(t => t.name == "Cable").gameObject, elevatorObject.GetComponentsInChildren<Transform>(true).First(t => t.name == "Climber"));
    await p.Until(() => cableObject.activeSelf, 10f, "ケーブルが現れた");
    await p.Screenshot("03-elevator-connected");

    // 1回の昇降に満たない ICチップでは昇らず入口に残り、そろうと電力を使って昇り始める。UI を閉じて南から見上げる
    // Fewer IC chips than one launch stay waiting in the inlet; a full launch climbs on power. Close the UI and look up from the south
    p.Note($"ICチップLv1 を{countPerClimb - 1}個だけ入口に入れ、昇らずに待つことを確かめる");
    await Refuel();
    await p.RunOnServer($"ICチップLv1 {countPerClimb - 1}個を拠点の入口へ入れる", () => Inlet().SetItem(0, payloadId, countPerClimb - 1));
    await p.WaitSeconds(3f);
    p.Assert(Detail().Status == SpaceElevatorBaseStatus.WaitingSatellite && Inlet().InventoryItems[0].Count == countPerClimb - 1, $"1回の昇降に満たないと昇らず入口に残る status={Detail().Status} inlet={Inlet().InventoryItems[0].Count}");
    await p.Screenshot("04-elevator-waiting-payload");
    // 昇り始めで状態表示が変わると閉じるボタンの位置がずれてクリックが外れるため、そろえる前に UI を閉じる
    // Close the UI before topping up; the status change at climb start shifts the close button and the click misses
    await CloseUi();
    await p.RunOnServer($"ICチップLv1 を{countPerClimb}個にそろえる", () => Inlet().SetItem(0, payloadId, countPerClimb));
    await p.Until(() => Detail().Status is SpaceElevatorBaseStatus.Climbing or SpaceElevatorBaseStatus.LowPower, 15f, "昇降が始まった");
    var startY = climberObject.localPosition.y;
    p.WarpPlayer(new Vector3(elevatorPos.x + 4.5f, 32.5f, -20f));
    for (var frame = 0; frame < 40; frame++) { SemanticInput.MouseDragBy(new Vector2(0f, 4f)); await UniTask.Yield(); }
    await p.WaitSeconds(10f);
    p.Assert(climberObject.localPosition.y > startY, $"昇降機が上がった start={startY:F2} now={climberObject.localPosition.y:F2}");
    p.Assert(Detail().ClimbProgress > 0f, $"昇降の進みが増えた progress={Detail().ClimbProgress:F3}");
    await p.Screenshot("05-elevator-climbing");

    // 昇り切ると到着の表どおりの成果が出口に出る（電力不足で遅くなる分を見込んで待ちは3倍）
    // On reaching the top the arrival-table output appears at the outlet (the wait is tripled for low-power slowdown)
    var climbSeconds = ((SpaceElevatorBaseBlockParam)elevator.BlockMasterElement.BlockParam).ClimbSeconds;
    var expected = (await p.ReadArrivalOutputs(payloadId, countPerClimb)).Where(s => s.Id == computeDataId).Sum(s => s.Count);
    p.Assert(countPerClimb == 500 && expected == 40, $"ICチップLv1 の1回の昇降は500個で、到着成果は計算データ40個（{countPerClimb} 個 → {expected} 個）");
    p.Note($"昇降 {climbSeconds} 秒を早送りせずに待つ");
    var deadline = Time.realtimeSinceStartup + climbSeconds * 3f + 10f;
    for (var second = 0; !Delivered() && Time.realtimeSinceStartup < deadline; second++)
    {
        if (second % 10 == 0) await Refuel();
        await UniTask.Delay(1000);
    }
    await p.Until(Delivered, 0f, $"昇り切って出口に計算データ{expected}個が出た");
    await OpenBlock(elevatorPos, 4.5f, "space-elevator-output-grid");
    await p.Screenshot("06-elevator-delivered");
    await CloseUi();

    // 接続済みの拠点を撤去すると最後の1基分（1基だけなら1基目の本数）がプールへ戻る
    // Removing the connected base returns the last base's cost (the first count when only one) to the pool
    p.Note($"接続済みの拠点を撤去し、プールに{firstElevatorCableCount}本が戻ることを確かめる");
    p.Assert(await p.RemoveBlock(elevatorPos), "拠点を撤去した");
    await p.WaitForCableCount(firstElevatorCableCount, 10f, $"プールに{firstElevatorCableCount}本が戻った");
    p.Note("段6 完了");

    #region Internal

    IEnumerable<Guid> WithPrerequisites(IEnumerable<Guid> targets)
    {
        // 前提を辿って閉包を作る（CompleteResearch は素材と前提が揃わないと拒むため使わない）
        // Walk prerequisites into a closure (CompleteResearch refuses without items and prerequisites)
        var (done, pending) = (new HashSet<Guid>(), new Stack<Guid>(targets));
        while (pending.TryPop(out var guid))
            if (done.Add(guid)) foreach (var prev in MasterHolder.ResearchMaster.GetResearch(guid).PrevResearchNodeGuids) pending.Push(prev);
        return done;
    }

    SpaceElevatorBaseStateDetail Detail()
    {
        var detail = elevator.GetComponent<SpaceElevatorClimberComponent>().GetBlockStateDetails().Single(d => d.Key == SpaceElevatorBaseStateDetail.BlockStateDetailKey);
        return MessagePack.MessagePackSerializer.Deserialize<SpaceElevatorBaseStateDetail>(detail.Value);
    }

    SpaceElevatorBaseInventoryComponent Inlet() => elevator.GetComponent<SpaceElevatorBaseInventoryComponent>();
    bool Delivered() => Inlet().InventoryItems.Skip(1).Where(s => s.Id == computeDataId).Sum(s => s.Count) == expected;

    // 炉のタンクは数十秒で空になるので、長い待ちの前と間に満タンまで入れ直す（溢れた分は捨てる）
    // The reactor tank empties within tens of seconds, so top it up before and during long waits (overflow is dropped)
    async UniTask Refuel() => await p.RunOnServer("核融合炉へ重水素を満タンまで入れる", () => reactor.GetComponent<VanillaElectricGeneratorComponent>().AddLiquid(new FluidStack(100000, deuteriumId), default));

    async UniTask<BlockGameObject> WaitPlaced(Vector3Int pos)
    {
        var blockObject = await p.WaitBlockGameObject(pos);
        await p.Until(() => !blockObject.IsPlayingPlaceAnimation, 30f, $"{pos} の設置演出が終わった");
        return blockObject;
    }

    async UniTask OpenBlock(Vector3Int origin, float faceCenterOffsetX, string shownTestId)
    {
        // F は射程2mなので南面の1m手前に着地し、Alt のカーソル照準で南面を狙って開き、本文の要素 shownTestId が出るまで待つ（cleanroom-room-usability と同じ手順）
        // F reaches 2 m, so land 1 m south of the south face, open it by aiming at the face with the Alt cursor and wait for the body element shownTestId (same as cleanroom-room-usability)
        p.WarpPlayer(new Vector3(origin.x + faceCenterOffsetX, 32.5f, origin.z - 1f));
        await p.Until(() => Mathf.Abs(p.PlayerPosition.y - 32f) < 0.05f, 5f, "地面(y=32.0)に着地した");
        SemanticInput.KeyDown(Key.LeftAlt);
        await p.AimAt(new Vector3(origin.x + faceCenterOffsetX, 33f, origin.z));
        await p.PressInteract();
        await p.WaitUiState(UIStateEnum.SubInventory, 10f);
        SemanticInput.KeyUp(Key.LeftAlt);
        await p.UntilUiElement(shownTestId, 15f);
    }

    async UniTask CloseUi() { await p.ClickUi("block-inventory-close"); await p.WaitUiState(UIStateEnum.GameScreen, 10f); }

    #endregion
});
