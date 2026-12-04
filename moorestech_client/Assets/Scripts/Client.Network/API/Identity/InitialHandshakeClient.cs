using System.Threading;
using Core.Item.Interface;
using Cysharp.Threading.Tasks;
using Server.Protocol.PacketResponse;
using Server.Protocol.PacketResponse.Handshake;
using UnityEngine;

namespace Client.Network.API.Identity
{
    internal sealed class InitialHandshakeClient
    {
        private readonly IItemStackLevelUnlocker _itemStackLevelUnlocker;

        internal InitialHandshakeClient(IItemStackLevelUnlocker itemStackLevelUnlocker)
        {
            _itemStackLevelUnlocker = itemStackLevelUnlocker;
        }

        internal async UniTask<InitialHandshakeAttempt> RunAsync(VanillaApiWithResponse api, PacketExchangeManager packetExchangeManager, string playerIdentity, CancellationToken ct)
        {
            // 身元を送り、サーバーの採番を受け取る
            // Send identity and receive the server-assigned player ID
            var request = new InitialHandshakeProtocol.RequestInitialHandshakeMessagePack(playerIdentity);
            var (initialHandShake, reason) = await packetExchangeManager.GetPacketResponseWithReason<InitialHandshakeProtocol.ResponseInitialHandshakeMessagePack>(request, ct);

            // 失敗時の応答はnullなので、拒否内容を読む前に起動元へ失敗理由を返す
            // Return the wait failure before reading rejection details from a missing response
            if (reason != PacketWaitCompletionReason.Received)
            {
                return Refuse($"ハンドシェイクに失敗しました（{reason}）");
            }

            // 拒否応答からは初期データ取得へ進まない
            // Do not fetch initial data after a rejected handshake
            if (initialHandShake.Rejection != HandshakeRejection.None)
            {
                return InitialHandshakeAttempt.Refused(initialHandShake.Rejection, $"ハンドシェイクが拒否されました: {initialHandShake.Rejection}");
            }
            if (initialHandShake.Accepted == null)
            {
                return Refuse("ハンドシェイクが成功を返しましたが受理データがありません");
            }

            // ハンドシェイクに同梱されたスタックレベルを先に適用（インベントリ等のItemStack生成前に上限を正すため）
            // Apply stack levels bundled in the handshake first so ItemStacks built from later responses use correct limits
            foreach (var itemStackLevel in initialHandShake.Accepted.ItemStackLevels)
            {
                _itemStackLevelUnlocker.UnlockStackLevel(itemStackLevel.ItemGuid, itemStackLevel.Level);
            }

            //必要なデータを取得する
            // Fetch all required resources
            var (mapObjects, worldData, inventory, challenges, unlockState, playedSkitIds, researchNodeStates, mapLayout) = await UniTask.WhenAll(
                api.World.GetMapObjectInfo(ct),
                api.World.GetWorldData(ct),
                api.Inventory.GetMyPlayerInventory(ct),
                api.Progression.GetChallengeResponse(ct),
                api.Progression.GetUnlockState(ct),
                api.Progression.GetPlayedSkitIds(ct),
                api.Progression.GetResearchNodeStates(ct),
                api.World.GetMapDataWithReason(ct));

            // 必須応答が欠けた要求名を起動元へ渡す
            // Report the missing required response to the bootstrapper
            if (mapObjects == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetMapObjectInfo の取得に失敗しました");
            if (worldData == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetWorldData の取得に失敗しました");
            if (inventory == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetMyPlayerInventory の取得に失敗しました");
            if (challenges == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetChallengeResponse の取得に失敗しました");
            if (unlockState == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetUnlockState の取得に失敗しました");
            if (playedSkitIds == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetPlayedSkitIds の取得に失敗しました");
            if (researchNodeStates == null) return InitialHandshakeAttempt.InitialDataFetchFailed("GetResearchNodeStates の取得に失敗しました");

            // 地形取得がレイアウトを参照するため、地図応答が欠けたら起動を拒否する
            // Refuse startup without a map response because terrain fetching requires its layout
            if (mapLayout.response == null) return Refuse($"地図レイアウト取得に失敗しました（{mapLayout.reason}）");

            return InitialHandshakeAttempt.Succeeded(new InitialHandshakeResponse(initialHandShake,
                (mapObjects, worldData, inventory, challenges, unlockState, playedSkitIds, researchNodeStates, mapLayout.response)));

            #region Internal

            // 拒否コードを持たない不整合はNoneで返し、理由だけを上位へ渡す
            // A mismatch with no rejection code returns None and hands only the reason upstairs
            InitialHandshakeAttempt Refuse(string reason)
            {
                Debug.LogError(reason);
                return InitialHandshakeAttempt.Refused(HandshakeRejection.None, reason);
            }

            #endregion
        }
    }
}
