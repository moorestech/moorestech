using System;
using System.Collections.Generic;
using Core.Item.Interface;
using Core.Master;
using Core.Master.OrbitalPayload;
using Game.Context;
using Mooresmaster.Model.ItemsModule;
using UniRx;

namespace Game.Orbit
{
    // 積荷表のレートで成果を決め到着を流す。個数は打ち上げ口が決める
    // Decides outputs by the table rate and publishes arrivals; launch sites decide counts
    public class OrbitalArrivalService : IOrbitalArrivalService
    {
        public IObservable<OrbitalArrival> OnOrbitalArrival => _onOrbitalArrival;

        private readonly Subject<OrbitalArrival> _onOrbitalArrival = new();
        private readonly Dictionary<ItemId, OrbitalPayloadMasterElement> _payloadByItemId = new();

        public OrbitalArrivalService()
        {
            foreach (var payload in MasterHolder.ItemMaster.Items.OrbitalPayloads)
                _payloadByItemId.Add(MasterHolder.ItemMaster.GetItemId(payload.PayloadItemGuid), payload);
        }

        public bool IsOrbitalPayload(ItemId itemId)
        {
            return _payloadByItemId.ContainsKey(itemId);
        }

        public IReadOnlyList<IItemStack> PreviewArrivalOutputs(ItemId payloadItemId, int payloadCount)
        {
            var scaledOutputs = OrbitalPayloadRate.ScaledOutputs(FindPayload(), payloadCount);

            // 全成果を整数範囲で検証し、部分的な成果生成を防ぐ
            // Validate every output count before creating any output stacks
            foreach (var output in scaledOutputs)
            {
                if (int.MaxValue < output.Count)
                    throw new ArgumentOutOfRangeException(nameof(payloadCount), payloadCount, $"打ち上げ成果の個数が整数範囲を超えます ItemId:{payloadItemId} OutputItemId:{output.ItemId} TotalCount:{output.Count} MaxCount:{int.MaxValue}");
            }

            // スタック上限を超える成果を分割する
            // Split validated outputs at the stack limit
            var outputs = new List<IItemStack>();
            foreach (var output in scaledOutputs) outputs.AddRange(ServerContext.ItemStackFactory.CreateSplitStacks(output.ItemId, (int)output.Count));
            return outputs;

            #region Internal

            OrbitalPayloadMasterElement FindPayload()
            {
                if (!_payloadByItemId.TryGetValue(payloadItemId, out var found))
                    throw new InvalidOperationException($"積荷表に無いアイテムの打ち上げ成果を求められました ItemId:{payloadItemId}");
                return found;
            }

            #endregion
        }

        public IReadOnlyList<IItemStack> Arrive(ItemId payloadItemId, int payloadCount)
        {
            // 先に知らせた成果と同じものを返し、到着を流す
            // Return the same outputs as the preview and publish the arrival
            var outputs = PreviewArrivalOutputs(payloadItemId, payloadCount);
            _onOrbitalArrival.OnNext(new OrbitalArrival(payloadItemId, payloadCount));
            return outputs;
        }
    }
}
