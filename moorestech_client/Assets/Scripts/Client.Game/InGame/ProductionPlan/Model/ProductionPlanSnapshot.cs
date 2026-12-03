using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// サーバーが持つ計画1件の不変の写し。計算結果は持たない（マスタと解放状態から毎回出す）
    /// Immutable copy of one server-held plan; carries no results (they are recomputed from master and unlock state)
    /// </summary>
    public sealed class ProductionPlanSnapshot
    {
        public Guid PlanGuid { get; }
        public string Name { get; }
        public IReadOnlyList<PlanTarget> Targets { get; }
        public PlanBeltChoice Belt { get; }
        public IReadOnlyList<PlanProcessSetting> Processes { get; }
        public IReadOnlyList<PlanNodePosition> NodePositions { get; }

        public ProductionPlanSnapshot(Guid planGuid, string name, IReadOnlyList<PlanTarget> targets, PlanBeltChoice belt, IReadOnlyList<PlanProcessSetting> processes, IReadOnlyList<PlanNodePosition> nodePositions)
        {
            PlanGuid = planGuid;
            Name = name;
            Targets = Array.AsReadOnly(targets.ToArray());
            Belt = belt;
            Processes = Array.AsReadOnly(processes.ToArray());
            NodePositions = Array.AsReadOnly(nodePositions.ToArray());
        }

        public PlanProcessSetting GetProcessSetting(MaterialKey material)
        {
            // 保存されていない工程は既定（自動・モジュール無し・作る）
            // A process without a stored setting is the default (auto, no modules, produce)
            foreach (var process in Processes)
            {
                if (process.Material.Equals(material)) return process;
            }
            return PlanProcessSetting.Default(material);
        }

        public bool TryGetNodePosition(MaterialKey material, out Vector2 position)
        {
            foreach (var node in NodePositions)
            {
                if (!node.Material.Equals(material)) continue;
                position = node.Position;
                return true;
            }
            position = default;
            return false;
        }
    }
}
