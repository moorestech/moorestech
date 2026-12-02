using Game.Block.Interface.State;
using Server.Protocol.PacketResponse.Util.InventoryService;
using System;
using System.Collections.Generic;
using System.Linq;
using Core.Item.Interface;
using Core.Master.Validator.Block.Screen;
using Game.Block.Interface.Component;
using Game.Context;
using Game.Fluid;
using Game.Train.Unit;
using Game.Train.Unit.Containers;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Util.MessagePack;
using Game.World.Interface.DataStore;

namespace Server.Protocol.PacketResponse
{
    /// <summary>
    /// インベントリ取得プロトコル
    /// Inventory fetch protocol
    /// </summary>
    public class InventoryRequestProtocol : IPacketResponse
    {
        public const string ProtocolTag = "va:invReq";

        private readonly ITrainUnitLookupDatastore _trainUnitLookupDatastore;
        private readonly OpenableInventoryResolver _inventoryResolver;

        public InventoryRequestProtocol(ServiceProvider serviceProvider)
        {
            _trainUnitLookupDatastore = serviceProvider.GetService<ITrainUnitLookupDatastore>();
            _inventoryResolver = serviceProvider.GetService<OpenableInventoryResolver>();
        }

        public ProtocolMessagePackBase GetResponse(byte[] payload, int requesterPlayerId)
        {
            // リクエストをデシリアライズ
            // Deserialize request
            var request = MessagePackSerializer.Deserialize<RequestInventoryRequestProtocolMessagePack>(payload);

            // 識別子ごとのインベントリを判定取得
            // Dispatch inventory retrieval by identifier type
            return request.Identifier.InventoryType switch
            {
                InventoryType.Block => CreateBlockResponse(request.Identifier),
                InventoryType.Train => CreateTrainResponse(request.Identifier),
                _ => throw new ArgumentException($"Unknown inventory type: {request.Identifier.InventoryType}")
            };

            #region Internal

            ResponseInventoryRequestProtocolMessagePack CreateBlockResponse(InventoryIdentifierMessagePack identifier)
            {
                // ブロック情報を取得
                // Fetch block information
                var position = identifier.BlockPosition.Vector3Int;
                var datastore = ServerContext.WorldBlockDatastore;
                var block = datastore.GetBlock(position);

                if (block == null) return ResponseInventoryRequestProtocolMessagePack.CreateBlockNotFound(identifier);

                // インベントリ要素を抽出
                // Collect inventory items
                if (!datastore.ExistsComponent<IOpenableBlockInventoryComponent>(position))
                {
                    // 表示専用の開けるブロックは空スロットで成功する
                    // Openable display-only blocks succeed with empty inventory slots
                    return BlockScreens.IsOpenable(block.BlockMasterElement)
                        ? ResponseInventoryRequestProtocolMessagePack.CreateSuccess(InventoryType.Block, identifier, Array.Empty<IItemStack>(), Array.Empty<FluidMessagePack>())
                        : ResponseInventoryRequestProtocolMessagePack.CreateContainerNotFound(InventoryType.Block, identifier);
                }

                var items = _inventoryResolver.Resolve(identifier, requesterPlayerId).InventoryItems;
                return ResponseInventoryRequestProtocolMessagePack.CreateSuccess(InventoryType.Block, identifier, items, Array.Empty<FluidMessagePack>());
            }

            ResponseInventoryRequestProtocolMessagePack CreateTrainResponse(InventoryIdentifierMessagePack identifier)
            {
                // 列車カーを探索
                // Find the target train car
                var trainCarInstanceId = new TrainCarInstanceId(long.Parse(identifier.TrainCarInstanceId));
                if (!_trainUnitLookupDatastore.TryGetTrainCar(trainCarInstanceId, out var trainCar))
                    return ResponseInventoryRequestProtocolMessagePack.CreateTrainCarNotFound(identifier);

                // 列車カーのインベントリを生成
                // Build the train car inventory
                if (trainCar.Container is ItemTrainCarContainer)
                    return ResponseInventoryRequestProtocolMessagePack.CreateSuccess(InventoryType.Train, identifier, _inventoryResolver.Resolve(identifier, requesterPlayerId).InventoryItems.ToArray(), Array.Empty<FluidMessagePack>());
                if (trainCar.Container is FluidTrainCarContainer fluidCar)
                {
                    var fluid = new FluidMessagePack(fluidCar.Container.FluidId, fluidCar.Container.Amount, fluidCar.Container.Capacity);
                    return ResponseInventoryRequestProtocolMessagePack.CreateSuccess(InventoryType.Train, identifier, Array.Empty<IItemStack>(), new[] { fluid });
                }
                return ResponseInventoryRequestProtocolMessagePack.CreateContainerNotFound(InventoryType.Train, identifier);
            }

            #endregion
        }


