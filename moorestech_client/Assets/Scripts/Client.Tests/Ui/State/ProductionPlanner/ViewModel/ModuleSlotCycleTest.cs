using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class ModuleSlotCycleTest
    {
        private ProductionModule _speed;
        private ProductionModule _quality;

        [SetUp]
        public void LoadModules()
        {
            // テスト用Modの速度・品質部品を使う
            // Use the test mod’s speed and quality modules.
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _speed = ModuleNamed("TestSpeedModule");
            _quality = ModuleNamed("TestQualityModule");

            #region Internal

            ProductionModule ModuleNamed(string name)
            {
                var master = MasterHolder.ItemMaster.Items.Modules.Single(m => m.Name == name);
                return new ProductionModule(MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master, 1);
            }

            #endregion
        }

        [Test]
        public void 枠は空からモジュールの順に送り全部空に戻ったら既定の空の列にする()
        {
            var modules = new[] { _speed, _quality };
            var slots = ModuleSlotCycle.Next(Array.Empty<Guid>(), 1, 2, true, modules);
            CollectionAssert.AreEqual(new[] { Guid.Empty, _speed.ItemGuid }, slots);
            slots = ModuleSlotCycle.Next(slots, 1, 2, true, modules);
            CollectionAssert.AreEqual(new[] { Guid.Empty, _quality.ItemGuid }, slots);
            slots = ModuleSlotCycle.Next(slots, 1, 2, true, modules);
            CollectionAssert.IsEmpty(slots, "全部空に戻ったら既定（空の列）");
        }

        [Test]
        public void 別の枠を操作しても候補から外れた既存モジュールを保つ()
        {
            var missing = Guid.NewGuid();
            var slots = ModuleSlotCycle.Next(new[] { missing }, 1, 2, false, new[] { _speed });
            CollectionAssert.AreEqual(new[] { missing, _speed.ItemGuid }, slots);
        }

        [Test]
        public void 品質を受けない機械では品質モジュールを飛ばす()
        {
            var slots = ModuleSlotCycle.Next(new[] { _speed.ItemGuid }, 0, 1, false, new[] { _speed, _quality });
            CollectionAssert.IsEmpty(slots, "速度の次の品質を飛ばして空へ戻る");
        }

    }
}
