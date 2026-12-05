using System;
using System.Collections.Generic;
using System.Linq;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public enum ProcessEndpoint
    {
        Produce,
        Supply,
    }

    /// <summary>
    /// 工程ごとの手動設定（機械・モジュール・ここで止める）。既定のままの工程は保存しない
    /// Per-process manual settings (machine, modules, stop here); processes left at default are not stored
    /// </summary>
    public sealed class PlanStandardProcessSetting
    {
        public MaterialKey Material { get; }
        public PlanMachineChoice Machine { get; }
        // 枠の順のモジュールのアイテム。空の枠は Guid.Empty（判断記録 D17）
        // Module items in slot order; an empty slot is Guid.Empty (decision D17)
        public IReadOnlyList<Guid> ModuleItemGuids { get; }
        public ProcessEndpoint Endpoint { get; }

        public PlanStandardProcessSetting(MaterialKey material, PlanMachineChoice machine, IReadOnlyList<Guid> moduleItemGuids, ProcessEndpoint endpoint)
        {
            Material = material;
            Machine = machine;
            ModuleItemGuids = Array.AsReadOnly(moduleItemGuids.ToArray());
            Endpoint = endpoint;
        }

        public static PlanStandardProcessSetting Default(MaterialKey material)
        {
            return new PlanStandardProcessSetting(material, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Produce);
        }

        // 全部空の枠も既定に数える（枠を一巡して空へ戻した工程を保存から外すため）
        // All-empty slots also count as default (so a process cycled back to empty slots is dropped from the save)
        public bool IsDefault
        {
            get
            {
                return Machine is AutoMachineChoice && HasNoModule() && Endpoint == ProcessEndpoint.Produce;

                #region Internal

                bool HasNoModule()
                {
                    foreach (var guid in ModuleItemGuids)
                    {
                        if (guid != Guid.Empty) return false;
                    }
                    return true;
                }

                #endregion
            }
        }
    }
}
