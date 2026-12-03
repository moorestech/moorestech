using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.MapGeneration.Facade;
using Unity.Collections;
using UnityEngine;

namespace Client.Game.InGame.Environment.Terrain.Build
{
    /// <summary>
    ///     RGBA8平面をTerrainへ直接適用
    ///     SetAlphamapsはfloat[z,x,layer]を要求するため、平面から組み直す変換とUnity側の再量子化が二重にかかる。
    ///     平面はUnityがalphamapを保持している形そのものなので、テクスチャへ直接載せれば変換が1つも要らない。
    ///     Applies RGBA8 planes directly to Terrain.
    ///     SetAlphamaps demands a float[z, x, layer], which costs both a rebuild from the planes and Unity's own requantization.
    ///     The planes are exactly how Unity already holds an alphamap, so loading them into the textures needs no conversion at all.
    /// </summary>
    public static class TerrainAlphamapApplier
    {
        public static async UniTask ApplyAsync(
            TerrainData terrainData, TerrainLayer[] terrainLayers, BakedTerrainTile tile, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var alphamap = tile.Alphamap;
            if (alphamap == null) return;

            // レイヤー表はUnityの割り当て前に照合し、食い違い時に既定のTerrainDataを一切変えない
            // Check layer tables before assigning Unity data so a mismatch leaves its defaults entirely unchanged
            if (terrainLayers.Length != alphamap.LayerCount)
                throw new InvalidOperationException(
                    $"[TerrainAlphamapApplier] {terrainLayers.Length} terrain layers were resolved but the tile was baked for {alphamap.LayerCount}.");

            // Unityは解像度とレイヤー表から平面テクスチャを確保するため、アップロード前にこの順で設定する
            // Unity allocates plane textures from resolution and layers, so set them in this order before uploading
            var appliedResolution = TerrainAlphamapDownsampler.ResolveAppliedResolution(alphamap.Resolution);
            terrainData.alphamapResolution = appliedResolution;
            terrainData.terrainLayers = terrainLayers;
            var alphamapTextures = terrainData.alphamapTextures;

            for (var planeIndex = 0; planeIndex < alphamapTextures.Length; planeIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // テクスチャの生バッファへ直接写す。中間配列を挟むとタイル毎に平面ぶんのフルサイズ確保が増える
                // Copy straight into the texture's raw buffer; an intermediate array would add one full-size allocation per plane per tile
                if (appliedResolution == alphamap.Resolution)
                {
                    alphamap.Planes[planeIndex].Span.CopyTo(alphamapTextures[planeIndex].GetRawTextureData<byte>().AsSpan());
                }
                else
                {
                    // 縮小は画素数が多くロード画面を止めるため、スレッドプールで行ってから載せる
                    // Shrinking touches many texels and would stall the loading screen, so run it on the thread pool before uploading
                    var plane = alphamap.Planes[planeIndex];
                    var downsampled = await UniTask.RunOnThreadPool(() => TerrainAlphamapDownsampler.Downsample(plane.Span, alphamap.Resolution, appliedResolution), true, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    downsampled.AsSpan().CopyTo(alphamapTextures[planeIndex].GetRawTextureData<byte>().AsSpan());
                }
                alphamapTextures[planeIndex].Apply(false);

                // 平面ごとに制御を返し、Editor終了時は次の更新を待たずキャンセルを伝える
                // Yield after each plane and propagate editor shutdown cancellation without waiting for another update
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken, true);
                cancellationToken.ThrowIfCancellationRequested();
            }

            // テクスチャを直接書いた事実はTerrain側へ伝える必要がある。伝えないとbasemapと衝突判定が古い重みのまま残る
            // Writing the textures directly must be announced to the terrain, or its basemap and collision keep the old weights
            cancellationToken.ThrowIfCancellationRequested();
            terrainData.DirtyTextureRegion(
                TerrainData.AlphamapTextureName, new RectInt(0, 0, appliedResolution, appliedResolution), false);
        }
    }
}
