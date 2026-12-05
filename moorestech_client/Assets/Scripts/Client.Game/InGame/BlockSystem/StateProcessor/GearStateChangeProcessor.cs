using System.Collections.Generic;
using Client.Game.InGame.GearNetwork.View;
using Game.Gear.Simulation;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    // 歯車の回転表示。回転数と向きは歯車の複製から GearRotationPresenter が押し込み、ここは毎フレーム角度を進める
    // The gear rotation display; GearRotationPresenter pushes rpm and direction from the gear replica, and this advances the angle every frame
    [RequireComponent(typeof(GearStateChangeProcessorSimulator))]
    public class GearStateChangeProcessor : MonoBehaviour, IGearRotationReceiver
    {
        public IReadOnlyList<RotationInfo> RotationInfos => rotationInfos;
        [SerializeReference, SubclassSelector] private List<RotationInfo> rotationInfos = new();

        private GearRotationReading _currentGearRotation;
        private bool _hasGearRotation;

        public void SetGearRotation(GearRotationReading reading)
        {
            _currentGearRotation = reading;
            _hasGearRotation = true;
        }

        private void Update()
        {
            if (!_hasGearRotation) return;
            Rotate(_currentGearRotation, Time.deltaTime);
        }

        public void SetRotationWithinRange(bool withinRange)
        {
            // 停止中の最新RPMを進行再開より先に反映する
            // Apply the latest received RPM before resuming progression
            if (withinRange && _hasGearRotation) Rotate(_currentGearRotation, 0f);
            foreach (var rotationInfo in rotationInfos)
            {
                if (rotationInfo == null) continue; // silent-ok: 未設定の回転枠は対象なし / Prefabの回転リストで確認する
                rotationInfo.SetRotationEnabled(withinRange);
            }
            enabled = withinRange;
        }

        public void Rotate(GearRotationReading gearRotation, float deltaTime)
        {
            foreach (var rotationInfo in rotationInfos)
            {
                if (rotationInfo == null) continue;
                rotationInfo.Rotate(gearRotation, deltaTime);
            }
        }

#if UNITY_EDITOR
        public bool DebugHasGearRotation => _hasGearRotation;
        public GearRotationReading DebugCurrentGearRotation => _currentGearRotation;
#endif
    }
}
