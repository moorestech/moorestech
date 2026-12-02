using System.Collections.Generic;
using Game.Blueprint;
using Game.ProductionPlan;
using Game.Challenge;
using Game.CleanRoom.Save;
using Game.Construction;
using Game.Entity.Interface;
using Game.Hotbar;
using Game.Map.Interface.Json;
using Game.PlayerIdentity;
using Game.PlayerInventory.Interface;
using Game.PlayerRiding.Interface;
using Game.Research;
using Game.SpaceElevator.Save;
using Game.Train.SaveLoad;
using Game.Train.Unit;
using Game.UnlockState;
using Game.World.Interface.DataStore;
using Newtonsoft.Json;

namespace Game.SaveLoad.Json.WorldVersions
{
    public class WorldSaveAllInfo
    {
        // セーブ形式の現在版。マイグレーション連鎖の終点であり、形式を変えるPRがここを上げる
        // The current save format version; the migration chain's destination, raised by any PR that changes the format
        public const int CurrentVersion = 13;

        [JsonProperty("worldVersion")] public int WorldVersion = CurrentVersion;

        public WorldSaveAllInfo(
            List<BlockJsonObject> world,
            List<PlayerInventorySaveJsonObject> inventory,
            List<EntityJsonObject> entities,
            WorldSettingJsonObject setting,
            List<MapObjectJsonObject> mapObjects,
            ChallengeJsonObject challenge,
            GameUnlockStateJsonObject gameUnlockStateJsonObject,
            ResearchSaveJsonObject research,
            List<TrainUnitSaveData> trainUnits,
            List<RailSegmentSaveData> railSegments,
            List<PlayerRidingSaveData> playerRidingStates,
            List<BlueprintJsonObject> blueprints,
            List<PlayerHotbarSaveJsonObject> hotbarAssignments,
            List<PlayerRemainingPlacementCountSaveJsonObject> remainingPlacementCounts,
            List<ConstructionPayerSaveJsonObject> constructionPayers,
            Dictionary<string, int> itemStackLevels,
            int inventorySlotLevel,
            List<CleanRoomSaveData> cleanRoomRooms,
            bool? rocketHasLaunchedOnce,
            List<PlayerMiningCooldownSaveJsonObject> miningCooldowns,
            ulong[] randomState,
            List<string> backfilledFields,
            PlayersSaveJsonObject players,
            SpaceElevatorCablePoolSaveData spaceElevatorCablePool,
            [JsonConverter(typeof(ProductionPlansSaveJsonConverter))] List<ProductionPlanJsonObject> productionPlans)
        {
            World = world;
            Inventory = inventory;
            Entities = entities;
            Setting = setting;
            MapObjects = mapObjects;
            Challenge = challenge;
            GameUnlockStateJsonObject = gameUnlockStateJsonObject;
            Research = research;
            TrainUnits = trainUnits ?? new List<TrainUnitSaveData>();
            RailSegments = railSegments ?? new List<RailSegmentSaveData>();
            PlayerRidingStates = playerRidingStates ?? new List<PlayerRidingSaveData>();
            Blueprints = blueprints ?? new List<BlueprintJsonObject>();
            HotbarAssignments = hotbarAssignments ?? new List<PlayerHotbarSaveJsonObject>();
            RemainingPlacementCounts = remainingPlacementCounts ?? new List<PlayerRemainingPlacementCountSaveJsonObject>();
            ConstructionPayers = constructionPayers ?? new List<ConstructionPayerSaveJsonObject>();
            ItemStackLevels = itemStackLevels ?? new Dictionary<string, int>();
            InventorySlotLevel = inventorySlotLevel;
            CleanRoomRooms = cleanRoomRooms ?? new List<CleanRoomSaveData>();
            RocketHasLaunchedOnce = rocketHasLaunchedOnce;
            MiningCooldowns = miningCooldowns;
            RandomState = randomState;
            BackfilledFields = backfilledFields;
            Players = players;
            SpaceElevatorCablePool = spaceElevatorCablePool;
            ProductionPlans = productionPlans;
        }

        [JsonProperty("players")] public PlayersSaveJsonObject Players { get; }

