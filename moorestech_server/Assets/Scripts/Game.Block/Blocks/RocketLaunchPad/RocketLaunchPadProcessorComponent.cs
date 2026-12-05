using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory;
using Game.Context;
using Game.Block.Interface;
using Core.Item.Interface;
using Core.Master;
using Game.Block.Blocks.Connector;
using Game.Block.Blocks.OrbitalCargo;
using Game.Block.Blocks.RocketLaunchPad.Save;
using Game.Block.Blocks.RocketLaunchPad.Stage;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using Game.Orbit;
using Game.SpaceElevator;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using UnityEngine;
using static Game.Block.Interface.BlockException;

namespace Game.Block.Blocks.RocketLaunchPad
{
    /// <summary>
    ///     - 進行へtick・合図・初発射を委譲
    ///     - 状態通知・セーブを担当
    ///     - 撤去時に積荷を返却
    ///     - Route ticks, commands and first-launch notifications to the sequence
    ///     - Publish and save state
    ///     - Refund cargo on removal
    /// </summary>
    public class RocketLaunchPadProcessorComponent : IRocketLaunchPadComponent, IUpdatableBlockComponent, IBlockStateObservable, IBlockSaveState, IGetRefundItemsInfo
    {
        private RocketLaunchPadPhase Phase => _sequence.Stage.Phase;
        private RocketLaunchPadWaitReason WaitReason => _sequence.WaitReason;
        public float RequestPower => _sequence.RequestPower;
        public IObservable<Unit> OnChangeBlockState => _changeState;
        public string SaveKey { get; } = typeof(RocketLaunchPadProcessorComponent).FullName;
        public bool IsDestroy { get; private set; }

        private readonly Subject<Unit> _changeState = new();
        private readonly RocketLaunchPadSlotLayout _layout;
        private readonly OpenableInventoryItemDataStoreService _slots;
        private readonly RocketLaunchPadCargoLoader _cargoLoader;
        private readonly RocketLaunchPadOutputSlots _outputSlots;
        private readonly RocketLaunchPadLaunchSequence _sequence;
        private readonly CompositeDisposable _subscriptions;
        private readonly IOrbitalCargoSelectionReader _cargoSelection;
        private float _suppliedPower;

        public RocketLaunchPadProcessorComponent(RocketLaunchPadBlockParam param, RocketLaunchPadSlotLayout layout, OpenableInventoryItemDataStoreService slots, IBlockInventoryInserter beltOutput, IOrbitalArrivalService arrivalService, RocketLaunchHistory launchHistory, SpaceElevatorCablePool cablePool, IObservable<Unit> inventoryChanges, IOrbitalCargoSelectionReader cargoSelection, CompositeDisposable subscriptions)
        {
            _subscriptions = subscriptions;
            _cargoSelection = cargoSelection;
            _layout = layout;
            _slots = slots;
            _outputSlots = new RocketLaunchPadOutputSlots(layout, slots, beltOutput, cablePool, arrivalService);
            _cargoLoader = new RocketLaunchPadCargoLoader(layout, slots, _outputSlots, cargoSelection);
            _sequence = new RocketLaunchPadLaunchSequence(param, _cargoLoader, _outputSlots, launchHistory);

            // ワールドの初打ち上げで発射の合図待ちを解く。建造の合図待ちと打ち上げそのものは各台の次の Update が行う
            // On the world's first launch release the launch command wait; each pad's next update handles the build wait and the launch
            launchHistory.OnFirstLaunch.Subscribe(_ => OnWorldFirstLaunch()).AddTo(_subscriptions);
            // 在庫と上限の変化だけで待機条件を無効化する
            // Invalidate waiting conditions only when inventory or stack limits change
            inventoryChanges.Subscribe(_ => _sequence.InvalidateWait()).AddTo(_subscriptions);
            cablePool.OnAmountChanged.Subscribe(_ => _sequence.InvalidateWait()).AddTo(_subscriptions);
            ServerContext.GetService<IItemStackLevelLookup>().OnStackLevelUnlocked.Subscribe(_ => _sequence.InvalidateWait()).AddTo(_subscriptions);
            // 選び直しは待ち理由が同じでも状態の選択欄を変えるため、待機を解いてすぐ配信する
            // A reselection changes the published selection even with the same wait reason, so invalidate and publish at once
            cargoSelection.OnChanged.Subscribe(_ => { _sequence.InvalidateWait(); _changeState.OnNext(Unit.Default); }).AddTo(_subscriptions);

            #region Internal

            void OnWorldFirstLaunch()
            {
                var previousPhase = Phase;
                _sequence.ReleaseLaunchCommandWait();
                if (previousPhase != Phase) _changeState.OnNext(Unit.Default);
            }

            #endregion
        }

