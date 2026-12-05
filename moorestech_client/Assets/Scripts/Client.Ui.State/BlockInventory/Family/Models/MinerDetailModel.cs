using Client.Ui.State.BlockDetail;
using Client.Ui.State.BlockInventory.Common;
using Client.Ui.State.BlockInventory.Gear;
using Client.Ui.State.Diagnostics;
using Game.Block.Interface.State;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using UnityEngine;
using VContainer.Unity;

namespace Client.Ui.State.BlockInventory.Family.Models
{
    /// <summary>
    /// 追跡ブロックの状態詳細から採掘機の詳細を組んで配る
    /// Builds and publishes the miner detail from the tracked block's state details
    /// </summary>
    public sealed class MinerDetailModel : IMinerDetailModel, IInitializable
    {
        private readonly OpenBlockDetailTracker _tracker;
        private readonly IGearReplicaReader _gearReplica;
        private readonly AnomalyReportGate _gearAnomalyGate = new("[MinerDetailModel] ", "; treated as electric", LogType.Error);
        private readonly ReactiveProperty<SectionContent<MinerDetail>> _current = new(SectionContent<MinerDetail>.Absent);

        // 直前に組んだときに追跡ブロックが歯車の複製に居たか。置いた直後は複製に居ないので、入った回に歯車駆動で組み直す
        // Whether the tracked block was in the gear replica at the last build; a just-placed block is absent, so rebuild as gear-driven once it enters
        private bool _builtWithGearPresent;

        public IReadOnlyReactiveProperty<SectionContent<MinerDetail>> Current => _current;

        public MinerDetailModel(OpenBlockDetailTracker tracker, IGearReplicaReader gearReplica)
        {
            _tracker = tracker;
            _gearReplica = gearReplica;
        }

        public void Initialize()
        {
            _tracker.OnTrackedBlockChanged.Subscribe(_ => Rebuild());
            _tracker.OnTrackedBlockStateChanged.Subscribe(_ => Rebuild());
            // 歯車の複製は毎tick進む。追跡ブロックが複製に居るかが変わった回だけ組み直す
            // The gear replica advances every tick; rebuild only when whether the tracked block is in it changed
            _gearReplica.OnReplicaChanged.Where(_ => IsTrackedBlockInGearReplica() != _builtWithGearPresent).Subscribe(_ => Rebuild());
            Rebuild();
        }

        private bool IsTrackedBlockInGearReplica()
        {
            var block = _tracker.TrackedBlock;
            return block != null && _gearReplica.TryReadGear(block.BlockInstanceId, out _);
        }

        private void Rebuild()
        {
            _builtWithGearPresent = IsTrackedBlockInGearReplica();
            var block = _tracker.TrackedBlock;
            // silent-ok: 追跡ブロックが無いとき区画は無い（閉と同じ） / 追跡替えの購読で直ちに組み直す
            if (block == null)
            {
                _gearAnomalyGate.Observe(null);
                _current.Value = SectionContent<MinerDetail>.Absent;
                return;
            }

            // 3 つが揃うときだけ出す
            // Show only when the miner detail, common and IMinerParam are all present, as the Web host guard
            var miner = block.GetStateDetail<CommonMinerBlockStateDetail>(CommonMinerBlockStateDetail.BlockStateDetailKey);
            var common = block.GetStateDetail<CommonMachineBlockStateDetail>(CommonMachineBlockStateDetail.BlockStateDetailKey);
            var param = block.BlockMasterElement.BlockParam;
            // silent-ok: 採掘機でない・状態詳細が揃う前は区画が無い（Web ホストと同じ） / 状態詳細の更新で組み直す
            if (miner == null || common == null || param is not IMinerParam minerParam)
            {
                _gearAnomalyGate.Observe(null);
                _current.Value = SectionContent<MinerDetail>.Absent;
                return;
            }
            // 歯車の異常は同じ間 1 回だけ出す
            // Report gear anomaly once while it persists
            var gear = GearDriveConversion.Read(block, param, _gearReplica);
            _gearAnomalyGate.Observe(gear.TryGetAnomaly(out var anomalyText) ? anomalyText : null);
            _current.Value = SectionContent<MinerDetail>.Present(FamilyDetailConversion.Miner(miner, common, minerParam, gear.IsGearDriven));
        }
    }
}
