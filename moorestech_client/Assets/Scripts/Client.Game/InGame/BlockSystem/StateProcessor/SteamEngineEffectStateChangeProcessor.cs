using System;
using Client.Game.InGame.Block;
using Client.Game.InGame.GearNetwork.View;
using Game.Gear.Simulation;
using Mooresmaster.Model.BlocksModule;
using UnityEngine;
using UnityEngine.VFX;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    // 蒸気機関のエフェクト。回転数は歯車の複製から GearRotationPresenter が押し込む
    // The steam engine effects; GearRotationPresenter pushes the rpm from the gear replica
    public class SteamEngineEffectStateChangeProcessor : MonoBehaviour, IBlockGameObjectInnerComponent, IGearRotationReceiver
    {
        [SerializeField] private EffectSettings[] effectSettings;

        private FuelGearGeneratorBlockParam _blockParam;
        private GearRotationReading _currentGearRotation;
        private bool _hasGearRotation;

        public void Initialize(BlockGameObject blockGameObject)
        {
            _blockParam = (FuelGearGeneratorBlockParam)blockGameObject.BlockMasterElement.BlockParam;
        }

        public void SetGearRotation(GearRotationReading reading)
        {
            _currentGearRotation = reading;
            _hasGearRotation = true;
        }

        private void Update()
        {
            if (!_hasGearRotation) return;

            var rpmRate = _currentGearRotation.CurrentRpm / _blockParam.GenerateMaxRpm;
            foreach (var effectSetting in effectSettings)
            {
                var effectValue = Mathf.Lerp(effectSetting.MinValue, effectSetting.MaxValue, effectSetting.RateCurve.Evaluate(rpmRate));
                effectSetting.VisualEffect.SetFloat(effectSetting.Name, effectValue);
            }
        }
    }

    [Serializable]
    public class EffectSettings
    {
        public string Name;
        public VisualEffect VisualEffect;
        public float MinValue;
        public float MaxValue;
        public AnimationCurve RateCurve = AnimationCurve.Linear(0, 0, 1, 1);
    }
}
