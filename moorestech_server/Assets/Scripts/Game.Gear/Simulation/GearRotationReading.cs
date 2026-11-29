using Game.Gear.Common;

namespace Game.Gear.Simulation
{
    // 歯車1つの今の回転(向き・回転数・トルク)と役割。クライアントの回転表示とUIが複製から読む
    // One gear's current rotation (direction, rpm, torque) and role; the client's rotation display and UI read it from the replica
    public readonly struct GearRotationReading
    {
        // 網に入る前・複製が届く前の歯車の値
        // The value of a gear before it joins a network or before the replica arrives
        public static readonly GearRotationReading Stopped = new(true, 0f, 0f, GearRole.Consumer);

        public readonly bool IsClockwise;
        public readonly float CurrentRpm;
        public readonly float CurrentTorque;
        public readonly GearRole Role;

        public GearRotationReading(bool isClockwise, float currentRpm, float currentTorque, GearRole role)
        {
            IsClockwise = isClockwise;
            CurrentRpm = currentRpm;
            CurrentTorque = currentTorque;
            Role = role;
        }
    }
}
