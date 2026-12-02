using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Side;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerSideColumnTest : ScreenTestHost
    {
        private Texture2D _texture;
        private RecordingProductionPlannerCommands _commands;
        private ProductionPlannerView _view;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, materials, cursor);
            _view.AddSection(new TargetListSection(_view.SideColumn, _commands, materials, cursor));
            _view.AddSection(new BeltChoiceSection(_view.SideColumn, _commands, materials));
            _view.AddSection(new ProcessSettingsSection(_view.SideColumn, _commands, materials, cursor));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 目標の行に入力と外すボタンがあり追加は画面の中の一覧から選ぶ()
        {
            Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            Assert.AreEqual(1, _view.Query(className: "plan-side__target-row").ToList().Count);
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-target-picker").resolvedStyle.display, "一覧は「＋目標を追加」を押すまで閉じている");

            // 「＋目標を追加」で一覧が開き、行を押すとその品目を足して閉じる
            // "+ Add target" opens the list; pressing a row adds that item and closes it
            Submit("production-planner-target-add");
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-target-picker").resolvedStyle.display);
            var row = _view.Q(className: "plan-side__picker-row");
            Assert.IsNotNull(row, "Kit の解放済みで機械で作れる品目が並ぶ");
            Submit(row.name);
            CollectionAssert.Contains(_commands.Issued, $"addTarget:{row.name.Substring("production-planner-target-pick-".Length)}");
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-target-picker").resolvedStyle.display);

            var remove = _view.Q(className: "plan-side__target-remove");
            Submit(remove.name);
            CollectionAssert.Contains(_commands.Issued, $"removeTarget:{remove.name.Substring("production-planner-target-remove-".Length)}");
        }

        [Test]
        public void 工程を押していなければ設定は出ず押すと候補と止める切り替えが出る()
        {
            Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-process").resolvedStyle.display);

            Render(Kit.OreChainPlanWithSelectedTarget());
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-process").resolvedStyle.display);
            // Kit の炉は 1 種なので「自動」の行＋候補 1 つ
            // The kit has one furnace, so the "Auto" row plus one candidate
            var candidates = _view.Query(className: "plan-side__candidate").ToList();
            Assert.AreEqual(2, candidates.Count);
            Assert.AreEqual("production-planner-candidate-auto", candidates[0].name);
            Assert.IsNotNull(candidates[1].Q(className: "plan-side__candidate-icon"), "候補に機械のアイコン");
            Submit("production-planner-candidate-0");
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("choose:") && c.EndsWith(":RecipeProcess")), "先頭の候補も手動で固定できる");
            Submit("production-planner-stop-here");
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("endpoint:") && c.EndsWith(":Supply")));
        }

        [Test]
        public void 小さい毎分の保存値を入力欄で復元する()
        {
            Render(Kit.TargetRate(0.001d));
            Assert.AreEqual("0.001", TargetField().value);
            Render(Kit.TargetRate(0.000123456789d));
            Assert.AreEqual(0.000123456789d, double.Parse(TargetField().value, System.Globalization.CultureInfo.InvariantCulture));
        }

        [TestCase("")]
        [TestCase("abc")]
        [TestCase("0")]
        [TestCase("-1")]
        [TestCase("NaN")]
        [TestCase("Infinity")]
        [TestCase("1000001")]
        public void 無効な入力を離れると最新保存値に戻す(string text)
        {
            Render(Kit.TargetRate(30d));
            var field = TargetField();
            field.Focus();
            simulate.FrameUpdate();
            field.value = text;
            Render(Kit.TargetRate(41d));
            Assert.AreEqual(text, field.value);
            field.Blur();
            simulate.FrameUpdate();
            Assert.AreEqual("41", field.value);
            Assert.IsFalse(_commands.Issued.Any(c => c.StartsWith("setTarget:")));
        }

        [TestCase(0, "17")]
        [TestCase(1, "0.001")]
        public void 有効な入力をEnterで送ったあと離れても二重送信しない(int index, string rate)
        {
            var vm = Kit.FullSideColumn();
            Render(vm);
            var item = ((PlanContext)vm.Plan).Plan.Targets[index].ItemGuid;
            var field = _view.Q($"production-planner-target-{item}").Q<TextField>();
            field.Focus();
            simulate.FrameUpdate();
            field.value = rate;
            using var enter = KeyDownEvent.GetPooled('\0', KeyCode.Return, EventModifiers.None);
            enter.target = field;
            field.SendEvent(enter);
            field.Blur();
            simulate.FrameUpdate();
            CollectionAssert.AreEqual(new[] { $"setTarget:{item}:{rate}" }, _commands.Issued.Where(c => c.StartsWith("setTarget:")));
        }

        [Test]
        public void 目標32件の末尾から追加と工程設定までスクロールして押せる()
        {
            var vm = Kit.FullSideColumn();
            Render(vm);
            var removes = _view.Query(className: "plan-side__target-remove").ToList();
            Assert.AreEqual(32, removes.Count);
            ScrollToAndClick(removes.Last().name);
            CollectionAssert.Contains(_commands.Issued, $"removeTarget:{((PlanContext)vm.Plan).Plan.Targets[31].ItemGuid}");
            ScrollToAndClick("production-planner-stop-here");
            Assert.IsTrue(_commands.Issued.Any(c => c.EndsWith(":Supply")));
            ScrollToAndClick("production-planner-target-add");
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-target-picker").resolvedStyle.display);
            #region Internal

            void ScrollToAndClick(string id)
            {
                var bounds = _view.SideColumn.worldBound;
                var control = _view.Q(id);
                for (var i = 0; i < 80 && !bounds.Contains(control.worldBound.center); i++)
                {
                    var direction = Mathf.Sign(control.worldBound.center.y - bounds.center.y);
                    simulate.ScrollWheel(new Vector2(0f, direction * WheelEvent.scrollDeltaPerTick), bounds.center);
                    simulate.FrameUpdate();
                }
                Assert.IsTrue(bounds.Contains(control.worldBound.center), $"{id}: {control.worldBound} / {bounds}");
                var picked = control.panel.Pick(control.worldBound.center);
                Assert.IsTrue(picked == control || control.Contains(picked), $"{id}: {control.worldBound}; hit {picked?.name} {picked?.GetType().Name}");
                Submit(id);
            }

            #endregion
        }

        [Test]
        public void 候補の自動印と16個のモジュール枠が右列の内側に収まる()
        {
            Render(Kit.FullSideColumn());
            var side = _view.SideColumn.worldBound;
            var badge = _view.Q(className: "plan-side__auto-badge");
            var button = _view.Q("production-planner-candidate-0");
            Assert.LessOrEqual(badge.worldBound.xMax, button.worldBound.xMax, $"badge {badge.worldBound} / button {button.worldBound}");
            var slots = _view.Query(className: "plan-side__module-slot").ToList();
            Assert.AreEqual(16, slots.Count);
            Assert.IsTrue(slots.All(slot => side.xMin <= slot.worldBound.xMin && slot.worldBound.xMax <= side.xMax));
            Assert.Greater(slots.Last().worldBound.y, slots.First().worldBound.y);
        }
        private TextField TargetField() => _view.Q(className: "plan-side__target-field").Q<TextField>();

        private void Render(ProductionPlannerViewModel vm)
        {
            _view.Render(vm);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }
        private void Submit(string testid)
        {
            simulate.Click(_view.Q(testid).worldBound.center);
            simulate.FrameUpdate();
        }
    }
}
