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
        private System.Threading.CancellationTokenSource _screenLifetime;
        public System.Threading.CancellationToken ScreenLifetime => _screenLifetime?.Token ?? new System.Threading.CancellationToken(true);
        public int SelectionVersion { get; private set; }

        internal void SetShown(bool shown)
        {
            _screenLifetime?.Cancel();
            _screenLifetime?.Dispose();
            _screenLifetime = shown ? new System.Threading.CancellationTokenSource() : null;
        }

        private bool _hasPlan;
        private Guid _planGuid;
        private bool _hasProcess;
        private MaterialKey _process;

        internal ProductionPlannerTab Tab { get; private set; } = ProductionPlannerTab.Graph;
        internal bool ShowPower { get; private set; }
        internal IObservable<Unit> OnChanged => _onChanged;

        public void SelectPlan(Guid planGuid)
        {
            // 計画を替えたら押していた工程は外す
            // Switching plans clears the selected process
            SelectionVersion++;
            ResolvePlan(planGuid);
            _onChanged.OnNext(Unit.Default);
        }

        internal void ResolvePlan(Guid planGuid)
        {
            if (_hasPlan && _planGuid == planGuid) return; // silent-ok: 同じ計画の再描画 / 工程選択を保持する
            _hasPlan = true;
            _planGuid = planGuid;
            _hasProcess = false;
        }

        public bool TryGetSelectedPlanGuid(out Guid planGuid)
        {
            planGuid = _planGuid;
            return _hasPlan;
        }

        internal void SelectTab(ProductionPlannerTab tab)
        {
            Tab = tab;
            _onChanged.OnNext(Unit.Default);
        }

        internal void SelectProcess(MaterialKey material)
        {
            _hasProcess = true;
            _process = material;
            _onChanged.OnNext(Unit.Default);
        }

        public bool TryGetSelectedProcess(out MaterialKey material)
        {
            material = _process;
            return _hasProcess;
        }

        internal void SetShowPower(bool showPower)
        {
            ShowPower = showPower;
            _onChanged.OnNext(Unit.Default);
        }
    }
}
