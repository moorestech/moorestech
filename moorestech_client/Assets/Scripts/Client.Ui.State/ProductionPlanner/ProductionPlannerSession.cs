using System;
using Client.Game.InGame.ProductionPlan.Model;
using UniRx;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// セッション中だけ保つ生産計画画面の選択（セーブもサーバーも持たない）
    /// Planner selections kept only for the session (neither the save nor the server holds them)
    /// </summary>
    public sealed class ProductionPlannerSession
    {
        private readonly Subject<Unit> _onChanged = new();
        private bool _hasPlan;
        private Guid _planGuid;
        private bool _hasProcess;
        private MaterialKey _process;

        public ProductionPlannerTab Tab { get; private set; } = ProductionPlannerTab.Graph;
        public bool ShowPower { get; private set; }
        public IObservable<Unit> OnChanged => _onChanged;

        public void SelectPlan(Guid planGuid)
        {
            // 計画を替えたら押していた工程は外す
            // Switching plans clears the selected process
            _hasPlan = true;
            _planGuid = planGuid;
            _hasProcess = false;
            _onChanged.OnNext(Unit.Default);
        }

        public bool TryGetSelectedPlanGuid(out Guid planGuid)
        {
            planGuid = _planGuid;
            return _hasPlan;
        }

        public void SelectTab(ProductionPlannerTab tab)
        {
            Tab = tab;
            _onChanged.OnNext(Unit.Default);
        }

        public void SelectProcess(MaterialKey material)
        {
            _hasProcess = true;
            _process = material;
            _onChanged.OnNext(Unit.Default);
        }

        public void ClearProcessSelection()
        {
            _hasProcess = false;
            _onChanged.OnNext(Unit.Default);
        }

        public bool TryGetSelectedProcess(out MaterialKey material)
        {
            material = _process;
            return _hasProcess;
        }

        public void SetShowPower(bool showPower)
        {
            ShowPower = showPower;
            _onChanged.OnNext(Unit.Default);
        }
    }
}
