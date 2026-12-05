using System;
using System.Collections.Generic;
using Core.Master;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using Mooresmaster.Model.BlocksModule;

namespace Game.Block.Interface
{
    public interface IBlock : IEquatable<IBlock>
    {
        public BlockInstanceId BlockInstanceId { get; }
        public BlockId BlockId { get; }
        public Guid BlockGuid { get; }
        public BlockMasterElement BlockMasterElement { get; }
        public IBlockComponentManager ComponentManager { get; }
        public BlockPositionInfo BlockPositionInfo { get; }
        
        // 発火元を同期通知し、必要な購読者だけがその場で状態を取得する
        // Signals the source synchronously so interested subscribers can capture the state at that moment
        public IObservable<IBlockStateObservable> BlockStateChange { get; }
        
        public BlockState GetBlockState();

        /// <summary>
        ///     MasterTickUpdaterのブロック更新フェーズから呼ばれ、保持する更新対象コンポーネントを更新する
        ///     Called from MasterTickUpdater's block phase to update the block's updatable components
        /// </summary>
        public void TickUpdate();

        public Dictionary<string, object> GetSaveState();
        
        public void Destroy();
    }
}
