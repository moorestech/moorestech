using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Research;
using Server.Protocol.PacketResponse;

namespace Client.Network.API.Requests
{
    public sealed class ProgressionQueryApi
    {
        private readonly PacketExchangeManager _packetExchangeManager;

        public ProgressionQueryApi(PacketExchangeManager packetExchangeManager)
        {
            _packetExchangeManager = packetExchangeManager;
        }

        public async UniTask<List<ChallengeCategoryResponse>> GetChallengeResponse(CancellationToken ct)
        {
            var request = new GetChallengeInfoProtocol.RequestChallengeMessagePack();
            var response = await _packetExchangeManager.GetPacketResponse<GetChallengeInfoProtocol.ResponseChallengeInfoMessagePack>(request, ct);

            if (response == null) return null; // silent-ok: 初期取得失敗を伝播 / ハンドシェイクで要求名を表示する
            var result = new List<ChallengeCategoryResponse>();
            foreach (var category in response.Categories)
            {
                var categoryMaster = MasterHolder.ChallengeMaster.GetChallengeCategory(category.ChallengeCategoryGuid);
                var current = category.CurrentChallengeGuids.Select(MasterHolder.ChallengeMaster.GetChallenge).ToList();
                var completed = category.CompletedChallengeGuids.Select(MasterHolder.ChallengeMaster.GetChallenge).ToList();

                result.Add(new ChallengeCategoryResponse(categoryMaster, category.IsUnlocked, current, completed));
            }

            return result;
        }

        // Renamed method to reflect its broader scope
        public async UniTask<UnlockStateResponse> GetUnlockState(CancellationToken ct)
        {
            var request = new GetGameUnlockStateProtocol.RequestGameUnlockStateProtocolMessagePack();
            var response = await _packetExchangeManager.GetPacketResponse<GetGameUnlockStateProtocol.ResponseGameUnlockStateProtocolMessagePack>(request, ct);

            if (response == null) return null; // silent-ok: 初期取得失敗を伝播 / ハンドシェイクで要求名を表示する
            return new UnlockStateResponse(
                lockedCraftRecipeGuids: response.LockedCraftRecipeGuids,
                unlockedCraftRecipeGuids: response.UnlockedCraftRecipeGuids,
                lockedItemIds: response.LockedItemIds,
                unlockedItemIds: response.UnlockedItemIds,
                lockedChallengeCategoryGuids: response.LockedCategoryChallengeGuids,
                unlockedChallengeCategoryGuids: response.UnlockedCategoryChallengeGuids,
                lockedMachineRecipeGuids: response.LockedMachineRecipeGuids,
                unlockedMachineRecipeGuids: response.UnlockedMachineRecipeGuids,
                lockedBlockGuids: response.LockedBlockGuids,
                unlockedBlockGuids: response.UnlockedBlockGuids,
                lockedTrainCarGuids: response.LockedTrainCarGuids,
                unlockedTrainCarGuids: response.UnlockedTrainCarGuids,
                lockedConnectToolGuids: response.LockedConnectToolGuids,
                unlockedConnectToolGuids: response.UnlockedConnectToolGuids,
                isBlueprintUnlocked: response.IsBlueprintUnlocked);
        }

        public async UniTask<Dictionary<Guid, ResearchNodeState>> GetResearchNodeStates(CancellationToken ct)
        {
            var request = new GetResearchInfoProtocol.RequestResearchInfoMessagePack();
            var response = await _packetExchangeManager.GetPacketResponse<GetResearchInfoProtocol.ResponseResearchInfoMessagePack>(request, ct);

            return response?.ToDictionary();
        }

        public async UniTask<List<string>> GetPlayedSkitIds(CancellationToken ct)
        {
            var request = new GetPlayedSkitIdsProtocol.RequestGetPlayedSkitIdsMessagePack();
            var response = await _packetExchangeManager.GetPacketResponse<GetPlayedSkitIdsProtocol.ResponseGetPlayedSkitIdsMessagePack>(request, ct);

            return response?.PlayedSkitIds;
        }

        public async UniTask<CompleteResearchProtocol.ResponseCompleteResearchMessagePack> CompleteResearch(Guid researchGuid, CancellationToken ct)
        {
            var request = new CompleteResearchProtocol.RequestCompleteResearchMessagePack(researchGuid);
            var response = await _packetExchangeManager.GetPacketResponse<CompleteResearchProtocol.ResponseCompleteResearchMessagePack>(request, ct);

            return response;
        }
    }
}
