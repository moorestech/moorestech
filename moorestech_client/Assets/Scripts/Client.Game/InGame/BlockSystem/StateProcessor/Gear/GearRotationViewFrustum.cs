using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    /// <summary>
    /// 歯車の回転を、カメラに映る範囲だけで進めるための視錐台判定。平面はフレームごとに1回だけ求める
    /// View-frustum test so gear rotation advances only where the camera sees it; planes are computed once per frame
    /// </summary>
    public static class GearRotationViewFrustum
    {
        private static readonly Plane[] Planes = new Plane[6];
        private static int _computedFrame = -1;
        private static bool _hasCamera;

        public static bool IsInView(Vector3 center, float radius)
        {
            RefreshPlanesOncePerFrame();
            // silent-ok: カメラが無い間（テスト・起動直後）は従来どおり毎フレーム回す / 映らない回転が増えるだけで見た目は変わらない
            if (!_hasCamera) return true;

            foreach (var plane in Planes)
                if (plane.GetDistanceToPoint(center) < -radius) return false;
            return true;
        }

        private static void RefreshPlanesOncePerFrame()
        {
            if (_computedFrame == Time.frameCount) return;
            _computedFrame = Time.frameCount;
            var camera = Camera.main;
            _hasCamera = camera != null;
            if (_hasCamera) GeometryUtility.CalculateFrustumPlanes(camera, Planes);
        }
    }
}
