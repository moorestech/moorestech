using System.Collections.Generic;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using UnityEngine;

namespace Game.Block.Blocks.GearChainPole
{
    // 保存済みの接続相手をワールドから解決して台帳へ戻す
    // Resolve saved partners from the world and restore the connection ledger
    internal static class GearChainConnectionRestorer
    {
        internal static void Restore(GearChainPoleComponent owner, GearChainPoleSaveDataJsonObject data, IGearChainConnectionMutation mutation)
        {
            mutation.Clear();
            var ownerId = owner.BlockInstanceId;
            foreach (var (partnerId, candidate) in SelectCandidates(owner, data, true))
            {
                if (candidate.Transformer is not GearChainPoleComponent partner)
                {
                    Debug.LogWarning($"[GearChain] Saved connection skipped: {ownerId} -> {partnerId}, target is not a chain pole");
                    continue;
                }

                // 復元順に依存しないよう、相手の台帳でなく上限適用後の保存候補を見る
                // Check the partner's capped save candidates, not its ledger, to stay independent of load order
                if (!partner.TryReadSavedConnections(out var partnerData) || !SelectCandidates(partner, partnerData, false).ContainsKey(ownerId))
                {
                    Debug.LogWarning($"[GearChain] One-sided saved connection skipped: {ownerId} -> {partnerId}, partner did not select the reverse connection");
                    continue;
                }

                mutation.Add(partnerId, partner, candidate.Record);
            }
        }

        private static Dictionary<BlockInstanceId, (IGearEnergyTransformer Transformer, ConnectionLineRecord Record)> SelectCandidates(
            GearChainPoleComponent owner, GearChainPoleSaveDataJsonObject data, bool logRejections)
        {
            var candidates = new Dictionary<BlockInstanceId, (IGearEnergyTransformer Transformer, ConnectionLineRecord Record)>();
            var ownerId = owner.BlockInstanceId;
            if (data.Connections == null)
            {
                if (logRejections) Debug.LogWarning($"[GearChain] Saved connections are null: {ownerId}");
                return candidates;
            }

            // 相互確認の前に枠を確定し、片側を落とした後の繰り上げを防ぐ
            // Fix the slots before checking reciprocity so dropping a one-sided link cannot promote another
            foreach (var connection in data.Connections)
            {
                var partnerId = new BlockInstanceId(connection.TargetBlockInstanceId);
                if (candidates.ContainsKey(partnerId))
                {
                    if (logRejections) Debug.LogWarning($"[GearChain] Duplicate saved connection: {ownerId} -> {partnerId}");
                    continue;
                }
                if (owner.MaxConnectionCount <= candidates.Count)
                {
                    if (logRejections) Debug.LogWarning($"[GearChain] Saved connections exceed limit: {ownerId} -> {partnerId}, limit={owner.MaxConnectionCount}");
                    break;
                }

                // 候補の検証ログは持ち主の復元時だけ出す
                // Log candidate validation only when restoring the owning pole
                if (!connection.TryToConnectionRecord(out var record))
                {
                    if (logRejections) Debug.LogWarning($"[GearChain] Saved connection without connectToolGuid skipped: {ownerId} -> {partnerId}");
                    continue;
                }

                var transformer = ResolveTarget(ownerId, partnerId, logRejections);
                if (transformer != null) candidates.Add(partnerId, (transformer, record));
            }

            return candidates;
        }

        internal static IGearEnergyTransformer ResolveTarget(BlockInstanceId ownerId, BlockInstanceId partnerId, bool logRejections)
        {
            var block = ServerContext.WorldBlockDatastore.GetBlock(partnerId);
            var transformer = block?.GetComponent<IGearEnergyTransformer>();
            if (transformer != null && transformer.BlockInstanceId != ownerId) return transformer;

            // 消えた相手や自己接続を拒否した理由を残す
            // Diagnose missing partners and rejected self-connections
            if (logRejections) Debug.LogWarning($"[GearChain] Missing or self connection target: {ownerId} -> {partnerId}");
            return null;
        }
    }
}
