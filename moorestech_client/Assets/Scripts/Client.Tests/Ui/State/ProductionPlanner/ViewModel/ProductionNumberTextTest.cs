using Client.Localization;
using Client.Tests.Ui.Screens;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class ProductionNumberTextTest : ScreenTestHost
    {
        [TestCase(0.01d, 1, "1 machines (0.01)")]
        [TestCase(2.0125d, 3, "3 machines (2.01)")]
        [TestCase(2.0100000000000002d, 3, "3 machines (2.01)")]
        [TestCase(2.0000001d, 3, "3 machines (2.01)")]
        [TestCase(0.001d, 1, "1 machines (0.01)")]
        [TestCase(1.0033333333333334d, 2, "2 machines (1.01)")]
        [TestCase(0.602d, 1, "1 machines (0.6)")]
        [TestCase(2.4d, 3, "3 machines (2.4)")]
        [TestCase(100000000000000.015625d, 100000000000001d, "100000000000001 machines (100000000000000.02)")]
        [TestCase(999999999999999.125d, 1000000000000000d, "1000000000000000 machines (999999999999999.1)")]
        [TestCase(2357945333052309d, 2357945333052309d, "2357945333052309 machines (2357945333052309)")]
        [TestCase(1099510528264372224d, 1099510528264372224d, "1099510528264372224 machines (1099510528264372224)")]
        [TestCase(2d, 2, "2 machines (2.0)")]
        [TestCase(0.125d, 1, "1 machines (0.1)")]
        public void 台数は切り上げと短い小数を併記する(double exact, double ceiling, string expected)
        {
            Assert.AreEqual(expected, ProductionNumberText.MachineCount(exact, ceiling).Resolve());
        }

        [TestCase(30d, "30/min")]
        [TestCase(7.5d, "7.5/min")]
        [TestCase(0.333333d, "0.33/min")]
        public void 毎分量は整数なら整数で小数は2桁まで(double value, string expected)
        {
            Assert.AreEqual(expected, ProductionNumberText.PerMinute(value).Resolve());
        }
    }
}
