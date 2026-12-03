using System;

namespace Client.Game.InGame.Environment.Terrain.Build
{
    /// <summary>
    ///     焼成済みalphamap平面を表示用の上限解像度まで平均で縮める。1m1画素の2048平面は25タイル×6枚で約6GBを常駐させ、テスト機のメモリを圧迫して数百msの停止を起こすため
    ///     Shrinks baked alphamap planes to the display cap by averaging; 2048 planes at one texel per metre keep ~6GB resident over 25 tiles x 6 planes, squeezing tester memory into stalls of hundreds of ms
    /// </summary>
    public static class TerrainAlphamapDownsampler
    {
        public const int MaxAppliedResolution = 1024;

        public static int ResolveAppliedResolution(int bakedResolution)
        {
            if (bakedResolution <= MaxAppliedResolution) return bakedResolution;

            // Unityのalphamapは2の冪なので割り切れない解像度は焼成側の不整合として止める
            // Unity alphamaps are powers of two, so an indivisible resolution is a bake-side contract break
            if (bakedResolution % MaxAppliedResolution != 0)
                throw new InvalidOperationException($"[TerrainAlphamapDownsampler] baked resolution {bakedResolution} is not a multiple of {MaxAppliedResolution}.");
            return MaxAppliedResolution;
        }

        // RGBA8平面を factor×factor 画素の平均で縮める。重みの和は平均で保たれる
        // Shrink an RGBA8 plane by averaging factor x factor texels; averaging keeps the weight sums
        public static byte[] Downsample(ReadOnlySpan<byte> source, int sourceResolution, int targetResolution)
        {
            var factor = sourceResolution / targetResolution;
            var area = factor * factor;
            var result = new byte[targetResolution * targetResolution * 4];
            for (var targetY = 0; targetY < targetResolution; targetY++)
            for (var targetX = 0; targetX < targetResolution; targetX++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (var offsetY = 0; offsetY < factor; offsetY++)
                {
                    var rowStart = ((targetY * factor + offsetY) * sourceResolution + targetX * factor) * 4;
                    for (var offsetX = 0; offsetX < factor; offsetX++)
                    {
                        var index = rowStart + offsetX * 4;
                        r += source[index];
                        g += source[index + 1];
                        b += source[index + 2];
                        a += source[index + 3];
                    }
                }
                var targetIndex = (targetY * targetResolution + targetX) * 4;
                result[targetIndex] = (byte)((r + area / 2) / area);
                result[targetIndex + 1] = (byte)((g + area / 2) / area);
                result[targetIndex + 2] = (byte)((b + area / 2) / area);
                result[targetIndex + 3] = (byte)((a + area / 2) / area);
            }
            return result;
        }
    }
}