        [MessagePackObject]
        public class RequestInventoryRequestProtocolMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public InventoryIdentifierMessagePack Identifier { get; set; }


            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public RequestInventoryRequestProtocolMessagePack() { }

            public RequestInventoryRequestProtocolMessagePack(InventoryIdentifierMessagePack identifier)
            {
                Tag = ProtocolTag;
                Identifier = identifier;
            }
        }

        [MessagePackObject]
        public class ResponseInventoryRequestProtocolMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public InventoryType InventoryType { get; set; }
            [Key(3)] public InventoryIdentifierMessagePack Identifier { get; set; }
            [Key(4)] public ItemMessagePack[] Items { get; set; }
            [Key(5)] public InventoryRequestResult Result { get; set; }
            [Key(6)] public FluidMessagePack[] Fluids { get; set; }


            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ResponseInventoryRequestProtocolMessagePack() { }

            public ResponseInventoryRequestProtocolMessagePack(InventoryType inventoryType, InventoryIdentifierMessagePack identifier, IReadOnlyList<IItemStack> items, IReadOnlyList<FluidMessagePack> fluids, InventoryRequestResult result)
            {
                Tag = ProtocolTag;
                InventoryType = inventoryType;
                Identifier = identifier;
                Items = items.Select(item => new ItemMessagePack(item)).ToArray();
                Result = result;
                Fluids = fluids.ToArray();
            }

            public static ResponseInventoryRequestProtocolMessagePack CreateSuccess(InventoryType inventoryType, InventoryIdentifierMessagePack identifier, IReadOnlyList<IItemStack> items, IReadOnlyList<FluidMessagePack> fluids)
            {
                return new ResponseInventoryRequestProtocolMessagePack(inventoryType, identifier, items, fluids, InventoryRequestResult.Success);
            }

            public static ResponseInventoryRequestProtocolMessagePack CreateContainerNotFound(InventoryType inventoryType, InventoryIdentifierMessagePack identifier)
            {
                return new ResponseInventoryRequestProtocolMessagePack(inventoryType, identifier, Array.Empty<IItemStack>(), Array.Empty<FluidMessagePack>(), InventoryRequestResult.ContainerNotFound);
            }

            public static ResponseInventoryRequestProtocolMessagePack CreateTrainCarNotFound(InventoryIdentifierMessagePack identifier)
            {
                return new ResponseInventoryRequestProtocolMessagePack(InventoryType.Train, identifier, Array.Empty<IItemStack>(), Array.Empty<FluidMessagePack>(), InventoryRequestResult.TrainCarNotFound);
            }

            public static ResponseInventoryRequestProtocolMessagePack CreateBlockNotFound(InventoryIdentifierMessagePack identifier)
            {
                return new ResponseInventoryRequestProtocolMessagePack(InventoryType.Block, identifier, Array.Empty<IItemStack>(), Array.Empty<FluidMessagePack>(), InventoryRequestResult.BlockNotFound);
            }
        }
    }

    public enum InventoryRequestResult
    {
        Success = 0,
        ContainerNotFound = 1,
        TrainCarNotFound = 2,
        BlockNotFound = 3,
        Timeout = 4,
        DeserializeFailed = 5,
        RequestFailed = 6
    }
}
