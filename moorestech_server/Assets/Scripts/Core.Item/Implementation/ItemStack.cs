#nullable enable
using System;
using System.Collections.Generic;
using Core.Item.Interface;
using Core.Master;

namespace Core.Item.Implementation
{
    internal class ItemStack : IItemStack
    {
        public ItemId Id { get; }
        public int Count { get; }
        public ItemInstanceId ItemInstanceId { get; }
        private readonly Dictionary<string, ItemStackMetaData> _metaData;
        
        public ItemStack(ItemId id, int count, Dictionary<string, ItemStackMetaData> metaData)
        {
            if (id == ItemMaster.EmptyItemId) throw new ArgumentException("Item id cannot be null");
            if (count < 1) throw new ArgumentOutOfRangeException();
            
            var maxStack = ItemStackLevelDataStore.Instance.GetMaxStack(id);
            if (maxStack < count)
                throw new ItemStackCountExceedsMaxStackException($"アイテムスタック数の最大値を超えています ID:{id} Count:{count} MaxStack:{maxStack}");
            
            Id = id;
            Count = count;
            ItemInstanceId = ItemInstanceId.Create();
            _metaData = metaData;
        }
        
        public ItemStack(ItemId id, int count, ItemInstanceId instanceId, Dictionary<string, ItemStackMetaData> metaData) : this(id, count, metaData)
        {
            ItemInstanceId = instanceId;
        }
        
        public ItemProcessResult AddItem(IItemStack receiveItemStack)
        {
            var factory = InternalItemContext.ItemStackFactory;
            //加算するアイテムがnullならそのまま追加して返す
            if (receiveItemStack.GetType() == typeof(NullItemStack))
            {
                // インスタンスIDが同じだとベルトコンベアなどの輸送時に問題が生じるので、新しいインスタンスを生成する
                var newItem = factory.Create(Id, Count, _metaData);
                return new ItemProcessResult(newItem, factory.CreatEmpty());
            }
            
            // アイテムが同じでない場合は追加できない。何も変わらないので双方の個体をそのまま返す（詰まった搬出が毎tick試すため、ここで作り直すとGCを呼ぶ）
            // A different item cannot be added; nothing changes, so both instances are returned as they are (blocked outputs retry every tick, and recreating here feeds the GC)
            if (!Addable((ItemStack)receiveItemStack)) return new ItemProcessResult(this, receiveItemStack);
            
            
            // 有効なスタック同士でも合計はintを超えるため、上限分割までlongで保持する
            // Valid stacks can sum beyond int range, so keep the total as long until splitting at the limit
            var newCount = (long)receiveItemStack.Count + Count;
            var tmpStack = ItemStackLevelDataStore.Instance.GetMaxStack(Id);
            
            // 既に満杯なら1個も入らない。同じ理由で双方の個体をそのまま返す
            // An already full stack takes nothing; for the same reason both instances are returned as they are
            if (tmpStack <= Count) return new ItemProcessResult(this, receiveItemStack);
            
            //量が指定数より多かったらはみ出した分を返す
            if (tmpStack < newCount)
            {
                var tmpItem = factory.Create(Id, tmpStack, _metaData);
                var tmpReceive = factory.Create(Id, (int)(newCount - tmpStack), _metaData);
                
                return new ItemProcessResult(tmpItem, tmpReceive);
            }
            
            // 通常加算でも一致済みの属性を保つ
            // Preserve matching metadata on ordinary successful addition
            return new ItemProcessResult(factory.Create(Id, (int)newCount, _metaData), factory.CreatEmpty());
        }
        
        public IItemStack SubItem(int subCount)
        {
            var factory = InternalItemContext.ItemStackFactory;
            if (0 < Count - subCount) return factory.Create(Id, Count - subCount, _metaData);
            
            return factory.CreatEmpty();
        }
        
        public bool IsAllowedToAdd(IItemStack item)
        {
            var tmpStack = ItemStackLevelDataStore.Instance.GetMaxStack(Id);
            
            return (Id == item.Id || item.Id == ItemMaster.EmptyItemId) &&
                   item.Count + Count <= tmpStack;
        }
        
        public bool IsAllowedToAddWithRemain(IItemStack item)
        {
            return Id == item.Id || item.Id == ItemMaster.EmptyItemId;
        }
        
        public ItemStackMetaData GetMeta(string key)
        {
            return _metaData.GetValueOrDefault(key);
        }
        
        public bool TryGetMeta(string key, out ItemStackMetaData value)
        {
            return _metaData.TryGetValue(key, out value);
        }
        
        public IItemStack SetMeta(string key, ItemStackMetaData value)
        {
            var copiedMeta = new Dictionary<string, ItemStackMetaData>(_metaData)
            {
                [key] = value,
            };
            return new ItemStack(Id, Count, copiedMeta);
        }
        
        private bool Addable(ItemStack target)
        {
            return Id == target.Id && CompareMeta(target);
        }
        
        public override bool Equals(object? obj)
        {
            if (typeof(ItemStack) != obj?.GetType()) return false;
            var other = (ItemStack)obj;
            
            return Id == other.Id &&
                   Count == other.Count &&
                   CompareMeta(other);
        }
        
        private bool CompareMeta(ItemStack other)
        {
            if (_metaData.Count != other._metaData.Count) return false;
            
            foreach (var (key, value) in _metaData)
            {
                if (!other._metaData.TryGetValue(key, out var otherValue)) return false;
                if (!value.Equals(otherValue)) return false;
            }
            foreach (var (key, value) in other._metaData)
            {
                if (!_metaData.TryGetValue(key, out var otherValue)) return false;
                if (!value.Equals(otherValue)) return false;
            }
            
            return true;
        }
        
        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Count, ItemInstanceId);
        }
        
        public override string ToString()
        {
            return $"ID:{Id} Count:{Count}";
        }
    }
}
