using System.Collections.Generic;
using Client.Game.InGame.Block;
using Game.Gear.Common;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    [RequireComponent(typeof(GearStateChangeProcessorSimulator))]
    public class GearStateChangeProcessor : MonoBehaviour, IBlockStateChangeProcessor
    {
        public IReadOnlyList<RotationInfo> RotationInfos => rotationInfos;
        [SerializeReference, SubclassSelector] private List<RotationInfo> rotationInfos = new();

        private GearStateDetail _currentGearState;
        private Vector3 _viewCenter;
        private float _viewRadius;
        private float _pendingDeltaTime;

        public void Initialize(BlockGameObject blockGameObject)
        {
            // ブロックが占める範囲を包む球を、視錐台判定用に一度だけ求める
            // Compute once the sphere enclosing the block's cells for the frustum test
            var posInfo = blockGameObject.BlockPosInfo;
            Vector3 min = posInfo.MinPos;
            var max = posInfo.MaxPos + Vector3.one;
            _viewCenter = (min + max) * 0.5f;
            _viewRadius = (max - min).magnitude * 0.5f + 1f;
        }

        public void OnChangeState(BlockStateMessagePack blockState)
        {
            _currentGearState = blockState.GetStateDetail<GearStateDetail>(GearStateDetail.BlockStateDetailKey);
        }

        private void Update()
        {
            if (_currentGearState == null) return;

            // 映らない間は経過時間だけ溜め、映った時にまとめて回す（50m内の毎フレーム更新が1フレーム約2msかかっていた）
            // While unseen, only accumulate elapsed time and rotate by the total once visible (per-frame updates within 50m cost ~2ms/frame)
            _pendingDeltaTime += Time.deltaTime;
            // silent-ok: 画面外の歯車は見えないため回さない / 画面に入ったフレームで溜めた分が回る
            if (!GearRotationViewFrustum.IsInView(_viewCenter, _viewRadius)) return;
            Rotate(_currentGearState, _pendingDeltaTime);
            _pendingDeltaTime = 0f;
        }

        public void SetRotationWithinRange(bool withinRange)
        {
            // 停止中の最新RPMを進行再開より先に反映する
            // Apply the latest received RPM before resuming progression
            if (withinRange && _currentGearState != null) Rotate(_currentGearState, 0f);
            _pendingDeltaTime = 0f;
            foreach (var rotationInfo in rotationInfos)
            {
                if (rotationInfo == null) continue; // silent-ok: 未設定の回転枠は対象なし / Prefabの回転リストで確認する
                rotationInfo.SetRotationEnabled(withinRange);
            }
            enabled = withinRange;
        }

        public void Rotate(GearStateDetail gearStateDetail, float deltaTime)
        {
            foreach (var rotationInfo in rotationInfos)
            {
                if (rotationInfo == null) continue;
                rotationInfo.Rotate(gearStateDetail, deltaTime);
            }
        }

#if UNITY_EDITOR
        public GearStateDetail DebugCurrentGearState => _currentGearState;
#endif
    }
}
