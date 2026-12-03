using Client.Game.InGame.Environment.Terrain.Build;
using NUnit.Framework;

namespace Client.Tests.UnitTest.Terrain.Build
{
    public class TerrainAlphamapDownsamplerTest
    {
        [Test]
        public void 上限以下の解像度はそのまま使い上限超は上限へ縮める()
        {
            Assert.That(TerrainAlphamapDownsampler.ResolveAppliedResolution(64), Is.EqualTo(64));
            Assert.That(TerrainAlphamapDownsampler.ResolveAppliedResolution(TerrainAlphamapDownsampler.MaxAppliedResolution), Is.EqualTo(TerrainAlphamapDownsampler.MaxAppliedResolution));
            Assert.That(TerrainAlphamapDownsampler.ResolveAppliedResolution(TerrainAlphamapDownsampler.MaxAppliedResolution * 2), Is.EqualTo(TerrainAlphamapDownsampler.MaxAppliedResolution));
        }

        [Test]
        public void 縮小は2x2画素のチャンネルごとの平均になり重みの和を保つ()
        {
            // 4x4のRGBA8平面を2x2へ。左上ブロックだけR/Gへ重みを振り分ける
            // A 4x4 RGBA8 plane to 2x2; only the top-left block splits weight between R and G
            var source = new byte[4 * 4 * 4];
            SetTexel(source, 4, 0, 0, 255, 0);
            SetTexel(source, 4, 1, 0, 255, 0);
            SetTexel(source, 4, 0, 1, 0, 255);
            SetTexel(source, 4, 1, 1, 0, 255);
            for (var y = 0; y < 4; y++)
            for (var x = 0; x < 4; x++)
                if (x >= 2 || y >= 2) SetTexel(source, 4, x, y, 255, 0);

            var result = TerrainAlphamapDownsampler.Downsample(source, 4, 2);

            Assert.That(result.Length, Is.EqualTo(2 * 2 * 4));
            Assert.That(result[0], Is.EqualTo(128));
            Assert.That(result[1], Is.EqualTo(128));
            Assert.That(result[4], Is.EqualTo(255));
            Assert.That(result[5], Is.EqualTo(0));
        }

        private static void SetTexel(byte[] plane, int resolution, int x, int y, byte r, byte g)
        {
            var index = (y * resolution + x) * 4;
            plane[index] = r;
            plane[index + 1] = g;
        }
    }
}
