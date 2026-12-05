using Game.Block.Interface.State;

namespace Game.Block.Blocks.RocketLaunchPad.Save
{
    // 段階が持つ積荷の形。打ち上げ前は資材も持ち、上昇中は資材を使い切って積荷だけを持つ
    // The cargo shape a phase holds; before launch it includes materials, during ascent only the payload remains
    internal enum RocketLaunchPadCargoShape
    {
        None,
        PayloadAndMaterials,
        PayloadOnly,
    }

    // 段階から積荷の形を引く1か所。検証・復元・回収がここだけを見る
    // The single place mapping phases to cargo shapes; validation, restore and recovery read only this
    internal static class RocketLaunchPadCargoShapes
    {
        // 段階の値が無いセーブは積荷を持たない扱い。段階の欠損は復元側が警告して待機へ戻す
        // A save without a phase holds no cargo; the restorer warns about the missing phase and falls back to idle
        internal static RocketLaunchPadCargoShape OfSave(RocketLaunchPadSaveJsonObject save)
        {
            return save.Phase.HasValue ? Of((RocketLaunchPadPhase)save.Phase.Value) : RocketLaunchPadCargoShape.None;
        }

        internal static RocketLaunchPadCargoShape Of(RocketLaunchPadPhase phase)
        {
            return phase switch
            {
                RocketLaunchPadPhase.Building or RocketLaunchPadPhase.AwaitingLaunchCommand or RocketLaunchPadPhase.ReadyToLaunch => RocketLaunchPadCargoShape.PayloadAndMaterials,
                RocketLaunchPadPhase.Launching => RocketLaunchPadCargoShape.PayloadOnly,
                _ => RocketLaunchPadCargoShape.None,
            };
        }
    }
}
