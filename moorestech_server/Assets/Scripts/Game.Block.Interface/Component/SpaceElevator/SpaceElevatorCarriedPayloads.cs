using System.Collections.Generic;
using System.Linq;
using Core.Master;
using Mooresmaster.Model.BlocksModule;

namespace Game.Block.Interface.Component
{
    // 拠点が運ぶ積荷と1回の昇降の個数。サーバーの入口と表示の選択肢が同じ口を読む（発射台は RocketLaunchPadSlotLayout.CarriedPayloads）
    // Payloads a base carries with per-climb counts; the server inlet and display choices read this one source (pads use RocketLaunchPadSlotLayout.CarriedPayloads)
    public static class SpaceElevatorCarriedPayloads
    {
        public static IReadOnlyList<OrbitalPayloadTripCount> Get(SpaceElevatorBaseBlockParam param)
        {
            return param.CarriedPayloads.Select(payload => new OrbitalPayloadTripCount(MasterHolder.ItemMaster.GetItemId(payload.PayloadItemGuid), payload.CountPerClimb)).ToList();
        }
    }
}
