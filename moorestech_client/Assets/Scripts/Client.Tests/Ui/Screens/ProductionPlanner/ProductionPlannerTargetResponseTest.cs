using System.Linq;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.Foundation.Input.OsCursor;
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
    public class ProductionPlannerTargetResponseTest : ScreenTestHost
    {
        [TestCase(false, "30")]
        [TestCase(true, "40")]
        public void 成功応答時に最新放送を表示し次の編集中の値は保つ(bool startedNextEdit, string expected)
        {
            var texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            try
            {
                var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(texture));
                var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
                var commands = new RecordingProductionPlannerCommands();
                var side = Mount(new VisualElement());
                var section = new TargetListSection(side, commands, materials, cursor);
                var response = commands.HoldTargetResponse();
                Render(10);
                var field = side.Q(className: "plan-side__target-field").Q<TextField>();
                field.value = "20";
                using var enter = KeyDownEvent.GetPooled('\0', KeyCode.Return, EventModifiers.None);
                enter.target = field;
                field.SendEvent(enter);
                Assert.AreEqual(1, commands.Issued.Count(c => c.StartsWith("setTarget:")));

                // 自分、別プレイヤーの順に放送されてから、自分の成功応答が戻る
                // Both players' broadcasts arrive in order before the local success response.
                Render(20);
                Render(30);
                Assert.AreEqual("20", field.value);
                if (startedNextEdit) field.value = "40";
                response.TrySetResult(true);
                Assert.AreEqual(expected, field.value);

                void Render(double rate) => section.Render((PlanContext)Kit.TargetRate(rate).Plan, ProductionPlannerTab.Graph);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }
    }
}
