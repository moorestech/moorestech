using Client.Tests.Ui.State.Recipe;
using Client.Ui.Components.Panels;
using Client.Ui.Screens.Recipe;
using Client.Ui.State.Recipe.Screen;
using NUnit.Framework;
using UnityEngine.UIElements;
using static Client.Tests.Ui.Screens.Recipe.RecipeScreenFixtures;

namespace Client.Tests.Ui.Screens.Recipe.Viewer
{
    /// <summary>
    /// 「生産計画を開く」が品目の選択に関わらずパネル上部にあり、押すと入口のコマンドを呼ぶことを確かめる（L1）
    /// Verifies "Open production plan" sits at the top of the panel regardless of selection and calls the entry command (L1)
    /// </summary>
    public class RecipeViewerOpenPlanTest : ScreenTestHost
    {
        [Test]
        public void 未選択でも選択中でも上部にあり押すと開く()
        {
            var entry = new RecordingEntryCommands();
            var view = Mount(new RecipeViewerView(Context(new RecordingRecipeCommands(), new RecipeItemSelection()), entry));
            view.Render(RecipeViewerNoSelection.Instance);
            simulate.FrameUpdate();

            // 未選択では案内文より上にある
            // With no selection it sits above the hint
            var button = view.Q<Button>("recipe-viewer-open-plan");
            Assert.IsNotNull(button);
            Assert.LessOrEqual(button.worldBound.yMax, view.Q("recipe-viewer-hint").worldBound.yMin + 0.5f);
            Assert.IsTrue(view.Q<GamePanel>("recipe-viewer").worldBound.Contains(button.worldBound.center));

            simulate.Click(button.worldBound.center);
            simulate.FrameUpdate();
            Assert.AreEqual(1, entry.OpenCount);
            Assert.IsEmpty(entry.Issued, "目標は足さない");

            // 選択中も同じボタンが見出しより上に残る
            // With a selection the same button stays above the header
            view.Render(Selected(7, CraftVm(RecipeFixtures.RecipeGuid(1), 2, true, true, Material(1, 1, 3))));
            simulate.FrameUpdate();
            Assert.AreEqual(DisplayStyle.Flex, view.Q("recipe-viewer-open-plan").resolvedStyle.display);
            Assert.LessOrEqual(view.Q("recipe-viewer-open-plan").worldBound.yMax, view.Q("recipe-viewer-add-to-plan").worldBound.yMin);
        }
    }
}
