using Game.Gear.Simulation;

namespace Client.Game.InGame.GearNetwork.View
{
    // 歯車の今の回転を受け取る表示部品。値は歯車の複製を見る GearRotationPresenter が押し込む
    // A display part that receives a gear's current rotation; GearRotationPresenter pushes the value from the gear replica
    public interface IGearRotationReceiver
    {
        void SetGearRotation(GearRotationReading reading);
    }
}
