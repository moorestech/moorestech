using Client.Game.InGame.BeltTransport.Cover;
using Client.Game.InGame.BeltTransport.View;
using Client.Game.InGame.FluidNetwork.View;
using Client.Game.InGame.GearNetwork.View;

namespace Client.Game.InGame.TickSync
{
    // 複製を見る表示を、列車の描画更新の後に決まった順で更新する。どれも複製が進んだ回だけ中身を作り直す
    // Updates the replica-backed views in a fixed order after the train visuals; each rebuilds its content only when its replica advanced
    public sealed class TickSyncedViewPresenters
    {
        private readonly BeltItemObjectPresenter _beltItemObjectPresenter;
        private readonly BeltMergeCellCoverPresenter _beltMergeCellCoverPresenter;
        private readonly FluidPipeWaterLevelPresenter _fluidPipeWaterLevelPresenter;
        private readonly GearRotationPresenter _gearRotationPresenter;

        public TickSyncedViewPresenters(
            BeltItemObjectPresenter beltItemObjectPresenter,
            BeltMergeCellCoverPresenter beltMergeCellCoverPresenter,
            FluidPipeWaterLevelPresenter fluidPipeWaterLevelPresenter,
            GearRotationPresenter gearRotationPresenter)
        {
            _beltItemObjectPresenter = beltItemObjectPresenter;
            _beltMergeCellCoverPresenter = beltMergeCellCoverPresenter;
            _fluidPipeWaterLevelPresenter = fluidPipeWaterLevelPresenter;
            _gearRotationPresenter = gearRotationPresenter;
        }

        public void UpdateAll()
        {
            // ベルト上のアイテム → 合流マスの覆い(アイテム表示の後) → パイプの水位 → 歯車の回転、の順は固定
            // The order is fixed: belt items, merge-cell covers (after the items), pipe water levels, gear rotations
            _beltItemObjectPresenter.UpdateAll();
            _beltMergeCellCoverPresenter.UpdateAll();
            _fluidPipeWaterLevelPresenter.UpdateAll();
            _gearRotationPresenter.UpdateAll();
        }
    }
}