        [JsonProperty("world")] public List<BlockJsonObject> World { get; }
        [JsonProperty("playerInventory")] public List<PlayerInventorySaveJsonObject> Inventory { get; }
        [JsonProperty("entities")] public List<EntityJsonObject> Entities { get; }
        [JsonProperty("setting")] public WorldSettingJsonObject Setting { get; }
        [JsonProperty("mapObjects")] public List<MapObjectJsonObject> MapObjects { get; set; }
        [JsonProperty("challenge")] public ChallengeJsonObject Challenge { get; set; }
        [JsonProperty("gameUnlockState")] public GameUnlockStateJsonObject GameUnlockStateJsonObject { get; set; }
        [JsonProperty("currentlyActiveChallenge")] public ChallengeJsonObject CurrentlyActiveChallenge { get; set; }
        [JsonProperty("research")] public ResearchSaveJsonObject Research { get; }
        [JsonProperty("trainUnits")] public List<TrainUnitSaveData> TrainUnits { get; }
        [JsonProperty("railSegments")] public List<RailSegmentSaveData> RailSegments { get; }
        [JsonProperty("playerRidingStates")] public List<PlayerRidingSaveData> PlayerRidingStates { get; }
        [JsonProperty("blueprints")] public List<BlueprintJsonObject> Blueprints { get; set; }
        [JsonProperty("hotbarAssignments")] public List<PlayerHotbarSaveJsonObject> HotbarAssignments { get; set; }
        [JsonProperty("remainingPlacementCounts")] public List<PlayerRemainingPlacementCountSaveJsonObject> RemainingPlacementCounts { get; set; }
        [JsonProperty("constructionPayers")] public List<ConstructionPayerSaveJsonObject> ConstructionPayers { get; set; }
        [JsonProperty("itemStackLevels")] public Dictionary<string, int> ItemStackLevels { get; }
        [JsonProperty("inventorySlotLevel")] public int InventorySlotLevel { get; }
        [JsonProperty("cleanRoomRooms")] public List<CleanRoomSaveData> CleanRoomRooms { get; }

        // 欠損は null のまま残し、復元前の必須欠損検査で止める
        // A missing section stays null and is stopped by the required-field check before restoring
        [JsonProperty("spaceElevatorCablePool")] public SpaceElevatorCablePoolSaveData SpaceElevatorCablePool { get; }
        [JsonProperty("productionPlans")] public List<ProductionPlanJsonObject> ProductionPlans { get; }
        // 未打ち上げと欠損を区別し、現在版の欠損はロード時に拒否する
        // Distinguish not-yet-launched from absent, rejecting absence when loading the current version
        [JsonProperty("rocketHasLaunchedOnce")] public bool? RocketHasLaunchedOnce { get; }

        // 手掘りクールダウンは再生の受理判定に効く。欠損を空で埋めると保存前に拒否された採掘が再生で通る
        // The hand-mining cooldown decides what a replay accepts; filling an absent list with an empty one lets rejected mining through
        [JsonProperty("miningCooldowns")] public List<PlayerMiningCooldownSaveJsonObject> MiningCooldowns { get; }

        // スナップショットからの再生に必要な時刻と乱数状態。ロードの先頭で復元する
        // Tick and random state required to replay from a snapshot; restored first on load
        // 値型のままだと欠損が既定の0として成立し、tickが無音で巻き戻る。欠損を型で見分けるためnull許容にする
        // As a value type a missing field would pass as the default 0 and silently rewind the clock, so it is nullable to make absence visible
        // ctor引数にすると欠損時に Newtonsoft が 0 を詰めて HasValue が true になるため、代入で受ける
        // As a constructor parameter Newtonsoft fills a missing value with 0 and HasValue becomes true, so it is assigned instead
        [JsonProperty("currentTick")] public ulong? CurrentTick { get; set; }
        [JsonProperty("randomState")] public ulong[] RandomState { get; }

        // マイグレーションが実データでなく補填値を入れた項目名。捏造tick/乱数状態をセーブ上で自己申告にする
        // Names of fields a migration filled with placeholders instead of real data, so a fabricated tick or random state is self-declared in the save
        // 後からリプレイ・バグ報告・置換マイグレーションがこの一覧で分岐できる
        // Replays, bug reports and later replacing migrations can branch on this list
        [JsonProperty("backfilledFields")] public List<string> BackfilledFields { get; }
    }
}
