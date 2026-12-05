using Client.Game.InGame.BeltTransport;
using Client.Game.InGame.BeltTransport.Cover;
using Client.Game.InGame.BeltTransport.Statistics;
using Client.Game.InGame.BeltTransport.View;
using Client.Game.InGame.FluidNetwork;
using Client.Game.InGame.FluidNetwork.View;
using Client.Game.InGame.GearNetwork;
using Client.Game.InGame.GearNetwork.View;
using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Client.Game.InGame.Train.Unit;
using Client.Game.InGame.Train.View;
using Client.Game.InGame.TickSync;
using CommandForgeGenerator.Command;
using VContainer;
using VContainer.Unity;

namespace Client.Starter.Registration
{
    // tick同期(列車・ベルト・流体・歯車の複製と、順序待ち・検証器・表示)のDI登録。MainGameInteractionRegistration から呼ぶ
    // DI registration of the tick sync (train, belt, fluid and gear replicas plus the ordered buffer, verifier and views); called from MainGameInteractionRegistration
    public static class TickSyncReplicaRegistration
    {
        public static void Register(IContainerBuilder builder)
        {
            builder.Register<TrainUnitClientCache>(Lifetime.Singleton);
            builder.Register<BeltSegmentExitStatisticsTable>(Lifetime.Singleton);
            builder.Register<BeltTransportClientCache>(Lifetime.Singleton);
            builder.Register<AddressableBeltItemObjectFactory>(Lifetime.Singleton).As<IBeltItemObjectFactory>().As<ISkitEntityObjectControl>();
            builder.Register<CameraBeltItemViewpoint>(Lifetime.Singleton).As<IBeltItemViewpoint>();
            builder.Register<BeltItemObjectPresenter>(Lifetime.Singleton);
            builder.Register<BlockGameObjectBeltMergeCellCoverFactory>(Lifetime.Singleton).As<IBeltMergeCellCoverFactory>();
            builder.Register<BeltMergeCellCoverPresenter>(Lifetime.Singleton);
            builder.Register<FluidNetworkClientCache>(Lifetime.Singleton);
            builder.Register<FluidPipeWaterLevelPresenter>(Lifetime.Singleton);
            builder.Register<GearNetworkClientCache>(Lifetime.Singleton);
            builder.Register<GearRotationPresenter>(Lifetime.Singleton);
            builder.Register<TickSyncedViewPresenters>(Lifetime.Singleton);
            builder.Register<TrainUnitTickState>(Lifetime.Singleton);
            builder.Register<Client.Game.InGame.Entity.Removal.TrainCarRemovalRequests>(Lifetime.Singleton);
            builder.RegisterInstance(new TrainSynchronizationDiagnosticWriter(TrainSynchronizationDiagnosticDirectory.Resolve()));
            builder.Register<TrainSynchronizationDiagnostics>(Lifetime.Singleton);
            builder.Register<TrainUnitFutureMessageBuffer>(Lifetime.Singleton);
            builder.Register<TrainUnitSnapshotApplier>(Lifetime.Singleton);
            builder.Register<TrainUnitVisualUpdateSystem>(Lifetime.Singleton);
            builder.Register<TrainUnitClientSimulator>(Lifetime.Singleton).AsSelf().As<ITickable>();
            builder.Register<TrainUnitHashVerifier>(Lifetime.Singleton).As<ITrainUnitHashTickGate>();
        }
    }
}