        public RocketLaunchPadProcessorComponent(Dictionary<string, object> componentStates, RocketLaunchPadBlockParam param, RocketLaunchPadSlotLayout layout, OpenableInventoryItemDataStoreService slots, IBlockInventoryInserter beltOutput, IOrbitalArrivalService arrivalService, RocketLaunchHistory launchHistory, SpaceElevatorCablePool cablePool, IObservable<Unit> inventoryChanges, IOrbitalCargoSelectionReader cargoSelection, CompositeDisposable subscriptions)
            : this(param, layout, slots, beltOutput, arrivalService, launchHistory, cablePool, inventoryChanges, cargoSelection, subscriptions)
        {
            // 実在品を保全してから段階を復元
            // Restore the stage only after verifying that all existing items can be retained
            var saveData = BlockComponentStateReader.Read<RocketLaunchPadSaveJsonObject>(componentStates, SaveKey);
            RocketLaunchPadSaveConverter.RestoreSlots(saveData, _layout, _slots);
            _sequence.SetStage(RocketLaunchPadStageRestorer.RestoreStage(saveData, _layout, _slots));

            // 初打ち上げ済みのワールドで発射の合図待ちのまま保存された台は、通知を受けた台と同じく打ち上げ待ちへ移す（履歴はブロックより先にロードされる）
            // Pads saved awaiting the launch command in an already-launched world move to ready-to-launch like notified pads (history loads before blocks)
            if (launchHistory.HasLaunchedOnce) _sequence.ReleaseLaunchCommandWait();
        }

        public void SupplyPower(float power)
        {
            // 複数の電力網から供給され得るため加算し、次のUpdateで使い切る
            // Accumulate since several networks may supply this pad, then consume it on the next update
            _suppliedPower += power;
        }

        public void Update()
        {
            CheckDestroy(this);
            var previousPhase = Phase;
            var previousReason = WaitReason;
            var tickPower = _suppliedPower;
            _suppliedPower = 0f;

            // 出力口の中身を接続先へ流してから段階を進める（機械の出力と同じ順）
            // Push output contents onward before advancing the stage (same order as machine outputs)
            _outputSlots.PushToConnected();
            _sequence.Advance(tickPower);

            // 段階か待ち理由が変わったとき、残り時間が進む間は毎tick状態を流す。上昇後の到着待ち（残り0）は進捗が動かないので流さない（昇降機の IsAscending と同じ）
            // Publish on a phase or reason change, and every tick while time remains; the post-ascent arrival wait (zero remaining) does not move, so skip it (as the climber's IsAscending)
            var isProgressing = _sequence.Stage is IProgressingStage progressing && 0 < progressing.RemainingTicks;
            if (previousPhase != Phase || previousReason != WaitReason || isProgressing) _changeState.OnNext(Unit.Default);
        }

        public RocketLaunchPadCommandResult RequestBuild()
        {
            CheckDestroy(this);
            return PublishCommandResult(_sequence.RequestBuild());
        }

        public RocketLaunchPadCommandResult RequestLaunch()
        {
            CheckDestroy(this);
            return PublishCommandResult(_sequence.RequestLaunch());
        }

        public BlockStateDetail[] GetBlockStateDetails()
        {
            CheckDestroy(this);
            // 選択は次の便から、積んだ積荷は建造中〜軌道到着までの今の便の値（ADR 0106 4）
            // The selection applies from the next flight; the loaded payload is the current flight's from building until orbital arrival (ADR 0106 4)
            var selected = _cargoSelection.Current.ToNullablePayloadItemId();
            var cargoOnBoard = _sequence.Stage.CargoOnBoard();
            var loaded = cargoOnBoard.IsLoaded ? cargoOnBoard.Payload.Id : (ItemId?)null;
            return new[] { RocketLaunchPadStateDetail.CreateState(Phase, WaitReason, _sequence.CalculateProgress(), selected, loaded) };
        }

        public IReadOnlyList<IItemStack> GetRefundItems()
        {
            // 打ち上げ前は積荷と資材、上昇中は軌道に届いていない積荷だけを返す。出力口の成果は開けるスロットとして撤去処理が返す
            // Before launch refund payload and materials, during ascent only the not-yet-arrived payload; output slot contents are refunded by removal as openable slots
            return _sequence.Stage.CargoOnBoard().AllItems().ToList();
        }

        public object GetSaveState()
        {
            CheckDestroy(this);
            return RocketLaunchPadSaveConverter.Capture(_sequence.Stage, _layout, _slots);
        }

        public void Destroy()
        {
            IsDestroy = true;
            _subscriptions.Dispose();
        }

        private RocketLaunchPadCommandResult PublishCommandResult(RocketLaunchPadCommandResult result)
        {
            // 受け付けた合図は段階を変えるので状態を流し、拒否は理由を開発者向けに残す
            // Accepted commands change the stage so publish it; rejections leave their reason for developers
            if (result == RocketLaunchPadCommandResult.Accepted) _changeState.OnNext(Unit.Default);
            else Debug.LogWarning($"ロケット発射台への操作を拒否しました 理由:{result} 段階:{Phase} 待ち理由:{WaitReason}");
            return result;
        }
    }
}
