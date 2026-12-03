using Server.Protocol.PacketResponse.Rail;
using System;
using System.Collections.Generic;
using Game.Train.Event;
using Game.Train.Unit;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Protocol.PacketResponse;
using Server.Protocol.RequestFailure;
using UnityEngine;

namespace Server.Protocol
{
    public class PacketResponseCreator
    {
        private readonly Dictionary<string, IPacketResponse> _packetResponseDictionary = new();

        // ハンドシェイクは実装1本きりで、接続コンテキストを受ける唯一の経路なので辞書へ均さず直接持つ
        // The handshake has a single implementation and is the only path taking the connection context, so it is held directly rather than in a dictionary
        private readonly InitialHandshakeProtocol _initialHandshake;
        
        //TODO この辺もDIコンテナに載せる?こういうパケット周りめっちゃなんとかしたい
        // TODO should packet registration also be moved into the DI container?
        public PacketResponseCreator(ServiceProvider serviceProvider)
        {
            // パケット生成に必要な列車系サービスを取得
            // Acquire train-related services required for packet creation
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var trainCarRidingInputBuffer = serviceProvider.GetService<TrainCarRidingInputBuffer>();
            _initialHandshake = new InitialHandshakeProtocol(serviceProvider);
            _packetResponseDictionary.Add(RequestWorldDataProtocol.ProtocolTag, new RequestWorldDataProtocol(serviceProvider));
            _packetResponseDictionary.Add(PlayerInventoryResponseProtocol.ProtocolTag, new PlayerInventoryResponseProtocol(serviceProvider));
            _packetResponseDictionary.Add(SetPlayerCoordinateProtocol.ProtocolTag, new SetPlayerCoordinateProtocol(serviceProvider));
            _packetResponseDictionary.Add(GearChainConnectionEditProtocol.Tag, new GearChainConnectionEditProtocol(serviceProvider));
            _packetResponseDictionary.Add(ElectricWireDisconnectProtocol.Tag, new ElectricWireDisconnectProtocol(serviceProvider));
            _packetResponseDictionary.Add(ElectricWireExtendProtocol.Tag, new ElectricWireExtendProtocol(serviceProvider));
            _packetResponseDictionary.Add(GearChainPoleExtendProtocol.Tag, new GearChainPoleExtendProtocol(serviceProvider));
            _packetResponseDictionary.Add(InventoryItemMoveProtocol.ProtocolTag, new InventoryItemMoveProtocol(serviceProvider));
            _packetResponseDictionary.Add(SortInventoryProtocol.ProtocolTag, new SortInventoryProtocol(serviceProvider));
            _packetResponseDictionary.Add(SetSelectedEquipmentIndexProtocol.ProtocolTag, new SetSelectedEquipmentIndexProtocol(serviceProvider));
            _packetResponseDictionary.Add(PlaceBlockProtocol.ProtocolTag, new PlaceBlockProtocol(serviceProvider));
            _packetResponseDictionary.Add(InventoryRequestProtocol.ProtocolTag, new InventoryRequestProtocol(serviceProvider));
            _packetResponseDictionary.Add(RemoveBlockProtocol.ProtocolTag, new RemoveBlockProtocol(serviceProvider));
            _packetResponseDictionary.Add(CompleteBaseCampProtocol.ProtocolTag, new CompleteBaseCampProtocol(serviceProvider));
            _packetResponseDictionary.Add(SendCommandProtocol.ProtocolTag, new SendCommandProtocol(serviceProvider));
            _packetResponseDictionary.Add(SubscribeInventoryProtocol.ProtocolTag, new SubscribeInventoryProtocol(serviceProvider));
            _packetResponseDictionary.Add(SaveProtocol.ProtocolTag, new SaveProtocol(serviceProvider));
            _packetResponseDictionary.Add(BugReportCaptureProtocol.ProtocolTag, new BugReportCaptureProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetMapObjectInfoProtocol.ProtocolTag, new GetMapObjectInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetMapDataProtocol.ProtocolTag, new GetMapDataProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetGameUnlockStateProtocol.ProtocolTag, new GetGameUnlockStateProtocol(serviceProvider));
            _packetResponseDictionary.Add(MiningProtocol.ProtocolTag, new MiningProtocol(serviceProvider));
            _packetResponseDictionary.Add(OneClickCraft.ProtocolTag, new OneClickCraft(serviceProvider));
            _packetResponseDictionary.Add(GetChallengeInfoProtocol.ProtocolTag, new GetChallengeInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(AllBlockStateProtocol.ProtocolTag, new AllBlockStateProtocol(serviceProvider));
            _packetResponseDictionary.Add(BlockStateProtocol.ProtocolTag, new BlockStateProtocol(serviceProvider));
            _packetResponseDictionary.Add(RequestBlockStateProtocol.ProtocolTag, new RequestBlockStateProtocol(serviceProvider));
            _packetResponseDictionary.Add(DebugBlockInfoRequestProtocol.ProtocolTag, new DebugBlockInfoRequestProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetGearNetworkInfoProtocol.ProtocolTag, new GetGearNetworkInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetElectricNetworkInfoProtocol.ProtocolTag, new GetElectricNetworkInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetCleanRoomInfoProtocol.ProtocolTag, new GetCleanRoomInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetCleanRoomYieldInfoProtocol.ProtocolTag, new GetCleanRoomYieldInfoProtocol(serviceProvider));

            _packetResponseDictionary.Add(RegisterPlayedSkitProtocol.ProtocolTag, new RegisterPlayedSkitProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetFluidInventoryProtocol.ProtocolTag, new GetFluidInventoryProtocol(serviceProvider));
            _packetResponseDictionary.Add(CompleteResearchProtocol.ProtocolTag, new CompleteResearchProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetResearchInfoProtocol.ProtocolTag, new GetResearchInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetPlayedSkitIdsProtocol.ProtocolTag, new GetPlayedSkitIdsProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetWorldPlaySessionInfoProtocol.ProtocolTag, new GetWorldPlaySessionInfoProtocol(serviceProvider));
            _packetResponseDictionary.Add(RailConnectionEditProtocol.Tag, new RailConnectionEditProtocol(serviceProvider));
            _packetResponseDictionary.Add(RailConnectByDestinationProtocol.Tag, new RailConnectByDestinationProtocol(serviceProvider));
            _packetResponseDictionary.Add(RailConnectWithPlacePierProtocol.Tag, new RailConnectWithPlacePierProtocol(serviceProvider));
            _packetResponseDictionary.Add(PlaceTrainCarOnRailProtocol.ProtocolTag, new PlaceTrainCarOnRailProtocol(serviceProvider));
            _packetResponseDictionary.Add(AttachTrainCarToUnitProtocol.ProtocolTag, new AttachTrainCarToUnitProtocol(serviceProvider));
            _packetResponseDictionary.Add(TrainCarRidingInputProtocol.ProtocolTag, new TrainCarRidingInputProtocol(trainCarRidingInputBuffer, trainUpdateService));
            _packetResponseDictionary.Add(RideActionProtocol.ProtocolTag, new RideActionProtocol(serviceProvider));
            _packetResponseDictionary.Add(RemoveTrainCarProtocol.ProtocolTag, new RemoveTrainCarProtocol(serviceProvider));
            _packetResponseDictionary.Add(SetTrainPlatformTransferModeProtocol.ProtocolTag, new SetTrainPlatformTransferModeProtocol(serviceProvider));
            _packetResponseDictionary.Add(RocketLaunchPadCommandProtocol.ProtocolTag, new RocketLaunchPadCommandProtocol(serviceProvider));
            _packetResponseDictionary.Add(OrbitalCargoSelectionProtocol.ProtocolTag, new OrbitalCargoSelectionProtocol(serviceProvider));
            _packetResponseDictionary.Add(TrainScheduleEditProtocol.ProtocolTag, new TrainScheduleEditProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetTrainTimetableProtocol.ProtocolTag, new GetTrainTimetableProtocol(serviceProvider));
            _packetResponseDictionary.Add(SetTrainStationNameProtocol.ProtocolTag, new SetTrainStationNameProtocol(serviceProvider));
            _packetResponseDictionary.Add(FilterSplitterStateProtocol.ProtocolTag, new FilterSplitterStateProtocol(serviceProvider));
            _packetResponseDictionary.Add(MachineRecipeSelectionProtocol.ProtocolTag, new MachineRecipeSelectionProtocol(serviceProvider));
            _packetResponseDictionary.Add(GetMachineInputStallProtocol.ProtocolTag, new GetMachineInputStallProtocol(serviceProvider));
            _packetResponseDictionary.Add(SetElectricToGearOutputModeProtocol.ProtocolTag, new SetElectricToGearOutputModeProtocol(serviceProvider));
            _packetResponseDictionary.Add(ConnectSpaceElevatorProtocol.ProtocolTag, new ConnectSpaceElevatorProtocol(serviceProvider));
            _packetResponseDictionary.Add(BlueprintProtocol.ProtocolTag, new BlueprintProtocol(serviceProvider));
            _packetResponseDictionary.Add(HotbarProtocol.ProtocolTag, new HotbarProtocol(serviceProvider));
            _packetResponseDictionary.Add(ProductionPlanEditProtocol.ProtocolTag, new ProductionPlanEditProtocol(serviceProvider));
            _packetResponseDictionary.Add(ProductionPlanListProtocol.ProtocolTag, new ProductionPlanListProtocol(serviceProvider));
        }
        
        public List<byte[]> GetPacketResponse(byte[] payload, PacketResponseContext context)
        {
            int? sequenceId = null;
            // 通信境界で要求の復号・実行と応答のシリアライズを隔離する
            // Isolate request decoding, execution and response serialization at the network boundary
            try
            {
                // 本体の検証より先に応答先を確定する
                // Capture the response sequence ID before validating the payload body
                var fieldCount = ProtocolMessagePackBase.ReadFieldCount(payload, out var reader);
                var hasStringTag = reader.NextMessagePackType == MessagePackType.String;
                var tag = hasStringTag ? reader.ReadString() : null;

                // 身元未確定の接続から届く操作は送り手を決められないため破棄する
                // Drop operations before the connection identifies their sender
                var isHandshake = tag == InitialHandshakeProtocol.ProtocolTag;
                if (!isHandshake && !context.PlayerId.HasValue)
                {
                    Debug.LogWarning($"[PacketResponseCreator] 未紐づけの接続からの要求を無視しました tag:{tag ?? "<invalid>"}");
                    return new List<byte[]>();
                }

                // Tagの型が不正でも、次のIDを読めれば失敗を返す
                // Preserve the sequence ID when the tag has the wrong type
                if (!hasStringTag) SkipValues(ref reader, 1, false);
                sequenceId = reader.ReadInt32();
                if (!hasStringTag) throw new MessagePackSerializationException("Request Tag must be a string.");
                if (int.MaxValue < fieldCount) throw new MessagePackSerializationException("Request field count exceeds Int32.MaxValue.");
                SkipValues(ref reader, fieldCount - 2, true);

                var response = isHandshake
                    ? _initialHandshake.GetResponse(payload, context)
                    : _packetResponseDictionary[tag].GetResponse(payload, context.PlayerId.Value);

                // silent-ok: 通知型のプロトコルは応答を返す契約がない / 呼び出し元で通知として送信する
                if (response == null) return new List<byte[]>();

                response.SequenceId = sequenceId.Value;
                var responseBytes = MessagePackSerializer.Serialize(Convert.ChangeType(response, response.GetType()));
                return new List<byte[]> { responseBytes };
            }
            catch (Exception e)
            {
                // TODO ログ基盤
                // TODO logging infrastructure
                Debug.LogError($"PacketResponseCreator Error:{e.Message}\n{e.StackTrace}");

                // 復号できたSequenceIdで失敗を通知し、要求の待機を解除する
                // Report the failure with the decoded sequence ID to complete the request
                // silent-ok: SequenceIdが無ければ応答先を特定できない / 直上のLogErrorで開発者が気づく
                if (!sequenceId.HasValue) return new List<byte[]>();
                var failure = new RequestFailureResponseMessagePack(RequestFailureClassifier.Classify(e), sequenceId.Value);
                return new List<byte[]> { MessagePackSerializer.Serialize(failure) };
            }
        }

        private static void SkipValues(ref MessagePackReader reader, long remaining, bool validatePayloadDepth)
        {
            // 本文は要求の配列を深さ1とし、復号前にMessagePackの安全上限を適用する
            // Count the request array as depth one and apply MessagePack's safe depth limit before decoding the body
            Span<long> parentCounts = validatePayloadDepth
                ? stackalloc long[MessagePackSecurity.UntrustedData.MaximumObjectGraphDepth - 1]
                : Span<long>.Empty;
            var depth = 0;
            while (0 < remaining || 0 < depth)
            {
                if (remaining == 0)
                {
                    remaining = parentCounts[--depth];
                    continue;
                }

                remaining--;
                long childCount;
                switch (reader.NextMessagePackType)
                {
                    case MessagePackType.Array:
                        childCount = reader.ReadArrayHeader();
                        break;
                    case MessagePackType.Map:
                        childCount = 2L * reader.ReadMapHeader();
                        break;
                    default:
                        reader.Skip();
                        continue;
                }

                // 不正なTagは復号せず、反復走査で直後のSequenceIdまで進める
                // Traverse an invalid tag without decoding it to reach the following sequence ID
                if (!validatePayloadDepth)
                {
                    remaining += childCount;
                    continue;
                }

                if (depth == parentCounts.Length) throw new MessagePackSerializationException("Request nesting exceeds the MessagePack depth limit.");
                parentCounts[depth++] = remaining;
                remaining = childCount;
            }
        }
    }
}
