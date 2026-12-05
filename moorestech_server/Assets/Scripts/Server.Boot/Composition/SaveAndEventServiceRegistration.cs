using System.IO;
using Core.Item;
using Core.Item.Interface;
using Core.Master;
using Core.Update;
using Game.Action;
using Game.Block.Blocks.Fluid;
using Game.Block.Event;
using Game.Block.Factory;
using Game.Block.Interface;
using Game.Block.Interface.Event;
using Game.Blueprint;
using Game.Challenge;
using Game.CleanRoom;
using Game.Construction;
using Server.Protocol.PacketResponse.Util.Construction;
using Game.Context;
using Game.Crafting.Interface;
using Game.EnergySystem;
using Game.Entity;
using Game.Entity.Interface;
using Game.Gear.Common;
using Game.Hotbar;
using Game.Map;
using Game.Map.Interface;
using Game.Map.Interface.Json;
using Game.Map.Interface.MapObject;
using Game.Map.Interface.Vein;
using Game.Block.Interface.Extension;
using Game.PlacementTarget;
using Game.Paths;
using Game.PlayerConnection;
using Game.PlayerInventory;
using Game.PlayerInventory.Event;
using Game.PlayerInventory.Interface;
using Game.PlayerInventory.Interface.Event;
using Game.PlayerInventory.Interface.Subscription;
using Game.PlayerRiding;
using Game.PlayerRiding.Interface;
using Game.Research;
using Game.SaveLoad;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Game.SaveLoad.Json.WorldVersions;
using Game.SaveLoad.Migration;
using Game.SaveLoad.Migration.Steps.V1ToV2;
using Game.SaveLoad.Migration.Steps.V2ToV3;
using Game.SaveLoad.Migration.Steps.V3ToV4;
using Game.SaveLoad.Migration.Steps.V4ToV5;
using Game.SaveLoad.Migration.Steps.V5ToV6;
using Game.SaveLoad.Migration.Steps.V6ToV7;
using Game.SaveLoad.Migration.Steps.V7ToV8;
using Game.SaveLoad.Migration.Steps.V8ToV9;
using Game.SaveLoad.Migration.Steps.V9ToV10;
using Game.SaveLoad.Migration.Steps.V10ToV11;
using Game.SaveLoad.Migration.Steps.V11ToV12;
using Game.SaveLoad.Migration.Steps.V12ToV13;
using Game.SaveLoad.Migration.Steps.V13ToV14;
using Game.SaveLoad.Migration.Steps.V14ToV15;
using Game.SaveLoad.Pruning;
using Game.SaveLoad.Snapshot;
using Game.SaveLoad.Writer;
using Game.Train.Diagram;
using Game.Train.Event;
using Game.Train.RailGraph;
using Game.Train.RailPositions;
using Game.Train.SaveLoad;
using Game.Train.Unit;
using Game.Train.Unit.Containers;
using Game.UnlockState;
using Game.World;
using Game.World.DataStore;
using Game.World.DataStore.WorldSettings;
using Server.Protocol.PacketResponse.Util.ElectricWire;
using Game.World.Interface.DataStore;
using MessagePack;
using MessagePack.Resolvers;
using Microsoft.Extensions.DependencyInjection;
using Mod.Config;
using Mod.Loader;
using Newtonsoft.Json;
using Server.Event;
using Server.Event.EventReceive.Train;
using Server.Event.EventReceive;
using Server.Event.EventReceive.ProductionPlan;
using Server.Event.EventReceive.BeltTransportSync;
using Server.Event.EventReceive.FluidNetworkSync;
using Server.Event.EventReceive.GearNetworkSync;
using Server.Event.Notification;
using Server.Event.EventReceive.UnifiedInventoryEvent;
using Server.Boot.Loop.PacketProcessing;
using Server.Boot.Loop;
using Server.Boot.Loop.PlayerSubscriptionCleanup;
using Server.Protocol;
using Server.Protocol.PacketResponse.Util.InventoryService;
using Server.Util.MessagePack;

