using System;
using System.Collections.Generic;
using System.Reflection;
using Core.Master;
using Game.Block.Blocks;
using Game.Block.Factory;
using Game.Block.Factory.BlockTemplate;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Context;
using Mooresmaster.Model.BlocksModule;
using UniRx;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    internal sealed class OpenScreenStateBuildTestTemplate : IBlockTemplate
    {
        internal const string ScreenKey = "Screen";
        internal const string EveryoneKey = "Everyone";
        private readonly bool _mixed;

        private OpenScreenStateBuildTestTemplate(bool mixed) => _mixed = mixed;

        internal static void Install(BlockId id, bool mixed)
        {
            // 設置テンプレートだけを差し替え、通知から配信までは実経路を通す
            // Replace only the placement template and use the real path from notification to delivery
            var field = typeof(BlockFactory).GetField("_vanillaIBlockTemplates", BindingFlags.NonPublic | BindingFlags.Instance);
            var templates = (VanillaIBlockTemplates)field.GetValue(ServerContext.BlockFactory);
            templates.BlockTypesDictionary[MasterHolder.BlockMaster.GetBlockMaster(id).BlockType] = new OpenScreenStateBuildTestTemplate(mixed);
        }

        public IBlock New(BlockMasterElement master, BlockInstanceId id, BlockPositionInfo pos, BlockCreateParam[] createParams)
        {
            var components = new List<IBlockComponent> { new ScreenDetail() };
            if (_mixed) components.Add(new TestDetail(EveryoneKey, BlockStateDelivery.Everyone));
            return new BlockSystem(id, master.BlockGuid, components, pos);
        }

        public IBlock Load(Dictionary<string, object> states, BlockMasterElement master, BlockInstanceId id, BlockPositionInfo pos) =>
            New(master, id, pos, Array.Empty<BlockCreateParam>());

        internal class TestDetail : IBlockStateObservable
        {
            private readonly string _key;
            private readonly BlockStateDelivery _delivery;
            private readonly Subject<Unit> _changed = new();
            private byte _value;
            public IObservable<Unit> OnChangeBlockState => _changed;
            public bool IsDestroy { get; private set; }
            internal int Builds { get; private set; }

            internal TestDetail(string key, BlockStateDelivery delivery)
            {
                _key = key;
                _delivery = delivery;
            }

            internal void SetValue(byte value) => _value = value;

            internal void Publish(byte value)
            {
                SetValue(value);
                _changed.OnNext(Unit.Default);
            }

            public BlockStateDetail[] GetBlockStateDetails()
            {
                Builds++;
                return new[] { new BlockStateDetail(_key, new[] { _value }, _delivery) };
            }

            public void Destroy()
            {
                _changed.Dispose();
                IsDestroy = true;
            }
        }

        internal sealed class ScreenDetail : TestDetail, IOpenScreenOnlyBlockStateDetail
        {
            internal ScreenDetail() : base(ScreenKey, BlockStateDelivery.OpenScreenOnly) { }
        }
    }
}
