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
    /// 選択を問わず上部ボタンが入口を呼ぶ（L1）
    /// Checks that the top button invokes the entry command regardless of selection (L1).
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

            var button = view.Q<Button>("recipe-viewer-open-plan");
            Assert.IsNotNull(button);
            Assert.LessOrEqual(button.worldBound.yMax, view.Q("recipe-viewer-hint").worldBound.yMin + 0.5f);
            Assert.IsTrue(view.Q<GamePanel>("recipe-viewer").worldBound.Contains(button.worldBound.center));

            simulate.Click(button.worldBound.center);
            simulate.FrameUpdate();
            Assert.AreEqual(1, entry.OpenCount);
            Assert.IsEmpty(entry.Issued, "目標は足さない");

            view.Render(Selected(7, CraftVm(RecipeFixtures.RecipeGuid(1), 2, true, true, Material(1, 1, 3))));
            simulate.FrameUpdate();
            Assert.AreEqual(DisplayStyle.Flex, view.Q("recipe-viewer-open-plan").resolvedStyle.display);
            Assert.LessOrEqual(view.Q("recipe-viewer-open-plan").worldBound.yMax, view.Q("recipe-viewer-add-to-plan").worldBound.yMin);
        }
    }
}
