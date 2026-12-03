using System;
using System.Collections.Generic;
using Core.Master;
using MessagePack;

namespace Server.Event.Notification
{
    public enum NotificationCategory
    {
        Achievement,
        OperationDenied,
        ItemEarned,
        SaveMigration,
    }

    [MessagePackObject]
    public class NotificationMessagePack
    {
        // Web側は別リテラルを持つので公開しない
        // The web keeps its own literal, so this stays private
        private const string ItemEarnedMessageId = "itemEarned.mined";

        // EventのMessagePackはProtocolMessagePackBaseを継承しない。Key(0)から開始
        // Event MessagePacks do not inherit ProtocolMessagePackBase; keys start at 0
        [Key(0)] public NotificationCategory Category { get; set; }
        [Key(1)] public string MessageId { get; set; }
        [Key(2)] public Dictionary<string, string> MessageParams { get; set; }
        [Key(3)] public ItemId ItemId { get; set; }
        [Key(4)] public int Count { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public NotificationMessagePack() { }

        // 生成はstatic factory経由のみ。カテゴリごとの必要フィールドを型で明示する
        // Construction goes through static factories so each category's required fields are explicit
        private NotificationMessagePack(NotificationCategory category, string messageId, Dictionary<string, string> messageParams, ItemId itemId, int count)
        {
            Category = category;
            MessageId = messageId;
            MessageParams = messageParams;
            ItemId = itemId;
            Count = count;
        }

        public static NotificationMessagePack CreateAchievement(string messageId, Dictionary<string, string> messageParams)
            => new(NotificationCategory.Achievement, messageId, messageParams, ItemMaster.EmptyItemId, 0);

        public static NotificationMessagePack CreateAchievementWithItem(string messageId, Dictionary<string, string> messageParams, ItemId itemId)
            => new(NotificationCategory.Achievement, messageId, messageParams, itemId, 0);

        public static NotificationMessagePack CreateOperationDenied(string messageId, Dictionary<string, string> messageParams)
            => new(NotificationCategory.OperationDenied, messageId, messageParams, ItemMaster.EmptyItemId, 0);

        // 0個獲得・アイテム無しの獲得は存在しない結果なので生成時点で弾く
        // A zero-count or item-less earn is not a representable result, so it is rejected at construction
        public static NotificationMessagePack CreateItemEarned(ItemId itemId, int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count), count, null);
            if (itemId == ItemMaster.EmptyItemId) throw new ArgumentException("itemId must not be empty", nameof(itemId));
            return new NotificationMessagePack(NotificationCategory.ItemEarned, ItemEarnedMessageId, new Dictionary<string, string>(), itemId, count);
        }

        // 接続直後の単一通知に計画の除外理由とマスタ欠損の件数をまとめる
        // Include plan rejection details and missing-master counts in the single join notice
        public static NotificationMessagePack CreatePartialSaveRestore(int blocks, int stacks, int research, IReadOnlyList<string> plans)
            => new(NotificationCategory.SaveMigration, "saveMigration.partialRestore",
                new Dictionary<string, string>
                {
                    ["blockCount"] = blocks.ToString(),
                    ["itemStackCount"] = stacks.ToString(),
                    ["researchCount"] = research.ToString(),
                    ["planCount"] = plans.Count.ToString(),
                    ["details"] = string.Join("\n", plans),
                }, ItemMaster.EmptyItemId, 0);

        // 除去件数はロード時に確定する3つの数。Web側が文言を持つのでIDと数だけを送る
        // The three counts settle at load time; only the id and the numbers travel since the web owns the wording
        public static NotificationMessagePack CreateSaveMigrationPruned(int removedBlockCount, int emptiedItemStackCount, int removedResearchCount)
            => new(NotificationCategory.SaveMigration, "saveMigration.missingMasterPruned",
                new Dictionary<string, string>
                {
                    ["blockCount"] = removedBlockCount.ToString(),
                    ["itemStackCount"] = emptiedItemStackCount.ToString(),
                    ["researchCount"] = removedResearchCount.ToString(),
                },
                ItemMaster.EmptyItemId, 0);
    }
}
