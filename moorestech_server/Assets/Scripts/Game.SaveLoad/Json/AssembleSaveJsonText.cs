using System.Collections.Generic;
using Core.Item;
using Core.Update;
using Game.Blueprint;
using Game.ProductionPlan;
using Game.Challenge;
using Game.CleanRoom;
using Game.Construction;
using Game.Context;
using Game.Entity.Interface;
using Game.Hotbar;
using Game.Map.Interface;
using Game.Orbit;
using Game.PlayerIdentity;
using Game.PlayerInventory.Interface;
using Game.PlayerRiding.Interface;
using Game.Research;
using Game.SaveLoad.Json.WorldVersions;
using Game.SpaceElevator;
using Game.Train.SaveLoad;
using Game.UnlockState;
using Game.World.Interface.DataStore;
using Newtonsoft.Json;

namespace Game.SaveLoad.Json
{
    public class AssembleSaveJsonText
    {
        private readonly ChallengeDatastore _challengeDatastore;
        private readonly IEntitiesDatastore _entitiesDatastore;
        private readonly IPlayerInventoryDataStore _inventoryDataStore;
        private readonly IWorldSettingsDatastore _worldSettingsDatastore;
        private readonly IGameUnlockStateDataController _gameUnlockStateDataController;
        private readonly IResearchDataStore _researchDataStore;
        private readonly TrainSaveLoadService _trainSaveLoadService;
        private readonly RailGraphSaveLoadService _railGraphSaveLoadService;
        private readonly IPlayerRidingDatastore _playerRidingDatastore;
        private readonly IBlueprintDatastore _blueprintDatastore;
        private readonly HotbarAssignmentDatastore _hotbarAssignmentDatastore;
        private readonly RemainingPlacementCountDataStore _remainingPlacementCountDataStore;
        private readonly ConstructionPayerDataStore _constructionPayerDataStore;
        private readonly ItemStackLevelDataStore _itemStackLevelDataStore;
        private readonly IPlayerInventorySlotLevelDataStore _playerInventorySlotLevelDataStore;
        private readonly CleanRoomDatastore _cleanRoomDatastore;
        private readonly RocketLaunchHistory _rocketLaunchHistory;
        private readonly IMiningCooldownDatastore _miningCooldownDatastore;
        private readonly SaveBackfilledFieldsRecord _saveBackfilledFieldsRecord;
        private readonly PlayerIdentityRegistry _playerIdentityRegistry;
        private readonly SpaceElevatorCablePool _spaceElevatorCablePool;
        private readonly IProductionPlanLookup _productionPlanLookup;

