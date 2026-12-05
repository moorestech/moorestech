using Client.Game.InGame.BeltTransport;
using Client.Ui.State.BlockDetail;
using Client.Ui.State.BlockInventory.Gear;
using Client.Ui.State.BlockInventory.Panel;
using Client.Ui.State.BlockInventory.Special.Cargo;
using Client.Ui.State.BlockInventory.Special.Details;
using Client.Ui.State.Diagnostics;
using Client.Ui.State.BlockInventory.Special.Source;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using UnityEngine;
using VContainer.Unity;

namespace Client.Ui.State.BlockInventory.Special
{
    /// <summary>
    /// パネル・追跡ブロック・状態・集約・ベルトの窓の進みのたびに同期で詳細を組み直す（間引かない [A-57]。Web BlockInventoryTopic の再発行と同じ契機）
    /// Rebuilds the details synchronously on every panel, tracked block, state, aggregate and belt-window change (no thinning [A-57]; same triggers as Web BlockInventoryTopic)
    /// </summary>
    public sealed class SpecialBlockDetailModel : ISpecialBlockDetailModel, IInitializable
    {
        private readonly IBlockInventoryPanelSource _panels;
        private readonly OpenBlockDetailTracker _tracker;
        private readonly BlockNetworkInfoCache _networkCache;
        private readonly BeltTransportClientCache _beltCache;
        private readonly IUnlockedOrbitalCargoSource _cargoSource;
        private readonly IGearReplicaReader _gearReplica;
        private readonly ReactiveProperty<SpecialBlockDetailViewModel> _current = new(SpecialBlockDetailViewModel.Empty);
        private readonly AnomalyReportGate _mismatchGate = new("[SpecialBlockDetailModel] ", "", LogType.Warning);
        private readonly AnomalyReportGate _gearAnomalyGate = new("[SpecialBlockDetailModel] ", "; gear rows are omitted", LogType.Error);

        // 直前に表示へ出した歯車の値。複製は毎tick進むので、開いているブロックの値が動いた回だけ組み直す
        // The gear values last shown; the replica advances every tick, so rebuild only when the open block's values moved
        private bool _shownIsGear;
        private GearRotationReading _shownGear;
        private GearNetworkInfo _shownGearNetwork;

        public IReadOnlyReactiveProperty<SpecialBlockDetailViewModel> Current => _current;

        public SpecialBlockDetailModel(IBlockInventoryPanelSource panels, OpenBlockDetailTracker tracker, BlockNetworkInfoCache networkCache, BeltTransportClientCache beltCache, IUnlockedOrbitalCargoSource cargoSource, IGearReplicaReader gearReplica)
        {
            _panels = panels;
            _tracker = tracker;
            _networkCache = networkCache;
            _beltCache = beltCache;
            _cargoSource = cargoSource;
            _gearReplica = gearReplica;
        }

        public void Initialize()
        {
            // 変化を起こす源を購読し、そのたびに組み直す
            // Subscribe to every source of change and rebuild each time
            _panels.Current.Subscribe(_ => Rebuild());
            _tracker.OnTrackedBlockChanged.Subscribe(_ => Rebuild());
            _tracker.OnTrackedBlockStateChanged.Subscribe(_ => Rebuild());
            _networkCache.OnUpdated.Subscribe(_ => Rebuild());
            // 歯車の複製は毎tick進む。開いているブロックの歯車の値が動いた回だけ組み直す
            // The gear replica advances every tick; rebuild only when the open block's gear values moved
            _gearReplica.OnReplicaChanged.Where(_ => HasShownGearMoved()).Subscribe(_ => Rebuild());
            _beltCache.ExitStatistics.OnWindowAdvanced.Where(_ => _tracker.TrackedBlock?.BlockMasterElement.BlockParam is IBeltSpeedParam).Subscribe(_ => Rebuild());
            // 積荷の解放で発射台・拠点の一覧が変わる
            // Cargo unlocks change the launch pad and elevator base lists
            _cargoSource.UnlockedPayloadItemIds.Subscribe(_ => Rebuild());
            Rebuild();

            #region Internal

            void Rebuild()
            {
                // 開いたブロックの識別は alpha のパネル、中身は追跡ブロック。インスタンスが一致する間だけ読む（D-26）
                // Identity comes from alpha's panel and contents from the tracked block; read only while the instances match (D-26)
                var block = _tracker.TrackedBlock;
                var open = _panels.Current.Value as OpenBlockInventoryPanel;
                var opened = open is { Error: BlockInventoryPanelError.None } && block != null;
                var matches = opened && block.BlockInstanceId.Equals(open.BlockInstanceId);
                // 開いたパネルと追跡ブロックの食い違いは、組み合わせが変わったときだけ警告する（集約の更新ごとに出さない）
                // Warn only when the panel/tracked mismatch pair changes, not on every aggregate update
                _mismatchGate.Observe(opened && !matches ? $"panel {open.BlockInstanceId} != tracked {block.BlockInstanceId}" : null);
                if (!matches)
                {
                    // silent-ok: 閉じている間・開閉と差し替えの途中（どちらかが null・エラー）は空にする（区画は出ず本文は取得待ち） / 両方そろって食い違う場合は _mismatchGate が警告ログに出す
                    _gearAnomalyGate.Observe(null);
                    _shownIsGear = false;
                    _current.Value = SpecialBlockDetailViewModel.Empty;
                    return;
                }
                _current.Value = SpecialBlockDetailReader.Read(block, _networkCache, _beltCache, _cargoSource.UnlockedPayloadItemIds.Value, _gearReplica, open.Components.Body, open.BlockScreen, out var gearAnomaly);
                ReadShownGear(block.BlockInstanceId, out _shownIsGear, out _shownGear, out _shownGearNetwork);
                // 歯車のマスタの食い違いは、同じ間は 1 回だけ出す（状態更新のたびに組み直すので連打しない）
                // Report the gear master mismatch once while it persists (rebuilt on every state update, so no spam)
                _gearAnomalyGate.Observe(gearAnomaly);
            }

            bool HasShownGearMoved()
            {
                // silent-ok: 追跡ブロックが無い間は歯車の行も無い / 追跡替えの購読が組み直す
                var tracked = _tracker.TrackedBlock;
                if (tracked == null) return false;
                ReadShownGear(tracked.BlockInstanceId, out var isGear, out var gear, out var network);
                return isGear != _shownIsGear
                       || gear.CurrentRpm != _shownGear.CurrentRpm || gear.CurrentTorque != _shownGear.CurrentTorque || gear.IsClockwise != _shownGear.IsClockwise || gear.Role != _shownGear.Role
                       || network.TotalRequiredGearPower != _shownGearNetwork.TotalRequiredGearPower || network.TotalGenerateGearPower != _shownGearNetwork.TotalGenerateGearPower || network.StopReason != _shownGearNetwork.StopReason;
            }

            void ReadShownGear(BlockInstanceId blockInstanceId, out bool isGear, out GearRotationReading gear, out GearNetworkInfo network)
            {
                isGear = _gearReplica.TryReadGear(blockInstanceId, out gear);
                _gearReplica.TryReadNetwork(blockInstanceId, out network);
            }

            #endregion
        }
    }
}
