using System.Threading;
using Client.Common;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    public class RendererShaderAnimation : MonoBehaviour
    {
        private const string WorldMinY = "_WorldMinY";
        private const string WorldMaxY = "_WorldMaxY";
        private const string DevolveRate = "_DevolveRate";
        private const string LightPower = "_LightPower";
        
        private RendererMaterialReplacerController _rendererMaterialReplacerController;
        private CancellationTokenSource _animation;
        
        public async UniTask PlaceAnimation()
        {
            var animation = BeginAnimation(0, 0.6f);
            var token = animation.Token;
            TweenMaterialProperty(animation, DevolveRate, 0, 1, 2.5f);
            TweenMaterialProperty(animation, LightPower, 0.6f, 1, 2.0f);
            await UniTask.Delay(2000, cancellationToken: token);

            // 最後のフラッシュも中断可能にする
            // Keep the final flash cancellable too
            SetMaterialProperty(LightPower, 1);
            TweenMaterialProperty(animation, LightPower, 1, 2, 0.4f);
            await UniTask.Delay(200, cancellationToken: token);
            TweenMaterialProperty(animation, LightPower, 2, 0.5f, 0.2f);
            await UniTask.Delay(200, cancellationToken: token);

            // 元材質へ戻す前に残りの Tween を止める
            // Stop remaining tweens before restoring the original materials
            EndAnimation(animation, false);
            _rendererMaterialReplacerController.ResetMaterial();
        }
        
        public async UniTask RemoveAnimation()
        {
            var animation = BeginAnimation(1, 0);
            var token = animation.Token;
            // 発光を先に始め、少し遅れて消し込む
            // Start the glow before dissolving the object
            TweenMaterialProperty(animation, LightPower, 0, 1, 0.5f);
            await UniTask.Delay(250, cancellationToken: token);
            TweenMaterialProperty(animation, DevolveRate, 1, 0, 0.55f);
            await UniTask.Delay(500, cancellationToken: token);
            EndAnimation(animation, false);
        }

        internal void CancelAnimation()
        {
            var animation = _animation;
            if (animation == null) return;

            // 通常の寿命終了であり、拒否・保留の縮退ではないためログ不要
            // Normal lifetime transitions are not fail-closed rejections and need no log
            EndAnimation(animation, true);
        }

        private CancellationTokenSource BeginAnimation(float devolveRate, float lightPower)
        {
            CancelAnimation();
            if (_rendererMaterialReplacerController == null)
            {
                // 非アクティブ階層で始まる演出も、Unity の破棄トークンに結び付ける
                // Tie even animations started in inactive hierarchies to Unity's destruction token
                _rendererMaterialReplacerController = new RendererMaterialReplacerController(gameObject);
                destroyCancellationToken.Register(OnDestroyed);
            }

            // 切替時は元材質を挟まず、同じ材質で新しい演出を始める
            // Switch phases on the same material without restoring the original in between
            _rendererMaterialReplacerController.CopyAndSetMaterial(MaterialConst.GetPlaceBlockAnimationMaterial());
            var (worldMinY, worldMaxY) = GetWorldMinMaxY();
            SetMaterialProperty(WorldMinY, worldMinY);
            SetMaterialProperty(WorldMaxY, worldMaxY);
            SetMaterialProperty(DevolveRate, devolveRate);
            SetMaterialProperty(LightPower, lightPower);
            return _animation = new CancellationTokenSource();
        }

        private void EndAnimation(CancellationTokenSource animation, bool cancelled)
        {
            // 完了コールバックを実行せず、旧演出の Tween と待機を止める
            // Stop the old tweens and waits without running completion callbacks
            _animation = null;
            DOTween.Kill(animation, complete: false);
            if (cancelled) animation.Cancel();
            animation.Dispose();
        }

        private void OnDestroyed()
        {
            CancelAnimation();
            _rendererMaterialReplacerController.DestroyMaterial();
        }
        
        private (float worldMinY, float worldMaxY) GetWorldMinMaxY()
        {
            var worldMinY = float.MaxValue;
            var worldMaxY = float.MinValue;
            foreach (var renderer in GetComponentsInChildren<Renderer>())
            {
                worldMinY = Mathf.Min(worldMinY, renderer.bounds.min.y);
                worldMaxY = Mathf.Max(worldMaxY, renderer.bounds.max.y);
            }
            
            return (worldMinY, worldMaxY);
        }
        
        private void TweenMaterialProperty(CancellationTokenSource animation, string keyword, float startValue, float endValue, float duration)
        {
            var value = startValue;
            DOTween.To(() => value, x => value = x, endValue, duration).SetId(animation).SetEase(Ease.InOutSine).OnUpdate(() =>
            {
                _rendererMaterialReplacerController.SetPlaceMaterialProperty(keyword, value);
            });
        }
        
        private void SetMaterialProperty(string keyword, float value)
        {
            _rendererMaterialReplacerController.SetPlaceMaterialProperty(keyword, value);
        }
    }
}
