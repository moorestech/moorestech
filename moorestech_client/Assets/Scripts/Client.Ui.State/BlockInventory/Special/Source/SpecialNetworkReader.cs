using System;
using System.Collections.Generic;
using Client.Ui.State.BlockInventory.Logic.Detail;
using Client.Ui.State.BlockInventory.Logic.Special;
using Client.Ui.State.BlockInventory.Special.Details;
using Client.Ui.State.Text;
using Game.Gear.Common;
using Server.Protocol.PacketResponse;
using ServerFilterSplitterMode = Game.Block.Blocks.FilterSplitter.FilterSplitterMode;
using ServerFilterSplitterOutputSide = Core.Master.Validator.Block.FilterSplitter.FilterSplitterOutputSide;

namespace Client.Ui.State.BlockInventory.Special.Source
{
    /// <summary>
    /// 集約キャッシュ（電力網・フィルタ分配器）と歯車の複製の網の集計を詳細へ写す。未取得（null）・網に属さないは不在のまま（Web ApplyNetworkCaches と同じ）
    /// Maps the aggregate caches (electric, filter splitter) and the gear replica's network aggregate to details; unfetched (null) or non-member stays absent (same as Web ApplyNetworkCaches)
    /// </summary>
    public static class SpecialNetworkReader
    {
        public static ElectricNetworkDetail Electric(GetElectricNetworkInfoProtocol.ElectricNetworkInfoSnapshot snapshot)
        {
            // silent-ok: 未取得はポーリングの到着待ちで、区画を出さないのが Web と同じ表示 / 届かないままなら録画（R-12）の電柱の段で気づく
            if (snapshot == null) return null;
            return new ElectricNetworkDetail(UiNumberFormat.FromServerFloat(snapshot.TotalGeneratePower), UiNumberFormat.FromServerFloat(snapshot.TotalRequiredPower), snapshot.ConsumerCount, UiNumberFormat.FromServerFloat(snapshot.PowerRate));
        }

        public static GearNetworkDetail Gear(bool isMember, GearNetworkInfo info)
        {
            // silent-ok: 歯車の複製に居ないブロックは歯車網に属さず、区画を出さない / 歯車ブロックで出ないなら録画の歯車の段で気づく
            if (!isMember) return null;
            return new GearNetworkDetail(UiNumberFormat.FromServerFloat(info.TotalGenerateGearPower), UiNumberFormat.FromServerFloat(info.TotalRequiredGearPower), ToStopReasonKind(info.StopReason));
        }

        // 側は開いたブロックのマスタから呼び手が決める。方向の番号はサーバーも同じ outputConnects の並びで振る
        // The caller derives sides from the open block's master; the server numbers directions in the same outputConnects order
        public static FilterSplitterDetail FilterSplitter(FilterSplitterStateProtocol.FilterSplitterStateResponse response, IReadOnlyList<ServerFilterSplitterOutputSide> sides)
        {
            // silent-ok: 未取得は分配器の初回取得の到着待ち / 届かないままなら録画（R-12）の分配器の段で気づく
            if (response == null) return null;

            // 数が違えばクライアントとサーバーのマスタが食い違っている。見出しが嘘になるので止める
            // A count mismatch means client and server masters differ; the headings would lie, so stop
            if (response.Directions.Count != sides.Count) throw new InvalidOperationException($"FilterSplitter response has {response.Directions.Count} directions but the client master has {sides.Count} outputs");
            var directions = new List<FilterSplitterDirectionDetail>(response.Directions.Count);
            for (var index = 0; index < response.Directions.Count; index++)
            {
                var direction = response.Directions[index];
                directions.Add(new FilterSplitterDirectionDetail(ToClientSide(sides[index]), ToClientMode(direction.Mode), direction.FilterItemIds));
            }
            return new FilterSplitterDetail(directions);
        }

        internal static GearNetworkStopReasonKind ToStopReasonKind(GearNetworkStopReason reason)
        {
            return reason switch
            {
                GearNetworkStopReason.None => GearNetworkStopReasonKind.None,
                GearNetworkStopReason.Rocked => GearNetworkStopReasonKind.Rocked,
                GearNetworkStopReason.OverRequirePower => GearNetworkStopReasonKind.OverRequirePower,
                GearNetworkStopReason.NoGeneration => GearNetworkStopReasonKind.NoGeneration,
                GearNetworkStopReason.NoGenerator => GearNetworkStopReasonKind.NoGenerator,
                _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "未知の歯車網の停止理由"),
            };
        }

        internal static FilterSplitterMode ToClientMode(ServerFilterSplitterMode mode)
        {
            return mode switch
            {
                ServerFilterSplitterMode.Default => FilterSplitterMode.Default,
                ServerFilterSplitterMode.Whitelist => FilterSplitterMode.Whitelist,
                ServerFilterSplitterMode.Blacklist => FilterSplitterMode.Blacklist,
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "未知のフィルタ分配器のモード"),
            };
        }

        internal static FilterSplitterOutputSide ToClientSide(ServerFilterSplitterOutputSide side)
        {
            return side switch
            {
                ServerFilterSplitterOutputSide.Left => FilterSplitterOutputSide.Left,
                ServerFilterSplitterOutputSide.Front => FilterSplitterOutputSide.Front,
                ServerFilterSplitterOutputSide.Right => FilterSplitterOutputSide.Right,
                _ => throw new ArgumentOutOfRangeException(nameof(side), side, "未知のフィルタ分配器の出口の側"),
            };
        }

        public static ServerFilterSplitterMode ToServerMode(FilterSplitterMode mode)
        {
            return mode switch
            {
                FilterSplitterMode.Default => ServerFilterSplitterMode.Default,
                FilterSplitterMode.Whitelist => ServerFilterSplitterMode.Whitelist,
                FilterSplitterMode.Blacklist => ServerFilterSplitterMode.Blacklist,
                _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "未知のフィルタ分配器のモード"),
            };
        }
    }
}
