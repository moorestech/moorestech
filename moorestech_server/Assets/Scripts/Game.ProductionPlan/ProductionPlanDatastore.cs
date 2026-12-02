using System;
using System.Collections.Generic;
using UniRx;
using UnityEngine;

namespace Game.ProductionPlan
{
    /// <summary>
    /// ワールドで共有する生産計画の一覧。セーブの節 productionPlans の持ち主
    /// World-shared list of production plans; owner of the save section productionPlans
    /// </summary>
    public sealed class ProductionPlanDatastore : IProductionPlanLookup, IProductionPlanMutation
    {
        private readonly List<ProductionPlanJsonObject> _plans = new();
        private readonly Subject<Unit> _onPlansChanged = new();

        public IReadOnlyList<ProductionPlanJsonObject> Plans => _plans;
        public IObservable<Unit> OnPlansChanged => _onPlansChanged;

        public ProductionPlanEditResult Create(ProductionPlanJsonObject plan)
        {
            if (!ProductionPlanValidator.TryValidate(plan, out var reason)) return Reject(ProductionPlanEditResult.Invalid, reason);
            if (_plans.Exists(p => p.PlanGuid == plan.PlanGuid)) return Reject(ProductionPlanEditResult.Invalid, $"plan {plan.PlanGuid} already exists");
            if (ProductionPlanValidator.MaxPlans <= _plans.Count) return Reject(ProductionPlanEditResult.TooManyPlans, $"the world already has {_plans.Count} plans");

            _plans.Add(plan);
            _onPlansChanged.OnNext(Unit.Default);
            return ProductionPlanEditResult.Success;
        }

        public ProductionPlanEditResult Update(ProductionPlanJsonObject plan)
        {
            // 他のプレイヤーが削除した計画を、遅れて届いた編集で復活させない
            // A late edit must not recreate a plan deleted by another player
            if (!ProductionPlanValidator.TryValidate(plan, out var reason)) return Reject(ProductionPlanEditResult.Invalid, reason);
            var index = _plans.FindIndex(p => p.PlanGuid == plan.PlanGuid);
            if (index < 0) return Reject(ProductionPlanEditResult.NotFound, $"plan {plan.PlanGuid} does not exist");

            _plans[index] = plan;
            _onPlansChanged.OnNext(Unit.Default);
            return ProductionPlanEditResult.Success;
        }

        public ProductionPlanEditResult Delete(Guid planGuid)
        {
            var index = _plans.FindIndex(p => p.PlanGuid == planGuid);
            if (index < 0) return Reject(ProductionPlanEditResult.NotFound, $"plan {planGuid} does not exist");
            _plans.RemoveAt(index);
            _onPlansChanged.OnNext(Unit.Default);
            return ProductionPlanEditResult.Success;
        }

        public List<ProductionPlanJsonObject> GetSaveJsonObject()
        {
            // 計画は編集のたびに丸ごと差し替わるので、リストの写しで保存像になる
            // Plans are replaced wholesale on edit, so a list copy is a stable save image
            return new List<ProductionPlanJsonObject>(_plans);
        }

        public void LoadPlans(List<ProductionPlanJsonObject> plans)
        {
            // 手編集で壊れた計画だけを捨て、残りは読む
            // Drop only plans broken by hand edits and keep the rest
            _plans.Clear();
            foreach (var plan in plans)
            {
                if (!ProductionPlanValidator.TryValidate(plan, out var reason))
                {
                    Debug.LogWarning($"[ProductionPlanDatastore] saved plan skipped: {reason}");
                    continue;
                }
                if (_plans.Exists(p => p.PlanGuid == plan.PlanGuid))
                {
                    Debug.LogWarning($"[ProductionPlanDatastore] saved plan skipped: duplicated planGuid {plan.PlanGuidStr}");
                    continue;
                }
                if (ProductionPlanValidator.MaxPlans <= _plans.Count)
                {
                    Debug.LogWarning($"[ProductionPlanDatastore] saved plan {plan.PlanGuid} skipped: the world already has {_plans.Count} plans");
                    continue;
                }
                _plans.Add(plan);
            }
        }

        private static ProductionPlanEditResult Reject(ProductionPlanEditResult result, string reason)
        {
            Debug.LogWarning($"[ProductionPlanDatastore] edit rejected ({result}): {reason}");
            return result;
        }
    }
}
