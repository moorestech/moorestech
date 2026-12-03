using System;
using System.Collections.Generic;
using System.Linq;
using Mooresmaster.Model.BlocksModule;
using Core.Master.Validator.OrbitalPayload;

namespace Core.Master.Validator.Block
{
    // 発射台が建造・打ち上げを進められないパラメータを読込時に止める
    // Stops at load any launch pad parameters that could never build or launch
    internal static class RocketLaunchPadParamValidator
    {
        internal static string Validate(Blocks blocks)
        {
            var logs = "";
            foreach (var block in blocks.Data)
            {
                if (block.BlockParam is not RocketLaunchPadBlockParam param) continue;
                var payloadGuids = new HashSet<Guid>(param.LaunchPayloads.Select(payload => payload.PayloadItemGuid));
                logs += ValidateScalars(block.Name, param);
                logs += ValidateMaterials(block.Name, param, payloadGuids);
                logs += ValidatePayloads(block.Name, param);
            }
            return logs;

            #region Internal

            string ValidateScalars(string name, RocketLaunchPadBlockParam param)
            {
                var result = "";
                // 非有限の電力・秒数では建造や発射が完了しない
                // Non-finite power or durations cannot complete construction or launch
                if (!IsPositiveFinite(param.RequiredPower)) result += $"[BlockMaster] {name} requiredPower must be finite and > 0\n";
                if (!IsPositiveFinite(param.BuildSeconds)) result += $"[BlockMaster] {name} buildSeconds must be finite and > 0\n";
                if (!IsPositiveFinite(param.LaunchSeconds)) result += $"[BlockMaster] {name} launchSeconds must be finite and > 0\n";
                if (param.OutputSlotCount < 1) result += $"[BlockMaster] {name} outputSlotCount must be >= 1\n";
                if (param.LaunchMaterials.Length == 0) result += $"[BlockMaster] {name} launchMaterials must not be empty\n";
                // 積荷が無いと揃う積荷が無く、永遠に建造しない
                // Without payloads nothing can ever be loaded, so the pad would never build
                if (param.LaunchPayloads.Length == 0) result += $"[BlockMaster] {name} launchPayloads must not be empty\n";
                return result;
            }

            bool IsPositiveFinite(float value) => 0 < value && !float.IsInfinity(value);

            string ValidateMaterials(string name, RocketLaunchPadBlockParam param, HashSet<Guid> payloadGuids)
            {
                // 資材は実在・重複なし・積荷と別アイテム・1便ぶんがレベル1のスタックに収まる
                // Materials must exist, be unique, differ from payloads, and fit one launch in a level-1 stack
                var result = "";
                var seen = new HashSet<Guid>();
                foreach (var material in param.LaunchMaterials)
                {
                    var itemId = MasterHolder.ItemMaster.GetItemIdOrNull(material.ItemGuid);
                    if (itemId == null) { result += $"[BlockMaster] {name} has unknown launch material:{material.ItemGuid}\n"; continue; }
                    if (!seen.Add(material.ItemGuid)) result += $"[BlockMaster] {name} has duplicate launch material:{material.ItemGuid}\n";
                    if (payloadGuids.Contains(material.ItemGuid)) result += $"[BlockMaster] {name} launch material {material.ItemGuid} is also an orbital payload\n";
                    if (material.Count < 1) result += $"[BlockMaster] {name} launch material count must be >= 1\n";

                    var firstLevelStack = MasterHolder.ItemMaster.GetStackLevelTable(MasterHolder.ItemMaster.GetItemMaster(material.ItemGuid).StackLevelTableGuid).StackCounts[0];
                    if (firstLevelStack < material.Count) result += $"[BlockMaster] {name} launch material {material.ItemGuid} count {material.Count} exceeds level-1 stack {firstLevelStack}\n";
                }
                return result;
            }

            string ValidatePayloads(string name, RocketLaunchPadBlockParam param)
            {
                // 積荷は重複なし、1便の個数はレート・枠・出口に収まる
                // Payloads must be unique and each launch count must fit rate, slot and outlets
                var result = "";
                var seen = new HashSet<Guid>();
                foreach (var payload in param.LaunchPayloads)
                {
                    // 積荷枠は1種1枠なので重複は積めない
                    // One slot per kind, so a duplicate cannot be loaded
                    if (!seen.Add(payload.PayloadItemGuid)) result += $"[BlockMaster] {name} has duplicate launch payload:{payload.PayloadItemGuid}\n";
                    result += OrbitalTripPayloadValidator.Validate(name, payload.PayloadItemGuid, payload.CountPerLaunch, param.OutputSlotCount);
                }
                return result;
            }

            #endregion
        }
    }
}
