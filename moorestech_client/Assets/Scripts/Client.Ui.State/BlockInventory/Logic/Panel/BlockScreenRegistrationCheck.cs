using System;
using System.Text;
using Core.Master;
using Core.Master.Validator.Block.Screen;

namespace Client.Ui.State.BlockInventory.Logic.Panel
{
    /// <summary>
    /// マスタの全ブロックの画面名がクライアントに登録済みかを起動時に照合し、未登録があれば起動を止める
    /// Checks at startup that every block's screen name is registered on the client, stopping startup otherwise
    /// </summary>
    public static class BlockScreenRegistrationCheck
    {
        public static void Run()
        {
            // 未登録の画面名をブロック名ごと集める
            // Collect unregistered screen names together with their block names
            StringBuilder missing = null;
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data)
            {
                if (block.BlockScreen == BlockScreenIds.None || BlockComponentRegistry.IsRegistered(block.BlockScreen)) continue;
                missing ??= new StringBuilder();
                missing.Append($"\n  Block:{block.Name} blockScreen:{block.BlockScreen}");
            }

            // 1件でもあれば例外で初期化失敗の画面へ送る
            // Any miss throws so initialization shows the failure screen
            if (missing != null) throw new InvalidOperationException($"[BlockScreen] マスタの画面名がクライアントに登録されていない:{missing}");
        }
    }
}
