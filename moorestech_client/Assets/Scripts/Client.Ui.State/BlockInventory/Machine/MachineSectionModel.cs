using Client.Game.InGame.Block;
using Client.Ui.State.BlockDetail;
using Client.Ui.State.BlockInventory.Common;
using Client.Ui.State.BlockInventory.Fluid;
using Client.Ui.State.BlockInventory.Gear;
using Client.Ui.State.BlockInventory.Machine.Detail;
using Client.Ui.State.BlockInventory.Panel;
using Client.Ui.State.Diagnostics;
using Client.Ui.State.Recipe.Source;
using Game.Block.Interface.MachineUpgrade;
using Game.Block.Interface.State;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using UnityEngine;
using VContainer.Unity;

namespace Client.Ui.State.BlockInventory.Machine
{
    /// <summary>
    /// 追跡・枠・解放レシピ・上限の変化で配り直す
    /// Re-publishes on tracking, slots, recipes and limit changes
    /// </summary>
    public sealed class MachineSectionModel : IMachineSectionModel, IInitializable
    {
        private readonly OpenBlockDetailTracker _tracker;
        private readonly IBlockInventoryPanelSource _panelSource;
        private readonly UnlockedMachineRecipeSource _recipeSource;
        private readonly IModuleSlotStackLimitLookup _stackLimit;
        private readonly IFluidReplicaReader _fluidReplica;
        private readonly IGearReplicaReader _gearReplica;
        private readonly ReactiveProperty<SectionContent<MachineSectionViewModel>> _current = new(SectionContent<MachineSectionViewModel>.Absent);
        private readonly AnomalyReportGate _gearAnomalyGate = new("[MachineSectionModel] ", "; treated as electric", LogType.Error);
        private MachineRecipeCatalog _catalog = MachineRecipeCatalog.Empty;

        // 直前に組んだときに追跡ブロックが歯車の複製に居たか。置いた直後は複製に居ないので、入った回に歯車駆動で組み直す
        // Whether the tracked block was in the gear replica at the last build; a just-placed block is absent, so rebuild as gear-driven once it enters
        private bool _builtWithGearPresent;

        public IReadOnlyReactiveProperty<SectionContent<MachineSectionViewModel>> Current => _current;

        public MachineSectionModel(OpenBlockDetailTracker tracker, IBlockInventoryPanelSource panelSource, UnlockedMachineRecipeSource recipeSource, IModuleSlotStackLimitLookup stackLimit, IFluidReplicaReader fluidReplica, IGearReplicaReader gearReplica)
        {
            _tracker = tracker;
            _panelSource = panelSource;
            _recipeSource = recipeSource;
            _stackLimit = stackLimit;
            _fluidReplica = fluidReplica;
            _gearReplica = gearReplica;
        }

        public void Initialize()
        {
            // レシピの要約と辞書はレシピ源が変わったときだけ組む（加工中の毎 tick の状態更新では組まない。D-39）
            // Build the recipe summaries and lookup only when the recipe source changes (never on per-tick state updates; D-39)
            _recipeSource.Current.Subscribe(recipes =>
            {
                _catalog = MachineRecipeCatalog.Build(recipes);
                Rebuild();
            });

            // パネルは alpha の Model が追跡替え・追跡の状態変化でも組み直すので、パネル・レシピ源・上限で組み直す
            // The panel is rebuilt by alpha's Model on tracking and state changes, so rebuild on panel, recipe source and limit
            _panelSource.Current.Subscribe(_ => Rebuild());
            _stackLimit.OnStackLimitChanged.Subscribe(_ => Rebuild());
            // 歯車の複製は毎tick進む。追跡ブロックが複製に居るかが変わった回だけ組み直す
            // The gear replica advances every tick; rebuild only when whether the tracked block is in it changed
            _gearReplica.OnReplicaChanged.Where(_ => IsTrackedBlockInGearReplica() != _builtWithGearPresent).Subscribe(_ => Rebuild());
        }

        private bool IsTrackedBlockInGearReplica()
        {
            var block = _tracker.TrackedBlock;
            return block != null && _gearReplica.TryReadGear(block.BlockInstanceId, out _);
        }

        private void Rebuild()
        {
            _builtWithGearPresent = IsTrackedBlockInGearReplica();
            _current.Value = Read();

            #region Internal

            SectionContent<MachineSectionViewModel> Read()
            {
                // silent-ok: 閉・列車・取得失敗のパネルに機械の区画は無い（alpha の外殻が本文を作らない） / 並べ比べと録画
                if (_panelSource.Current.Value is not OpenBlockInventoryPanel panel || !panel.IsOpenWithoutError) return AbsentWithoutGear();
                // silent-ok: 追跡ブロックが未解決の間は区画を出さない（閉と同じ見え方） / 追跡替えでパネルが組み直され直ちに再計算
                var block = _tracker.TrackedBlock;
                if (block == null) return AbsentWithoutGear();
                // silent-ok: 追跡替え直後はパネルが前のブロックのまま届くことがある（パネルの ID と詳細を混ぜない） / パネルの組み直しで直ちに再計算
                if (!panel.BlockInstanceId.Equals(block.BlockInstanceId)) return AbsentWithoutGear();
                // 旗は TryReadMachine が戻す。歯車を読んだ後の失敗で戻すと、同じ異常が更新ごとに出るため
                // TryReadMachine owns the flag; clearing it on a failure after the gear read would re-report the same anomaly on every update
                if (!TryReadMachine(block, out var detail)) return SectionContent<MachineSectionViewModel>.Absent;
                var fluids = BlockFluidSlotReading.Read(block, _fluidReplica).Slots;
                return SectionContent<MachineSectionViewModel>.Present(MachineSectionViewModelBuilder.Build(panel, detail, panel.ItemSlots, fluids, _catalog, _stackLimit.CurrentStackLimit));
            }

            SectionContent<MachineSectionViewModel> AbsentWithoutGear()
            {
                // 区画が無い間は旗を戻し再出力に備える
                // Clear flag while absent so recovery reports again
                _gearAnomalyGate.Observe(null);
                return SectionContent<MachineSectionViewModel>.Absent;
            }

            bool TryReadMachine(BlockGameObject block, out MachineDetail detail)
            {
                detail = null;
                var common = block.GetStateDetail<CommonMachineBlockStateDetail>(CommonMachineBlockStateDetail.BlockStateDetailKey);
                var machine = block.GetStateDetail<MachineBlockStateDetail>(MachineBlockStateDetail.BlockStateDetailKey);
                // silent-ok: 2 つの状態詳細と機械の param が揃うブロックだけが機械（Web ホストと同じ判定） / 区画が出ないことを並べ比べで見る
                if (common == null || machine == null || block.BlockMasterElement.BlockParam is not IMachineParam param)
                {
                    _gearAnomalyGate.Observe(null);
                    return false;
                }
                // 歯車の異常は同じ間 1 回だけ出す
                // Report gear anomaly once while it persists
                var gear = GearDriveConversion.Read(block, param, _gearReplica);
                _gearAnomalyGate.Observe(gear.TryGetAnomaly(out var anomalyText) ? anomalyText : null);
                return MachineDetailConversion.TryBuild(common, machine, param, gear.IsGearDriven, out detail);
            }

            #endregion
        }
    }
}
