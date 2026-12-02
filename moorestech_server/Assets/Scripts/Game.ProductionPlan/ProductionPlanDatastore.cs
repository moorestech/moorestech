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

        public ProductionPlanEditResult Upsert(ProductionPlanJsonObject plan)
        {
            // 形の悪い計画と件数超過は拒否し、理由をログに残す
            // Reject malformed plans and overflow, logging the reason
            if (!ProductionPlanValidator.TryValidate(plan, out var reason)) return Reject(ProductionPlanEditResult.Invalid, reason);
            var index = _plans.FindIndex(p => p.PlanGuid == plan.PlanGuid);
            if (index < 0 && ProductionPlanValidator.MaxPlans <= _plans.Count) return Reject(ProductionPlanEditResult.TooManyPlans, $"the world already has {_plans.Count} plans");

            if (index < 0) _plans.Add(plan);
            else _plans[index] = plan;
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
