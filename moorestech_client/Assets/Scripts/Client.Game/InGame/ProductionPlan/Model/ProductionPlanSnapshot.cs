using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// サーバー計画の不変コピー。結果はマスタと解放状態で再計算
    /// Immutable server plan copy; recompute results from master data and unlock state.
    /// </summary>
    public sealed class ProductionPlanSnapshot
    {
        public Guid PlanGuid { get; }
        public string Name { get; }
        public IReadOnlyList<PlanTarget> Targets { get; }
        public PlanBeltChoice Belt { get; }
        public IReadOnlyList<PlanStandardProcessSetting> StandardProcesses { get; }
        public IReadOnlyList<PlanRegenerationSetting> RegenerationSettings { get; }
        public IReadOnlyList<PlanNodePosition> NodePositions { get; }

        public ProductionPlanSnapshot(Guid planGuid, string name, IReadOnlyList<PlanTarget> targets, PlanBeltChoice belt, IReadOnlyList<PlanStandardProcessSetting> standardProcesses, IReadOnlyList<PlanRegenerationSetting> regenerationSettings, IReadOnlyList<PlanNodePosition> nodePositions)
        {
            PlanGuid = planGuid;
            Name = name;
            Targets = Array.AsReadOnly(targets.ToArray());
            Belt = belt;
            StandardProcesses = Array.AsReadOnly(standardProcesses.ToArray());
            RegenerationSettings = Array.AsReadOnly(regenerationSettings.ToArray());
            NodePositions = Array.AsReadOnly(nodePositions.ToArray());
        }

        public PlanStandardProcessSetting GetStandardProcessSetting(MaterialKey material)
        {
            // 未保存は自動・作る・モジュールなし
            // Unsaved settings default to auto, produce and no modules.
            foreach (var process in StandardProcesses)
            {
                if (process.Material.Equals(material)) return process;
            }
            return PlanStandardProcessSetting.Default(material);
        }

        public PlanRegenerationSetting GetRegenerationSetting(RegenerationProcessKey key)
        {
            foreach (var setting in RegenerationSettings)
            {
                if (setting.Key.Equals(key)) return setting;
            }
            return PlanRegenerationSetting.Default(key);
        }

        public IReadOnlyList<Guid> ModulesOf(ProcessKey owner) => owner switch
        {
            StandardProcessKey standard => GetStandardProcessSetting(standard.Material).ModuleItemGuids,
            RegenerationProcessKey regeneration => GetRegenerationSetting(regeneration).ModuleItemGuids,
            _ => throw new ArgumentException($"Unknown process key {owner}", nameof(owner)),
        };

        public bool TryGetNodePosition(ProcessKey process, out Vector2 position)
        {
            foreach (var node in NodePositions)
            {
                if (!node.Process.Equals(process)) continue;
                position = node.Position;
                return true;
            }
            position = default;
            return false;
        }
    }
}
