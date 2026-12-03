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

        public IReadOnlyList<ProductionPlanJsonObject> Plans => _plans.ConvertAll(plan => plan.Copy());
        public IObservable<Unit> OnPlansChanged => _onPlansChanged;

        public ProductionPlanEditResult Create(ProductionPlanJsonObject plan)
        {
            var result = ProductionPlanValidator.Validate(plan, out var reason);
            if (result != ProductionPlanEditResult.Success) return Reject(result, reason);
            if (_plans.Exists(p => p.PlanGuid == plan.PlanGuid)) return Reject(ProductionPlanEditResult.AlreadyExists, $"plan {plan.PlanGuid} already exists");
            if (ProductionPlanValidator.MaxPlans <= _plans.Count) return Reject(ProductionPlanEditResult.TooManyPlans, $"the world already has {_plans.Count} plans");

            _plans.Add(CopyWithActiveChoices(plan));
            _onPlansChanged.OnNext(Unit.Default);
            return ProductionPlanEditResult.Success;
        }

        public ProductionPlanEditResult Update(ProductionPlanJsonObject plan)
        {
            // 他のプレイヤーが削除した計画を、遅れて届いた編集で復活させない
            // A late edit must not recreate a plan deleted by another player
            var result = ProductionPlanValidator.Validate(plan, out var reason);
            if (result != ProductionPlanEditResult.Success) return Reject(result, reason);
            var index = _plans.FindIndex(p => p.PlanGuid == plan.PlanGuid);
            if (index < 0) return Reject(ProductionPlanEditResult.NotFound, $"plan {plan.PlanGuid} does not exist");

            _plans[index] = CopyWithActiveChoices(plan);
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

        public IReadOnlyList<string> LoadPlans(List<ProductionPlanJsonObject> plans, IReadOnlyDictionary<int, string> decodingErrors)
        {
            // 入力順のまま採用し、除外理由をセーブの元の位置に結びつける
            // Accept plans in input order and retain the original save path for every rejection
            _plans.Clear();
            var skipped = new List<string>();
            for (var index = 0; index < plans.Count; index++)
            {
                var plan = plans[index];
                if (!decodingErrors.TryGetValue(index, out var reason)) reason = Rejection(plan);
                if (reason == null)
                {
                    _plans.Add(CopyWithActiveChoices(plan));
                    continue;
                }
                var issue = $"saved plan productionPlans[{index}] skipped: {reason}";
                skipped.Add(issue);
                Debug.LogWarning($"[ProductionPlanDatastore] {issue}");
            }
            return skipped;

            #region Internal

            string Rejection(ProductionPlanJsonObject plan)
            {
                if (!ProductionPlanValidator.TryValidate(plan, out var reason)) return reason;
                if (_plans.Exists(p => p.PlanGuid == plan.PlanGuid)) return $"duplicated planGuid {plan.PlanGuidStr}";
                if (ProductionPlanValidator.MaxPlans <= _plans.Count) return $"the world already has {_plans.Count} plans";
                return null;
            }

            #endregion
        }

        private static ProductionPlanJsonObject CopyWithActiveChoices(ProductionPlanJsonObject plan)
        {
            // 受信時とロード時に、自動選定で参照しないIDだけを写しから除く
            // Discard unused automatic-choice IDs on the stored copy for both requests and loads
            var copy = plan.Copy();
            if (copy.Belt.Mode == PlanBeltModeJson.Auto && copy.Belt.BlockGuidStr != null)
            {
                Debug.LogWarning($"[ProductionPlanDatastore] plan {copy.PlanGuid} discarded blockGuid from automatic belt choice");
                copy.Belt.BlockGuidStr = null;
            }
            foreach (var process in copy.StandardProcesses)
            {
                if (process.MachineMode != PlanMachineModeJson.Auto || process.ChoiceGuidStr == null) continue;
                Debug.LogWarning($"[ProductionPlanDatastore] plan {copy.PlanGuid} discarded choiceGuid for automatic process {process.MaterialGuidStr}");
                process.ChoiceGuidStr = null;
            }
            return copy;
        }

        private static ProductionPlanEditResult Reject(ProductionPlanEditResult result, string reason)
        {
            Debug.LogWarning($"[ProductionPlanDatastore] edit rejected ({result}): {reason}");
            return result;
        }
    }
}