using Server.Protocol.PacketResponse.Util.ElectricWire.ConnectionRange;
using Server.Boot;
namespace Server.Boot.Composition
{
    internal static class SaveAndEventServiceRegistration
    {
        internal static void Register(IServiceCollection services, ModsResource modResource,
            ServerDataDirectory serverDataDirectory, WorldDataDirectory worldDataDirectory)
        {
            //JSONファイルのセーブシステムの読み込み
            // Register JSON save system services.
            services.AddSingleton(modResource);
            services.AddSingleton(serverDataDirectory);
            services.AddSingleton<IWorldSaveDataLoader, WorldLoaderFromJson>();
            services.AddSingleton<WorldSaveDataRestorer>();
            services.AddSingleton<SaveBackfilledFieldsRecord>();
            services.AddSingleton(worldDataDirectory);
            // セーブ要求（オートセーブ・クライアント要求）はcoordinatorへ集約し、実行はtick末尾の安定点のみ
            // Save requests (auto-save and client requests) funnel into the coordinator; execution happens only at the tick-end stable point
            // JSON化と書き込みはtickスレッドの外へ出す。coordinatorが取り込みだけをtick末尾で行う
            // Serialization and disk writes run off the tick thread; the coordinator only captures at tick end
            services.AddSingleton<SaveWriteWorker>();
            services.AddSingleton<ReceivedPacketLog>();
            services.AddSingleton<WorldSnapshotRing>();
            services.AddSingleton<ISnapshotCaptureRequest>(provider => provider.GetRequiredService<WorldSnapshotRing>());
            services.AddSingleton<ISnapshotWrittenNotifier>(provider => provider.GetRequiredService<WorldSnapshotRing>());
            services.AddSingleton<WorldSaveCoordinator>();
            services.AddSingleton<IWorldSaveRequest>(provider => provider.GetRequiredService<WorldSaveCoordinator>());
            services.AddSingleton<IWorldSaveCompletionNotifier>(provider => provider.GetRequiredService<WorldSaveCoordinator>());

            // セーブの版変換・マスタ欠損の除去・世代付き保管はロードの前段として1本で組む
            // Version migration, missing-master pruning and generational archiving form one pre-load stage
            // 退避先はワールドのセーブファイルの隣。登録時に解決すると実セーブ領域をテストからも掴んでしまう
            // The archives sit beside that world's save file; resolving at registration time would grab the real save area even from tests
            services.AddSingleton<SaveArchiveWriter>();
            services.AddSingleton(SaveMigrationChain.ForCurrentVersion(new ISaveMigrationStep[] { new SaveMigrationStepV1ToV2(), new SaveMigrationStepV2ToV3(), new SaveMigrationStepV3ToV4(), new SaveMigrationStepV4ToV5(), new SaveMigrationStepV5ToV6(), new SaveMigrationStepV6ToV7(), new SaveMigrationStepV7ToV8(), new SaveMigrationStepV8ToV9(), new SaveMigrationStepV9ToV10(), new SaveMigrationStepV10ToV11(), new SaveMigrationStepV11ToV12(), new SaveMigrationStepV12ToV13(), new SaveMigrationStepV13ToV14(), new SaveMigrationStepV14ToV15() }));
            services.AddSingleton<MissingMasterPruner>();
            services.AddSingleton<MissingMasterPruneReportStore>();
            services.AddSingleton<IMissingMasterPruneReportLookup>(provider => provider.GetRequiredService<MissingMasterPruneReportStore>());
            services.AddSingleton<SaveLoadPreparer>();

            //イベントを登録
            // Register events.
            services.AddSingleton<IMainInventoryUpdateEvent, MainInventoryUpdateEvent>();
            services.AddSingleton<IGrabInventoryUpdateEvent, GrabInventoryUpdateEvent>();
            services.AddSingleton<IEquipmentInventoryUpdateEvent, EquipmentInventoryUpdateEvent>();
            services.AddSingleton<CraftEvent, CraftEvent>();

            //イベントレシーバーを登録
            // Register event receivers.
            services.AddSingleton<ChangeBlockStateEventPacket>();
            services.AddSingleton<MainInventoryUpdateEventPacket>();
            services.AddSingleton<UnifiedInventoryEventPacket>();
            services.AddSingleton<DisconnectedPlayerSubscriptionCleaner>();
            services.AddSingleton<GrabInventoryUpdateEventPacket>();
            services.AddSingleton<EquipmentSlotUpdateEventPacket>();
            services.AddSingleton<EquipmentSelectedIndexUpdateEventPacket>();
            services.AddSingleton<PlaceBlockEventPacket>();
            services.AddSingleton<RemoveBlockToSetEventPacket>();
            services.AddSingleton<CompletedChallengeEventPacket>();
            services.AddSingleton<ResearchCompleteEventPacket>();
            services.AddSingleton<CraftCompletedEventPacket>();
            services.AddSingleton<ItemStackLevelUnlockEventPacket>();
            services.AddSingleton<WorldSaveCompletedEventPacket>();
            services.AddSingleton<BugReportCaptureRequesterRegistry>();
            services.AddSingleton<BugReportCaptureCompletedEventPacket>();

            services.AddSingleton<MapObjectUpdateEventPacket>();
            services.AddSingleton<HotbarUpdateEventPacket>();
            services.AddSingleton<ProductionPlanEventPacket>();
            services.AddSingleton<RemainingPlacementCountChangedEventPacket>();
            services.AddSingleton<UnlockedEventPacket>();
            services.AddSingleton<RailNodeCreatedEventPacket>();
            services.AddSingleton<RailConnectionCreatedEventPacket>();
            services.AddSingleton<TrainUnitTickDiffBundleEventPacket>();
            services.AddSingleton<TrainUnitSnapshotEventPacket>();
            services.AddSingleton<TrainFullSnapshotEventPacket>();
            services.AddSingleton<BeltTransportTickEventPacket>();
            services.AddSingleton<BeltTransportFullSnapshotEventPacket>();
            services.AddSingleton<FluidNetworkTickEventPacket>();
            services.AddSingleton<FluidNetworkFullSnapshotEventPacket>();
            services.AddSingleton<GearNetworkTickEventPacket>();
            services.AddSingleton<GearNetworkFullSnapshotEventPacket>();
            services.AddSingleton<RailNodeRemovedEventPacket>();
            services.AddSingleton<RailConnectionRemovedEventPacket>();
            services.AddSingleton<RidingStateEventPacket>();
            services.AddSingleton<ITrainTimetableSubscriptionRegistry, TrainInventoryTimetableSubscriptionRegistry>();
            services.AddSingleton<TrainTimetableEventPacket>();
            services.AddSingleton<AchievementNotificationWiring>();
            services.AddSingleton<MissingMasterPruneNotificationWiring>();

            //データのセーブシステム
            // Register data save helpers.
            services.AddSingleton<AssembleSaveJsonText, AssembleSaveJsonText>();

            //マーカーinterface実装をIBootInitializable / IPostLoadInitializableへ転送登録する
            // Forward marker-interface implementations to IBootInitializable / IPostLoadInitializable registrations.
            services.AddInitializableForwarding();
        }
    }
}