        public AssembleSaveJsonText(
            IPlayerInventoryDataStore inventoryDataStore,
            IEntitiesDatastore entitiesDatastore,
            IWorldSettingsDatastore worldSettingsDatastore,
            ChallengeDatastore challengeDatastore,
            IGameUnlockStateDataController gameUnlockStateDataController,
            IResearchDataStore researchDataStore,
            TrainSaveLoadService trainSaveLoadService,
            RailGraphSaveLoadService railGraphSaveLoadService,
            IPlayerRidingDatastore playerRidingDatastore,
            IBlueprintDatastore blueprintDatastore,
            HotbarAssignmentDatastore hotbarAssignmentDatastore,
            RemainingPlacementCountDataStore remainingPlacementCountDataStore,
            ConstructionPayerDataStore constructionPayerDataStore,
            ItemStackLevelDataStore itemStackLevelDataStore,
            IPlayerInventorySlotLevelDataStore playerInventorySlotLevelDataStore,
            CleanRoomDatastore cleanRoomDatastore,
            RocketLaunchHistory rocketLaunchHistory,
            IMiningCooldownDatastore miningCooldownDatastore,
            SaveBackfilledFieldsRecord saveBackfilledFieldsRecord,
            PlayerIdentityRegistry playerIdentityRegistry,
            SpaceElevatorCablePool spaceElevatorCablePool, IProductionPlanLookup productionPlanLookup)
        {
            _inventoryDataStore = inventoryDataStore;
            _entitiesDatastore = entitiesDatastore;
            _worldSettingsDatastore = worldSettingsDatastore;
            _challengeDatastore = challengeDatastore;
            _gameUnlockStateDataController = gameUnlockStateDataController;
            _researchDataStore = researchDataStore;
            _trainSaveLoadService = trainSaveLoadService;
            _railGraphSaveLoadService = railGraphSaveLoadService;
            _playerRidingDatastore = playerRidingDatastore;
            _blueprintDatastore = blueprintDatastore;
            _hotbarAssignmentDatastore = hotbarAssignmentDatastore;
            _remainingPlacementCountDataStore = remainingPlacementCountDataStore;
            _constructionPayerDataStore = constructionPayerDataStore;
            _itemStackLevelDataStore = itemStackLevelDataStore;
            _playerInventorySlotLevelDataStore = playerInventorySlotLevelDataStore;
            _cleanRoomDatastore = cleanRoomDatastore;
            _rocketLaunchHistory = rocketLaunchHistory;
            _miningCooldownDatastore = miningCooldownDatastore;
            _saveBackfilledFieldsRecord = saveBackfilledFieldsRecord;
            _playerIdentityRegistry = playerIdentityRegistry;
            _spaceElevatorCablePool = spaceElevatorCablePool;
            _productionPlanLookup = productionPlanLookup;
        }

        public string AssembleSaveJson()
        {
            return Serialize(Capture());
        }

        // tickスレッドで世界の保存像を取り込む。ここで返す木は生きた参照を含まない
        // Capture the world's save image on the tick thread; the returned tree holds no live references
        public WorldSaveAllInfo Capture()
        {
            var worldBlockDatastore = ServerContext.WorldBlockDatastore;
            var mapObjectDatastore = ServerContext.MapObjectDatastore;

            var saveAllInfo = new WorldSaveAllInfo(
                worldBlockDatastore.GetSaveJsonObject(),
                _inventoryDataStore.GetSaveJsonObject(),
                _entitiesDatastore.GetSaveJsonObject(),
                _worldSettingsDatastore.GetSaveJsonObject(),
                mapObjectDatastore.GetSaveJsonObject(),
                _challengeDatastore.GetSaveJsonObject(),
                _gameUnlockStateDataController.GetSaveJsonObject(),
                _researchDataStore.GetSaveJsonObject(),
                _trainSaveLoadService.GetSaveJsonObject(),
                _railGraphSaveLoadService.GetSaveData(),
                _playerRidingDatastore.GetSaveData(),
                _blueprintDatastore.GetSaveJsonObject(),
                _hotbarAssignmentDatastore.GetSaveJsonObject(),
                _remainingPlacementCountDataStore.GetSaveJsonObject(),
                _constructionPayerDataStore.GetSaveJsonObject(),
                _itemStackLevelDataStore.GetSaveJsonObject(),
                _playerInventorySlotLevelDataStore.GetSaveLevel(),
                _cleanRoomDatastore.GetSaveData(),
                _rocketLaunchHistory.HasLaunchedOnce,
                _miningCooldownDatastore.GetSaveJsonObject(),
                GameRandom.ExportState(),
                new List<string>(_saveBackfilledFieldsRecord.Fields),
                _playerIdentityRegistry.GetSaveJsonObject(),
                _spaceElevatorCablePool.GetSaveData(),
                new List<ProductionPlanJsonObject>(_productionPlanLookup.Plans)
            );
            saveAllInfo.CurrentTick = GameUpdater.CurrentTick;
            return saveAllInfo;
        }

        // JSON化はどのスレッドでもよい（取り込んだ木だけを読む）
        // Serialization may run on any thread; it reads only the captured tree
        public static string Serialize(WorldSaveAllInfo data)
        {
            return JsonConvert.SerializeObject(data);
        }
    }
}
