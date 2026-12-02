# サーバー要求失敗応答 Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** サーバーが要求の処理中に例外を出したら失敗の種類つきの応答を必ず返し、削除ツールはそれを拒否として扱って「この対象の撤去結果を確認中です」で止まらないようにする。

**Architecture:** サーバーの `PacketResponseCreator` が例外を捕まえたら、要求と同じ SequenceId の `RequestFailureResponseMessagePack`（専用 Tag・失敗の種類）を返す。クライアントの受信側は見出しの Tag で失敗応答を見分けて、待っている要求を `PacketWaitCompletionReason.RequestFailed` で完了させ、失敗の種類を `PacketExchangeResult<T>` に載せて呼び出し側へ返す。削除ツールの 5 種類の撤去（ブロック・レール・電線・歯車チェーン・列車車両）は、失敗の種類を翻訳文に写して拒否として完了する。

**Tech Stack:** Unity (C#), MessagePack, UniTask, UniRx, NUnit（uloop run-tests）, unityプレイ録画テスト

## Requirements

- R1 サーバーは要求の処理中に例外が出たら、要求と同じ SequenceId で失敗の応答を返す。受入: 未登録 Tag の要求と、`give <Test4のID> 230`（Test4 の上限 100）のコマンド要求で、`GetPacketResponse` の戻りが失敗応答 1 件になり、種類がそれぞれ `Unknown`・`ItemStackCountExceedsMaxStack`。
- R2 要求そのものが読めず SequenceId が分からないときは今どおりログだけで何も返さない。受入: 壊れたバイト列で戻りが空。
- R3 失敗の種類は `Unknown` と `ItemStackCountExceedsMaxStack` の 2 つ。後者は `ItemStack` が上限超えで投げる専用の例外型 `ItemStackCountExceedsMaxStackException` で見分ける。受入: 上限超えの `ItemStackFactory.Create` がこの型を投げる／分類器が型で種類を返す。
- R4 クライアントは失敗応答を受けたら、待っている要求を `RequestFailed` で即座に完了し、失敗の種類を呼び出し側へ渡す。期限なしの待ち（`GetFinalPacketResponse`）も同じく完了する。受入: 見出しの判定テスト・待ちの完了テスト。
- R5 削除ツールの撤去 5 種（ブロック・レール・電線・歯車チェーン・列車車両）は失敗応答を受けたら `Rejected` で完了し、理由は種類ごとの翻訳文（`ItemStackCountExceedsMaxStack` → `ui.delete.itemStackLimitExceeded`、`Unknown` → 既存 `ui.delete.unknownError`）。保留（Pending/Unconfirmed）に残らない。受入: 5 種それぞれのテスト。
- R6 撤去の途中で失敗した場合も拒否として扱うだけ（Undo に載せない・途中の変更は戻さない）。受入: R5 の Rejected で Undo 予約が完成しない既存挙動のまま（新規コード無し）。
- R7 削除ツール以外の操作は、失敗応答を受けると今のタイムアウトと同じく null／失敗扱いになるだけで、文言は変えない。`SpecialBlockResponseCodes.FromWait` は `RequestFailed` を既存の timeoutCode に写す（変更前はサーバー例外が 10 秒後の期限切れになり期限切れの文言が出ていたので、文言を変えない。例外にしない）。受入: 既存テスト＋FromWait の追加ケース。
- R8 通信が切れた等で応答が届かない場合の保留は変えない（ADR 0079 の期限なしの待ちはそのまま）。受入: `LateRemovalResponseTest` が通る。
- R9 実ゲームで、例外が起きる撤去を削除ツールで行うと理由が出て確認中で止まらない。受入: unityプレイ録画テスト（Task 5）。
- やらないこと: 撤去処理の巻き戻し（トランザクション化）／例外の説明文の画面表示／削除ツール以外の画面の文言追加／通信断の期限付け／セーブ形式の変更。

## Global Constraints

- AGENTS.md の全規約（1ファイル200行以下・1ディレクトリ10ファイルまで・日英2行コメント・`#region Internal` はメソッド内ローカル関数のみ・単純な getter/setter プロパティ禁止・デフォルト引数禁止・`Func<>` 禁止・partial 禁止・try-catch は外部境界のみ・.meta 手動作成禁止）
- 新しい翻訳キーは `Localization/localization.csv` に 1 行（列: `key,Source,english,japanese,german,korean`）。C# の `LocalizationKeys` はコンパイル時に生成される
- 出所の裁定: `docs/adr/0110-server-returns-failure-kind-on-request-exception.md` と `.decisions/2026-12-02-サーバーは処理失敗時に失敗の種類つき応答を必ず返し削除ツールは種類ごとの翻訳文で拒否として扱う.md`
- moorestech は PR 作成まで。マージしない

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反1件・修正1件 / 見出し判定のテストを既存 ProtocolPacketHeaderTest へ寄せた（注目点の例外型の置き場所も Core.Item.Interface へ移した）。死活表で使えなくなる操作なし
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強4・弱2・第3バケツ0 / 結果型を生成メソッド＋TryGetServerFailure に閉じ、特殊ブロックの失敗文言を ADR どおり期限切れと同じにした。残りは agent前提として判断記録へ（プレイヤーに見える差が無いため質問せず）

---

## 配置と前例

| # | 項目 | 配置先 | 機構 / 前例 |
|---|---|---|---|
| 1 | `ItemStackCountExceedsMaxStackException` | `moorestech_server/Assets/Scripts/Core.Item.Interface/ItemStackCountExceedsMaxStackException.cs`（Core.Item.Interface。外のアセンブリが型で見分ける公開契約なので、Server.Protocol が既に参照する Interface 側に置き参照を増やさない。前例 `ItemProcessResult`） | `ItemStack` の上限検査が投げる。`ArgumentOutOfRangeException` を継承し既存の `Assert.Throws<ArgumentOutOfRangeException>` 系の前提を壊さない |
| 2 | `RequestFailureKind` / `RequestFailureResponseMessagePack` / `RequestFailureClassifier` | `moorestech_server/Assets/Scripts/Server.Protocol/RequestFailure/`（Server.Protocol） | 前例 `Server.Protocol/EventStreamMessagePack.cs`（応答と並ぶ専用 Tag の envelope、`va:event`）。新 Tag `va:requestFailure` |
| 3 | `PacketResponseCreator.GetPacketResponse` の catch | 既存 | 例外時に失敗応答を組む |
| 4 | `ProtocolPacketHeader.IsRequestFailure` | 既存 `Client.Network/API/Exchange/ProtocolPacketHeader.cs` | 前例 `IsEventStream`（同じ Tag 比較） |
| 5 | `PacketWaitCompletionReason.RequestFailed` | 既存 enum | `Timeout`・`DeserializeFailed` と並ぶ非受信理由 |
| 6 | `PacketExchangeResult<TResponse>` / `PacketWaitResultDecoder` | `Client.Network/API/Exchange/`（新規 2・合計 6 ファイル） | 待ちの結果（応答・理由・失敗の種類）を 1 つに束ねる。`PacketExchangeManager.cs`（196 行）を 200 行以内に保つため復号を外へ出す |
| 7 | `RequestFailureDeleteReason` | `Client.Game/InGame/UI/UIState/State/DragDelete/Completion/`（合計 5 ファイル） | 失敗の種類→削除ツールの翻訳キー。前例 `BlockGameObjectChild.GetReason`（失敗理由→`LocalizationKeys.Ui.Delete.*`） |

## Task 1: サーバーが失敗の種類つき応答を返す

**Files:**
- Create: `moorestech_server/Assets/Scripts/Core.Item.Interface/ItemStackCountExceedsMaxStackException.cs`
- Modify: `moorestech_server/Assets/Scripts/Core.Item/Implementation/ItemStack.cs:22-23`
- Create: `moorestech_server/Assets/Scripts/Server.Protocol/RequestFailure/RequestFailureKind.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Protocol/RequestFailure/RequestFailureResponseMessagePack.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Protocol/RequestFailure/RequestFailureClassifier.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponseCreator.cs:92-128`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/RequestFailure/RequestFailureResponseTest.cs`
- Test（追従）: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/GetMapDataTerrainChunkTest.cs:113-136,158-162`

**Interfaces:**
- Produces:
  - `namespace Core.Item.Interface { public class ItemStackCountExceedsMaxStackException : System.ArgumentOutOfRangeException { public ItemStackCountExceedsMaxStackException(string message) } }`
  - `namespace Server.Protocol.RequestFailure { public enum RequestFailureKind { Unknown = 0, ItemStackCountExceedsMaxStack = 1 } }`
  - `namespace Server.Protocol.RequestFailure { [MessagePackObject] public class RequestFailureResponseMessagePack : ProtocolMessagePackBase { public const string ProtocolTag = "va:requestFailure"; [Key(2)] public RequestFailureKind Kind { get; set; } public RequestFailureResponseMessagePack(RequestFailureKind kind, int sequenceId) } }`
  - `namespace Server.Protocol.RequestFailure { public static class RequestFailureClassifier { public static RequestFailureKind Classify(System.Exception exception) } }`

- [x] **Step 1: テストを書く**

```csharp
using System;
using System.Linq;
using Core.Item.Interface;
using Core.Master;
using Game.Context;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Protocol.RequestFailure;
using System.Text.RegularExpressions;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Server.PacketTest.RequestFailure
{
    public class RequestFailureResponseTest
    {
        // Test4 の上限は 100（ConnectionLineRefundItemsTest と同じアイテム）
        // Test4 has a max stack of 100 (the same item as ConnectionLineRefundItemsTest)
        private static readonly Guid Stack100ItemGuid = Guid.Parse("00000000-0000-0000-1234-000000000004");

        [Test]
        public void 未登録の要求は種類Unknownの失敗応答を同じSequenceIdで返す()
        {
            var packet = CreatePacket();
            var request = MessagePackSerializer.Serialize(new ProtocolMessagePackBase { Tag = "va:notRegistered", SequenceId = 7 });
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            var response = ReadSingleFailure(packet.GetPacketResponse(request, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(1)));

            Assert.AreEqual(RequestFailureResponseMessagePack.ProtocolTag, response.Tag);
            Assert.AreEqual(7, response.SequenceId);
            Assert.AreEqual(RequestFailureKind.Unknown, response.Kind);
        }

        [Test]
        public void 上限超えのアイテム生成は種類ItemStackCountExceedsMaxStackの失敗応答を返す()
        {
            var packet = CreatePacket();
            var itemId = MasterHolder.ItemMaster.GetItemId(Stack100ItemGuid);
            var command = new SendCommandProtocol.SendCommandProtocolMessagePack($"give {itemId.AsPrimitive()} 230") { SequenceId = 9 };
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));

            var response = ReadSingleFailure(packet.GetPacketResponse(MessagePackSerializer.Serialize(command), Tests.Util.PlayerIdentity.BoundPacketContext.Bind(1)));

            Assert.AreEqual(9, response.SequenceId);
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, response.Kind);
        }

        [Test]
        public void 読めない要求は何も返さない()
        {
            var packet = CreatePacket();
            LogAssert.Expect(LogType.Error, new Regex("PacketResponseCreator Error"));
            Assert.AreEqual(0, packet.GetPacketResponse(new byte[] { 0xc1 }, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(1)).Count);
        }

        [Test]
        public void 上限超えのItemStack生成は専用の例外型を投げる()
        {
            CreatePacket();
            var itemId = MasterHolder.ItemMaster.GetItemId(Stack100ItemGuid);
            Assert.Throws<ItemStackCountExceedsMaxStackException>(() => ServerContext.ItemStackFactory.Create(itemId, 101));
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, RequestFailureClassifier.Classify(new ItemStackCountExceedsMaxStackException("x")));
            Assert.AreEqual(RequestFailureKind.Unknown, RequestFailureClassifier.Classify(new InvalidOperationException()));
        }

        private static PacketResponseCreator CreatePacket()
        {
            var (packet, _) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            return packet;
        }

        private static RequestFailureResponseMessagePack ReadSingleFailure(System.Collections.Generic.List<byte[]> responses)
        {
            Assert.AreEqual(1, responses.Count);
            return MessagePackSerializer.Deserialize<RequestFailureResponseMessagePack>(responses.Single());
        }
    }
}
```

実装者メモ: `MoorestechServerDIContainerGenerator().Create(...)` の戻り値の 1 要素目が `PacketResponseCreator` であることは `Tests/CombinedTest/Server/PacketTest/BlueprintProtocolTest.cs` の `packet` の取り方で確かめ、違えば同ファイルと同じ取り方に合わせる。`ItemId.AsPrimitive()` が無ければ `CommandProtocol` が `new ItemId(int.Parse(...))` で読む整数表現を出す既存メソッドを使う。

- [x] **Step 1b: 例外後の応答 0 件を固定している既存テストを追従させる**

`GetMapDataTerrainChunkTest` の 2 件（`範囲外のChunkIndexは空のチャンクを返さずエラーになる`・`templateワールドへのTerrainChunk要求は空のチャンクを返さずエラーになる`）は、例外後に応答 0 件を固定している。変更後は失敗応答が 1 件返るので、次のように直す。

- `SendTerrainChunkRequest`（158-162 行）を次に置き換える（using に `using Server.Protocol.RequestFailure;` を足す）:

```csharp
        // 例外になった要求には種類Unknownの失敗応答が1件だけ返る
        // A request that threw gets exactly one failure response of kind Unknown
        private static void AssertTerrainChunkRequestFailsWithUnknown(PacketResponseCreator packetResponseCreator, int chunkIndex)
        {
            var request = RequestMapDataMessagePack.CreateTerrainChunkRequest(chunkIndex);
            var responses = packetResponseCreator.GetPacketResponse(MessagePackSerializer.Serialize(request), Tests.Util.PlayerIdentity.BoundPacketContext.Bind(1));
            Assert.AreEqual(1, responses.Count);
            Assert.AreEqual(RequestFailureKind.Unknown, MessagePackSerializer.Deserialize<RequestFailureResponseMessagePack>(responses[0]).Kind);
        }
```

- 2 件の `Assert.AreEqual(0, SendTerrainChunkRequest(packetResponseCreator, X));` を `AssertTerrainChunkRequestFailsWithUnknown(packetResponseCreator, X);` に置き換え、直前のコメントを「パケット層はエラーログを出し、種類Unknownの失敗応答を返す」/「the packet layer logs the error and returns a failure response of kind Unknown」に直す（`LogAssert.Expect` はそのまま）。ファイルが 200 行以下であることを `wc -l` で確かめる。

- [x] **Step 2: 例外型を足し、ItemStack の上限検査で投げる**

`ItemStackCountExceedsMaxStackException.cs`:

```csharp
using System;

namespace Core.Item.Interface
{
    // スタック上限を超える個数でItemStackを作ろうとしたことを表す
    // Signals an attempt to build an ItemStack whose count exceeds the max stack
    public class ItemStackCountExceedsMaxStackException : ArgumentOutOfRangeException
    {
        public ItemStackCountExceedsMaxStackException(string message) : base(null, message)
        {
        }
    }
}
```

`ItemStack.cs` の 22-23 行を置き換える:

```csharp
            if (maxStack < count)
                throw new ItemStackCountExceedsMaxStackException($"アイテムスタック数の最大値を超えています ID:{id} Count:{count} MaxStack:{maxStack}");
```

- [x] **Step 3: 失敗の種類・応答・分類器を足す**

`RequestFailureKind.cs`:

```csharp
namespace Server.Protocol.RequestFailure
{
    // サーバーが要求を処理できなかった原因の種類。足すときは分類器とクライアントの翻訳キーを対で足す
    // Kinds of reasons the server failed a request; add the classifier case and the client localization key together
    public enum RequestFailureKind
    {
        Unknown = 0,
        ItemStackCountExceedsMaxStack = 1,
    }
}
```

`RequestFailureResponseMessagePack.cs`:

```csharp
using System;
using MessagePack;

namespace Server.Protocol.RequestFailure
{
    // 要求の処理中に例外が出たとき、その要求へ返す失敗の応答
    // The failure response returned to a request whose handling threw
    [MessagePackObject]
    public class RequestFailureResponseMessagePack : ProtocolMessagePackBase
    {
        public const string ProtocolTag = "va:requestFailure";

        [Key(2)] public RequestFailureKind Kind { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public RequestFailureResponseMessagePack() { }

        public RequestFailureResponseMessagePack(RequestFailureKind kind, int sequenceId)
        {
            Tag = ProtocolTag;
            SequenceId = sequenceId;
            Kind = kind;
        }
    }
}
```

`RequestFailureClassifier.cs`:

```csharp
using System;
using Core.Item.Interface;

namespace Server.Protocol.RequestFailure
{
    // 例外の型から失敗の種類を決める。想定外はUnknown
    // Decide the failure kind from the exception type; anything unexpected is Unknown
    public static class RequestFailureClassifier
    {
        public static RequestFailureKind Classify(Exception exception)
        {
            return exception switch
            {
                ItemStackCountExceedsMaxStackException => RequestFailureKind.ItemStackCountExceedsMaxStack,
                _ => RequestFailureKind.Unknown,
            };
        }
    }
}
```

`Server.Protocol.asmdef` は既に `Core.Item.Interface` を参照しているので asmdef は変えない。`ItemStack.cs` に `using Core.Item.Interface;` が無ければ足す。

- [x] **Step 4: PacketResponseCreator の catch で失敗応答を組む**

`GetPacketResponse` の 115-127 行を次に置き換える（try 本体は変えない）:

```csharp
            catch (Exception e)
            {
                // TODO ログ基盤
                // TODO logging infrastructure
                Debug.LogError($"PacketResponseCreator Error:{e.Message}\n{e.StackTrace}");

                // 要求が読めていれば失敗の種類を同じSequenceIdで返し、クライアントを待たせ続けない
                // When the request was read, return the failure kind on the same SequenceId so the client never waits forever
                // silent-ok: 要求自体が読めないとSequenceIdが無く返す先が無い / 直上のLogErrorで開発者がサーバーログで気づく
                if (request == null) return new List<byte[]>();
                var failure = new RequestFailureResponseMessagePack(RequestFailureClassifier.Classify(e), request.SequenceId);
                return new List<byte[]> { MessagePackSerializer.Serialize(failure) };
            }

            if (response == null) return new List<byte[]>();

            response.SequenceId = request.SequenceId;
            var responseBytes = MessagePackSerializer.Serialize(Convert.ChangeType(response, response.GetType()));

            return new List<byte[]> { responseBytes };
```

先頭の using に `using Server.Protocol.RequestFailure;` を足す。

- [x] **Step 5: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "RequestFailureResponseTest|GetMapDataTerrainChunkTest|ItemStack|SendCommand|PacketResponseCreator"`
Expected: ErrorCount 0 / 全 PASS

- [x] **Step 6: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Core.Item.Interface/ItemStackCountExceedsMaxStackException.cs moorestech_server/Assets/Scripts/Core.Item/Implementation/ItemStack.cs moorestech_server/Assets/Scripts/Server.Protocol/RequestFailure moorestech_server/Assets/Scripts/Server.Protocol/PacketResponseCreator.cs moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/RequestFailure moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/GetMapDataTerrainChunkTest.cs
git commit -m "サーバーは要求の処理中に例外が出たら失敗の種類つきの応答を同じSequenceIdで返す"
```

（Unity が生成した `.meta` も同じコミットに含める）

## Task 2: クライアントの通信層が失敗応答で待ちを完了し種類を渡す

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/Exchange/PacketWaitCompletionReason.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/Exchange/ProtocolPacketHeader.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Network/API/Exchange/PacketExchangeResult.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Network/API/Exchange/PacketWaitResultDecoder.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/PacketExchangeManager.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Commands/SpecialBlockResponseCodes.cs:17-24`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Network/RequestFailureWaitTest.cs`
- Test（ケース追加）: `moorestech_client/Assets/Scripts/Client.Tests/Network/ProtocolPacketHeaderTest.cs`
- Test（ケース追加）: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/BlockInventory/Special/Commands/SpecialBlockResponseCodesTest.cs`

**Interfaces:**
- Consumes: Task 1 の `RequestFailureResponseMessagePack`・`RequestFailureKind`
- Produces:
  - `PacketWaitCompletionReason.RequestFailed`（enum 末尾に追加）
  - `ProtocolPacketHeader.IsRequestFailure`（`public readonly bool`）
  - `namespace Client.Network.API { public readonly struct PacketExchangeResult<TResponse> where TResponse : ProtocolMessagePackBase { public readonly TResponse Response; public readonly PacketWaitCompletionReason Reason; public static PacketExchangeResult<TResponse> Received(TResponse response); public static PacketExchangeResult<TResponse> NotReceived(PacketWaitCompletionReason reason); public static PacketExchangeResult<TResponse> ServerFailed(RequestFailureKind kind); public bool TryGetServerFailure(out RequestFailureKind kind) } }`（コンストラクタは private。失敗の種類は `ServerFailed` で作った結果からだけ `TryGetServerFailure` で取り出せる。`NotReceived` に `Received`・`RequestFailed` を渡したら `ArgumentOutOfRangeException`）
  - `namespace Client.Network.API { public static class PacketWaitResultDecoder { public static PacketExchangeResult<TResponse> Decode<TResponse>(string requestTag, byte[] data, PacketWaitCompletionReason reason) } }`（Client.Network には `InternalsVisibleTo("Client.Tests")` が無く、テストから呼ぶため public）
  - `PacketExchangeManager.GetFinalPacketResponse<TResponse>(ProtocolMessagePackBase request, CancellationToken ct)` の戻り値を `UniTask<PacketExchangeResult<TResponse>>` に変える
  - `PacketExchangeManager.GetPacketResult<TResponse>(ProtocolMessagePackBase request, CancellationToken ct)` → `UniTask<PacketExchangeResult<TResponse>>`（共通の 10 秒期限）
  - `GetPacketResponse<TResponse>` と `GetPacketResponseWithReason<TResponse>` の公開形は変えない（中で `PacketExchangeResult` から取り出す）

- [x] **Step 1: テストを書く**

既存 `moorestech_client/Assets/Scripts/Client.Tests/Network/ProtocolPacketHeaderTest.cs`（見出し判定の専用テスト）の末尾に 2 件足す（using に `using Server.Protocol.PacketResponse;` と `using Server.Protocol.RequestFailure;` を足す）:

```csharp
        [Test]
        public void 失敗応答は失敗応答と判定されSequenceIdを読む()
        {
            var data = MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(RequestFailureKind.ItemStackCountExceedsMaxStack, 12));
            var header = ProtocolPacketHeader.Read(data);

            Assert.IsTrue(header.IsRequestFailure);
            Assert.IsFalse(header.IsEventStream);
            Assert.AreEqual(12, header.SequenceId);
        }

        [Test]
        public void 通常の応答とイベントは失敗応答と判定されない()
        {
            var response = MessagePackSerializer.Serialize(new RemoveBlockProtocol.RemoveBlockResponseMessagePack(true, RemoveBlockProtocol.RemoveBlockFailureReason.InventoryFull));
            var eventPush = MessagePackSerializer.Serialize(new EventStreamMessagePack(new EventMessagePack("va:event:test", new byte[] { 1 })));

            Assert.IsFalse(ProtocolPacketHeader.Read(response).IsRequestFailure);
            Assert.IsFalse(ProtocolPacketHeader.Read(eventPush).IsRequestFailure);
        }
```

`RequestFailureWaitTest.cs`（既存の `Client.Tests/Network/` に置く。復号だけを見る）:

```csharp
using Client.Network.API;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol.PacketResponse;
using Server.Protocol.RequestFailure;
using Tests.Module.TestMod;

namespace Client.Tests.Network
{
    public class RequestFailureWaitTest
    {
        [SetUp]
        public void SetUp()
        {
            // MessagePackの解決に要るサーバー依存を先に構築する
            // Build server dependencies MessagePack resolution relies on
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 失敗応答の復号は応答なし_RequestFailed_種類を返す()
        {
            var data = MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(RequestFailureKind.ItemStackCountExceedsMaxStack, 3));
            var result = PacketWaitResultDecoder.Decode<RemoveBlockProtocol.RemoveBlockResponseMessagePack>("va:removeBlock", data, PacketWaitCompletionReason.RequestFailed);
            Assert.IsNull(result.Response);
            Assert.AreEqual(PacketWaitCompletionReason.RequestFailed, result.Reason);
            Assert.IsTrue(result.TryGetServerFailure(out var kind));
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, kind);
        }

        [Test]
        public void 受信済みの復号は応答を返す()
        {
            var data = MessagePackSerializer.Serialize(new RemoveBlockProtocol.RemoveBlockResponseMessagePack(true, RemoveBlockProtocol.RemoveBlockFailureReason.InventoryFull));
            var result = PacketWaitResultDecoder.Decode<RemoveBlockProtocol.RemoveBlockResponseMessagePack>("va:removeBlock", data, PacketWaitCompletionReason.Received);
            Assert.IsTrue(result.Response.Success);
            Assert.AreEqual(PacketWaitCompletionReason.Received, result.Reason);
            Assert.IsFalse(result.TryGetServerFailure(out _));
        }
    }
}
```

`SpecialBlockResponseCodesTest.cs` に 1 行足す（既存の Timeout/DeserializeFailed の Assert の直後、同じ引数の形で）:

```csharp
            Assert.AreEqual("connect_timeout", SpecialBlockResponseCodes.FromWait(PacketWaitCompletionReason.RequestFailed, "connect_timeout", "connect_invalid_response").WireCode);
```



- [x] **Step 2: 理由・見出し・結果型・復号器を実装する**

`PacketWaitCompletionReason` の末尾に `RequestFailed,` を足し、直前に日英コメント `// サーバーが要求の処理に失敗したと応答した` / `// The server answered that it failed to handle the request` を置く。

`ProtocolPacketHeader.cs` を次の形にする（`IsEventStream` と同じ Tag 比較を 2 つの Tag に広げる）:

```csharp
using System;
using System.Text;
using MessagePack;
using Server.Protocol;
using Server.Protocol.RequestFailure;

namespace Client.Network.API
{
    // 受信パケット先頭のTag・SequenceIdだけを読み、本体の走査を省く
    // Reads only the leading Tag and SequenceId so the packet body is never walked
    public readonly struct ProtocolPacketHeader
    {
        private static readonly byte[] EventStreamTagUtf8 = Encoding.UTF8.GetBytes(EventStreamMessagePack.ProtocolTag);
        private static readonly byte[] RequestFailureTagUtf8 = Encoding.UTF8.GetBytes(RequestFailureResponseMessagePack.ProtocolTag);

        public readonly bool IsEventStream;
        public readonly bool IsRequestFailure;
        public readonly int SequenceId;

        private ProtocolPacketHeader(bool isEventStream, bool isRequestFailure, int sequenceId)
        {
            IsEventStream = isEventStream;
            IsRequestFailure = isRequestFailure;
            SequenceId = sequenceId;
        }

        public static ProtocolPacketHeader Read(byte[] data)
        {
            // ProtocolMessagePackBaseは配列形式で[0]=Tag, [1]=SequenceId
            // ProtocolMessagePackBase is array-encoded as [0]=Tag, [1]=SequenceId
            var reader = new MessagePackReader(new ReadOnlyMemory<byte>(data));
            reader.ReadArrayHeader();
            var (isEventStream, isRequestFailure) = ReadTagKind(ref reader);
            var sequenceId = reader.ReadInt32();
            return new ProtocolPacketHeader(isEventStream, isRequestFailure, sequenceId);

            #region Internal

            static (bool isEventStream, bool isRequestFailure) ReadTagKind(ref MessagePackReader tagReader)
            {
                // Tag文字列を確保せずUTF8のまま比較する
                // Compare the tag as raw UTF8 without allocating a string
                if (tagReader.TryReadNil()) return (false, false);
                if (tagReader.TryReadStringSpan(out var tagSpan)) return (tagSpan.SequenceEqual(EventStreamTagUtf8), tagSpan.SequenceEqual(RequestFailureTagUtf8));

                // 分割バッファ時のみ文字列化して比較する
                // Fall back to a string only when the buffer is not contiguous
                var tag = tagReader.ReadString();
                return (tag == EventStreamMessagePack.ProtocolTag, tag == RequestFailureResponseMessagePack.ProtocolTag);
            }

            #endregion
        }
    }
}
```

`PacketExchangeResult.cs`:

```csharp
using System;
using Server.Protocol;
using Server.Protocol.RequestFailure;

namespace Client.Network.API
{
    // 応答待ちの結果。受信・非受信・サーバー失敗の3通りを生成メソッドで作り分ける
    // The outcome of a response wait; factories build the received, not-received and server-failed cases
    public readonly struct PacketExchangeResult<TResponse> where TResponse : ProtocolMessagePackBase
    {
        public readonly TResponse Response;
        public readonly PacketWaitCompletionReason Reason;
        private readonly RequestFailureKind _serverFailureKind;

        private PacketExchangeResult(TResponse response, PacketWaitCompletionReason reason, RequestFailureKind serverFailureKind)
        {
            Response = response;
            Reason = reason;
            _serverFailureKind = serverFailureKind;
        }

        public static PacketExchangeResult<TResponse> Received(TResponse response)
        {
            return new PacketExchangeResult<TResponse>(response, PacketWaitCompletionReason.Received, default);
        }

        public static PacketExchangeResult<TResponse> NotReceived(PacketWaitCompletionReason reason)
        {
            // 受信とサーバー失敗は専用の生成メソッドでだけ作る
            // Received and server-failed results are built only through their own factories
            if (reason == PacketWaitCompletionReason.Received || reason == PacketWaitCompletionReason.RequestFailed) throw new ArgumentOutOfRangeException(nameof(reason), reason, "受信・サーバー失敗は専用の生成メソッドを使う");
            return new PacketExchangeResult<TResponse>(null, reason, default);
        }

        public static PacketExchangeResult<TResponse> ServerFailed(RequestFailureKind kind)
        {
            return new PacketExchangeResult<TResponse>(null, PacketWaitCompletionReason.RequestFailed, kind);
        }

        // サーバーが処理に失敗した結果のときだけ種類を渡す
        // Hand out the kind only when the server failed the request
        public bool TryGetServerFailure(out RequestFailureKind kind)
        {
            kind = _serverFailureKind;
            return Reason == PacketWaitCompletionReason.RequestFailed;
        }
    }
}
```

`PacketWaitResultDecoder.cs`（`PacketExchangeManager.WaitReceive` の 167-190 行の復号をここへ移し、失敗応答の分岐を足す）:

```csharp
using System;
using MessagePack;
using Server.Protocol;
using Server.Protocol.RequestFailure;
using UnityEngine;

namespace Client.Network.API
{
    // 待ちの完了理由と受信バイト列から、呼び出し元へ返す結果を作る
    // Build the caller-facing result from the wait's completion reason and received bytes
    public static class PacketWaitResultDecoder
    {
        public static PacketExchangeResult<TResponse> Decode<TResponse>(string requestTag, byte[] data, PacketWaitCompletionReason reason) where TResponse : ProtocolMessagePackBase
        {
            if (reason == PacketWaitCompletionReason.Timeout)
            {
                // サーバーが指定秒数以内に応答しなかった
                // The server did not respond within the requested timeout window
                Debug.Log($"Packet timed out. Tag:{requestTag}");
                return PacketExchangeResult<TResponse>.NotReceived(reason);
            }

            // サーバーが処理に失敗した要求は失敗の種類だけを返す
            // For a request the server failed to handle, return only the failure kind
            if (reason == PacketWaitCompletionReason.RequestFailed) return DecodeFailure();

            // 非受信理由を復号せず呼出元へ返す
            // Preserve non-receipt reasons for callers without decoding the payload
            if (reason != PacketWaitCompletionReason.Received) return PacketExchangeResult<TResponse>.NotReceived(reason);

            return DecodeResponse();

            #region Internal

            PacketExchangeResult<TResponse> DecodeFailure()
            {
                // 失敗応答自体が読めなくても、サーバーが失敗したことは見出しで確定しているので原因不明として返す
                // Even if the failure body is unreadable, the header already proves the server failed, so report an unknown cause
                var failure = Deserialize<RequestFailureResponseMessagePack>();
                var kind = failure == null ? RequestFailureKind.Unknown : failure.Kind;
                Debug.LogWarning($"[PacketExchange] server failed the request. Tag:{requestTag} Kind:{kind}");
                return PacketExchangeResult<TResponse>.ServerFailed(kind);
            }

            PacketExchangeResult<TResponse> DecodeResponse()
            {
                var deserialized = Deserialize<TResponse>();
                return deserialized == null ? PacketExchangeResult<TResponse>.NotReceived(PacketWaitCompletionReason.DeserializeFailed) : PacketExchangeResult<TResponse>.Received(deserialized);
            }

            T Deserialize<T>() where T : class
            {
                try
                {
                    return MessagePackSerializer.Deserialize<T>(data);
                }
                catch (Exception e)
                {
                    // 外部入力（サーバーからのバイト列）の復号境界。MessagePackは失敗を例外でしか伝えない
                    // External-input decode boundary for server bytes; MessagePack reports failure only via exceptions
                    Debug.LogError($"デシリアライズに失敗しました。Tag:{requestTag}\n{e.Message}\n{e.StackTrace}");
                    return null;
                }
            }

            #endregion
        }
    }
}
```

- [x] **Step 3: PacketExchangeManager を結果型へ寄せる**

1. `DispatchPacket` の 83 行を次に置き換える（イベントの分岐はそのまま）:

```csharp
                // サーバーの失敗応答は理由を分けて待ちへ渡す
                // Hand server failure responses to the waiter with a distinct reason
                var reason = header.IsRequestFailure ? PacketWaitCompletionReason.RequestFailed : PacketWaitCompletionReason.Received;
                _responseWaiters[sequence].WaitSubject.OnNext((data, reason));
```

2. 公開メソッド群（122-194 行）を次に置き換える:

```csharp
        // 従来互換: 成功時はレスポンス、失敗/タイムアウト時は null を返す
        // Backwards-compatible wrapper: returns the response on success, null otherwise
        [CanBeNull]
        public async UniTask<TResponse> GetPacketResponse<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            var result = await WaitResult<TResponse>(request, ct, (int)ResponseTimeout.TotalSeconds);
            return result.Response;
        }

        // UIの期限と独立して、同じsequenceの最終応答を保持する
        // Retain the final response for the same sequence independently of the UI deadline
        public UniTask<PacketExchangeResult<TResponse>> GetFinalPacketResponse<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            return WaitResult<TResponse>(request, ct, 0);
        }

        // 共通期限で待ち、サーバーの失敗の種類まで受け取る
        // Wait with the shared deadline and receive the server failure kind as well
        public UniTask<PacketExchangeResult<TResponse>> GetPacketResult<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            return WaitResult<TResponse>(request, ct, (int)ResponseTimeout.TotalSeconds);
        }

        // 完了理由が必要な呼び出し元向け（タイムアウトを区別したい場合に使う）
        // For callers that need to distinguish between timeout and other failures
        public UniTask<(TResponse response, PacketWaitCompletionReason reason)> GetPacketResponseWithReason<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            return GetPacketResponseWithReason<TResponse>(request, ct, (int)ResponseTimeout.TotalSeconds);
        }

        public async UniTask<(TResponse response, PacketWaitCompletionReason reason)> GetPacketResponseWithReason<TResponse>(ProtocolMessagePackBase request, CancellationToken ct, int timeoutSeconds) where TResponse : ProtocolMessagePackBase
        {
            var result = await WaitResult<TResponse>(request, ct, timeoutSeconds);
            return (result.Response, result.Reason);
        }

        private async UniTask<PacketExchangeResult<TResponse>> WaitResult<TResponse>(ProtocolMessagePackBase request, CancellationToken ct, int timeoutSeconds) where TResponse : ProtocolMessagePackBase
        {
            // 送信してから同じsequenceの待ちを登録し、完了理由ごとに復号する
            // Send, register the wait for the same sequence, then decode per completion reason
            _sequenceId++;
            request.SequenceId = _sequenceId;
            _packetSender.Send(request);

            var responseWaiter = new ResponseWaiter(new Subject<(byte[] data, PacketWaitCompletionReason reason)>(), timeoutSeconds);
            _responseWaiters.Add(_sequenceId, responseWaiter);
            var (data, reason) = await responseWaiter.WaitSubject.ToUniTask(true, ct);
            return PacketWaitResultDecoder.Decode<TResponse>(request.Tag, data, reason);
        }
```

不要になった using（`MessagePack` 等）はコンパイル警告を見て外す。ファイルが 200 行以下であることを `wc -l` で確かめる。

- [x] **Step 4: SpecialBlockResponseCodes.FromWait に RequestFailed を足す**

`Timeout`・`DeserializeFailed` の行の直後に足す:

```csharp
                // サーバー失敗は従来どおり期限切れと同じ文言にする（ADR 0110 agent前提7）
                // A server failure keeps the same wording as a timeout, as before (ADR 0110 agent premise 7)
                PacketWaitCompletionReason.RequestFailed => SpecialBlockRequestOutcome.Failed(timeoutCode),
```

- [x] **Step 5: Task 3 へ続ける（ここではコンパイル・コミットしない）**

`GetFinalPacketResponse` の戻り値変更で呼び出し側（Task 3 の対象）が未追従のため、この時点ではコンパイルが通らない。Task 2 と Task 3 は 1 つのコミットにまとめる。コンパイル・テスト・コミットは Task 3 の Step 6〜7 で両タスク分をまとめて行う。

## Task 3: 削除ツールが失敗応答を種類ごとの理由つき拒否にする

**Files:**
- Modify: `Localization/localization.csv`（`ui.delete.unknownError` の行の直後に 1 行）
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/State/DragDelete/Completion/RequestFailureDeleteReason.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/Requests/BlockRequestApi.cs:34-41`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/Requests/Removal/RemovalRequestApi.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/Requests/Removal/ITrainCarRemovalSender.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Block/BlockGameObjectChild.cs:98-121`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/RailGraph/DeleteTargetRail.cs:109-125`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/ElectricWire/ElectricWireLineCommands.cs:20-28`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/GearPole/GearChainLineCommands.cs:20-28`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Entity/Removal/TrainCarRemovalRequests.cs:43-66`
- Test（追従）: `moorestech_client/Assets/Scripts/Client.Tests/UIState/DragDelete/Completion/LateRemovalResponseTest.cs`
- Test（追従）: `moorestech_client/Assets/Scripts/Client.Tests/UIState/DragDelete/Completion/TrainCarRemovalRequestsTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/UIState/DragDelete/Completion/RequestFailureRemovalTest.cs`

**Interfaces:**
- Consumes: Task 2 の `PacketExchangeResult<T>`・`PacketWaitCompletionReason.RequestFailed`・`GetFinalPacketResponse`（新しい戻り値）・`GetPacketResult`、Task 1 の `RequestFailureKind`・`RequestFailureResponseMessagePack`
- Produces:
  - 翻訳キー `ui.delete.itemStackLimitExceeded`（C# では `LocalizationKeys.Ui.Delete.ItemStackLimitExceeded`）
  - `namespace Client.Game.InGame.UI.UIState.State.DragDelete.Completion { internal static class RequestFailureDeleteReason { internal static LocalizationKey ToLocalizationKey(RequestFailureKind kind) } }`
  - `BlockRequestApi.BlockRemoveIfInstanceAwaitFinal(...)` → `UniTask<PacketExchangeResult<RemoveBlockProtocol.RemoveBlockResponseMessagePack>>`
  - `RemovalRequestApi.DisconnectRail/DisconnectElectricWire/DisconnectGearChain` → `UniTask<PacketExchangeResult<各応答型>>`
  - `ITrainCarRemovalSender.RemoveTrain(...)` → `UniTask<PacketExchangeResult<RemoveTrainCarProtocol.RemoveTrainCarResponseMessagePack>>`

- [x] **Step 1: 翻訳キーを足す**

`Localization/localization.csv` の `ui.delete.unknownError,...` の行の直後に:

```
ui.delete.itemStackLimitExceeded,The number of items to return exceeds one stack's limit.,The number of items to return exceeds one stack's limit.,返却するアイテムの数が1スタックの上限を超えたため撤去できませんでした。,Die Anzahl der zurückzugebenden Gegenstände überschreitet das Stapellimit.,반환할 아이템 수가 한 묶음의 상한을 넘어 철거할 수 없습니다.
```

- [x] **Step 2: 失敗の種類→翻訳キーを足す**

`RequestFailureDeleteReason.cs`:

```csharp
using Mooresmaster.Localization.Generated;
using Server.Protocol.RequestFailure;

namespace Client.Game.InGame.UI.UIState.State.DragDelete.Completion
{
    // サーバーの失敗の種類を削除ツールの拒否理由へ写す。種類を足したら翻訳キーも足す
    // Map the server failure kind to the delete tool's denial reason; add a key whenever a kind is added
    internal static class RequestFailureDeleteReason
    {
        internal static LocalizationKey ToLocalizationKey(RequestFailureKind kind)
        {
            return kind switch
            {
                RequestFailureKind.ItemStackCountExceedsMaxStack => LocalizationKeys.Ui.Delete.ItemStackLimitExceeded,
                _ => LocalizationKeys.Ui.Delete.UnknownError,
            };
        }
    }
}
```

（`LocalizationKey` の名前空間は `BlockGameObjectChild.cs` の using に合わせる）

- [x] **Step 3: 要求 API の戻り値を結果型へ変える**

`BlockRequestApi.BlockRemoveIfInstanceAwaitFinal`:

```csharp
        // 削除ツールは表示期限後も同一個体への最終応答を待つ
        // The delete tool awaits the final instance response beyond its UI deadline
        public UniTask<PacketExchangeResult<RemoveBlockProtocol.RemoveBlockResponseMessagePack>> BlockRemoveIfInstanceAwaitFinal(
            Vector3Int pos, BlockInstanceId expectedInstanceId, CancellationToken ct)
        {
            var request = new RemoveBlockProtocol.RemoveBlockProtocolMessagePack(pos, expectedInstanceId);
            return _packetExchangeManager.GetFinalPacketResponse<RemoveBlockProtocol.RemoveBlockResponseMessagePack>(request, ct);
        }
```

`RemovalRequestApi` の 3 メソッドの戻り値をそれぞれ `UniTask<PacketExchangeResult<RailConnectionEditProtocol.ResponseRailConnectionEditMessagePack>>`・`UniTask<PacketExchangeResult<ElectricWireDisconnectProtocol.ElectricWireDisconnectResponse>>`・`UniTask<PacketExchangeResult<GearChainConnectionEditProtocol.GearChainConnectionEditResponse>>` に変える（本体は `GetFinalPacketResponse` を返すまま）。`RemoveTrain` は:

```csharp
        // 応答喪失で車両が永久に撤去待ちにならないよう、期限付きで待つ
        // Wait with the shared deadline so a lost response never leaves a car pending forever
        public UniTask<PacketExchangeResult<RemoveTrainCarProtocol.RemoveTrainCarResponseMessagePack>> RemoveTrain(TrainCarInstanceId id, CancellationToken ct)
        {
            var request = new RemoveTrainCarProtocol.RemoveTrainCarRequestMessagePack(id.AsPrimitive());
            return _exchange.GetPacketResult<RemoveTrainCarProtocol.RemoveTrainCarResponseMessagePack>(request, ct);
        }
```

`ITrainCarRemovalSender.RemoveTrain` の宣言も同じ戻り値に変える。

- [x] **Step 4: 撤去 5 種で失敗応答を拒否にする**

`BlockGameObjectChild.DeleteAsync`（105-113 行）:

```csharp
            var result = await ClientContext.VanillaApi.Response.Block.BlockRemoveIfInstanceAwaitFinal(
                block.BlockPosInfo.OriginalPos, block.BlockInstanceId, Application.exitCancellationToken);
            _isDeleteRequesting = false;

            // サーバーが処理に失敗したら種類ごとの理由で拒否し、保留に残さない
            // When the server failed the request, deny with the kind's reason instead of leaving it pending
            if (result.TryGetServerFailure(out var failureKind))
            {
                var failedReason = RequestFailureDeleteReason.ToLocalizationKey(failureKind);
                Debug.LogWarning($"[Delete] server failed the removal ({failureKind}): {key}");
                _removeDeniedReason = failedReason;
                _removeDeniedReasonUntil = Time.time + RemoveDeniedReasonDisplaySeconds;
                _deleteCompleted.OnNext(new DeleteCompletion(key, DeleteCompletionKind.Rejected, failedReason));
                return;
            }

            var response = result.Response;
            if (response == null)
            {
                Debug.LogWarning($"[Delete] block result unconfirmed: {key}");
                _deleteCompleted.OnNext(new DeleteCompletion(key, DeleteCompletionKind.Unconfirmed, LocalizationKeys.Ui.Delete.UnknownError));
                return;
            }
```

（114 行以降は変えない。200 行以下を確かめる）

`DeleteTargetRail`（111-123 行）: `var result = await ...DisconnectRail(...)`、`var response = result.Response;` とし、`kind` と `reason` を次で決める:

```csharp
            var result = await ClientContext.VanillaApi.Response.Removal.DisconnectRail(fromNode.NodeId, fromNode.NodeGuid, toNode.NodeId, toNode.NodeGuid, Application.exitCancellationToken);
            var response = result.Response;
            // サーバーが処理に失敗したら種類ごとの理由で拒否し、保留に残さない
            // When the server failed the request, deny with the kind's reason instead of leaving it pending
            var serverFailed = result.TryGetServerFailure(out var failureKind);
            var kind = serverFailed ? DeleteCompletionKind.Rejected : response == null ? DeleteCompletionKind.Unconfirmed : response.Success ? DeleteCompletionKind.Succeeded : DeleteCompletionKind.Rejected;
            LocalizationKey? reason = kind == DeleteCompletionKind.Succeeded ? null : serverFailed ? RequestFailureDeleteReason.ToLocalizationKey(failureKind) : LocalizationKeys.Ui.Delete.UnknownError;
            if (!serverFailed && response != null && !response.Success)
            {
                // 既存の switch（118-122 行）をそのまま残す
            }
```

`ElectricWireLineCommands`（22-23 行）:

```csharp
            var result = await ClientContext.VanillaApi.Response.Removal.DisconnectElectricWire(posA, posB, Application.exitCancellationToken);
            // サーバーが処理に失敗したら種類ごとの理由で拒否し、保留に残さない
            // When the server failed the request, deny with the kind's reason instead of leaving it pending
            if (result.TryGetServerFailure(out var failureKind)) return new DeleteCompletion(key, DeleteCompletionKind.Rejected, RequestFailureDeleteReason.ToLocalizationKey(failureKind));
            var response = result.Response;
            if (response == null) return new DeleteCompletion(key, DeleteCompletionKind.Unconfirmed, LocalizationKeys.Ui.Delete.UnknownError);
```

`GearChainLineCommands`（22-23 行）も同じ形（`DisconnectGearChain`）。

`TrainCarRemovalRequests.AwaitResponse`（45-54 行）:

```csharp
                var result = await _sender.RemoveTrain(id, Application.exitCancellationToken);
                var response = result.Response;

                // サーバーが処理に失敗したら種類ごとの理由で拒否する
                // When the server failed the request, deny with the kind's reason
                if (result.TryGetServerFailure(out var failureKind))
                {
                    Debug.LogWarning($"[TrainDelete] server failed the removal ({failureKind}): {id}");
                    Complete(DeleteCompletionKind.Rejected, RequestFailureDeleteReason.ToLocalizationKey(failureKind));
                    return;
                }

                // 未確認は削除UIが保留扱いで車両を再選択不能にするため、期限切れ・復号失敗は不明な拒否で閉じる
                // Unconfirmed keeps the car unselectable in the delete UI, so close timeouts and decode failures as unknown denials
                if (response == null)
                {
                    Debug.LogWarning($"[TrainDelete] no usable response ({result.Reason}); closing as rejected: {id}");
                    Complete(DeleteCompletionKind.Rejected, LocalizationKeys.Ui.Delete.UnknownError);
                    return;
                }
```

各ファイルに必要な using（`Client.Network.API`・`Client.Game.InGame.UI.UIState.State.DragDelete.Completion`）を足す。

- [x] **Step 5: 既存テストを追従させ、新しいテストを書く**

`LateRemovalResponseTest.Send` の 4 行を `.Response.Success` / `.Response.IsSuccess` に変える（例: `(await api.Response.Block.BlockRemoveIfInstanceAwaitFinal(...)).Response.Success`）。

`TrainCarRemovalRequestsTest`: `Sender` の `_responses` を `UniTaskCompletionSource<PacketExchangeResult<RemoveTrainCarResponseMessagePack>>` に、`RemoveTrain` の戻り値を `UniTask<PacketExchangeResult<RemoveTrainCarResponseMessagePack>>` に、`Respond` の引数を `PacketExchangeResult<RemoveTrainCarResponseMessagePack>` に変える。`Response(...)` ヘルパーは `PacketExchangeResult<RemoveTrainCarResponseMessagePack>.Received(new RemoveTrainCarResponseMessagePack(isSuccess, reason))` を返す。56 行の `sender.Respond(0, (null, PacketWaitCompletionReason.Timeout));` の応答は `PacketExchangeResult<RemoveTrainCarResponseMessagePack>.NotReceived(PacketWaitCompletionReason.Timeout)`。さらに 1 ケース足す（既存の Timeout ケースと同じ組み立てで、応答だけを差し替える）:

```csharp
        [Test]
        public void サーバーの失敗応答は種類ごとの理由で拒否する()
        {
            var (service, sender) = CreateService(100);
            var results = Track(service, 100);

            // サーバーが処理に失敗した撤去は、失敗の種類の理由で拒否として閉じる
            // A removal the server failed closes as a denial carrying the failure kind's reason
            sender.Respond(0, PacketExchangeResult<RemoveTrainCarResponseMessagePack>.ServerFailed(RequestFailureKind.ItemStackCountExceedsMaxStack));
            AssertFinal(results, DeleteCompletionKind.Rejected, LocalizationKeys.Ui.Delete.ItemStackLimitExceeded);
        }
```

using に `using Server.Protocol.RequestFailure;` を足す。

`RequestFailureRemovalTest.cs`（`LateRemovalResponseTest` と同じ `PlacementPacketCapture` で 4 種の本番要求口を通す）:

```csharp
using System;
using System.Linq;
using System.Threading;
using Client.Network.API;
using Client.Tests.PlaceSystem.TrainCostIntegration;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using MessagePack;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol.RequestFailure;
using Tests.Module.TestMod;
using UnityEngine;

namespace Client.Tests.UIState.DragDelete.Completion
{
    public class RequestFailureRemovalTest
    {
        [SetUp]
        public void SetUp()
        {
            // 通信APIが参照するサーバー依存を先に構築する
            // Initialize server dependencies before constructing the network API
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void 期限なしの撤去待ちもサーバーの失敗応答で完了し種類を受け取る(int kind)
        {
            using var capture = new PlacementPacketCapture();
            var result = Send(capture.Api, kind);
            var waiter = capture.Waiters.Single().Value;
            Assert.AreEqual(UniTaskStatus.Pending, result.Status);

            // 受信ループが失敗応答の見出しで渡すのと同じ理由・バイト列を渡す
            // Deliver the same reason and bytes the receive loop hands over for a failure header
            var data = MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(RequestFailureKind.ItemStackCountExceedsMaxStack, capture.Waiters.Single().Key));
            Assert.IsTrue(ProtocolPacketHeader.Read(data).IsRequestFailure);
            waiter.WaitSubject.OnNext((data, PacketWaitCompletionReason.RequestFailed));

            var (reason, failureKind) = result.GetAwaiter().GetResult();
            Assert.AreEqual(PacketWaitCompletionReason.RequestFailed, reason);
            Assert.AreEqual(RequestFailureKind.ItemStackCountExceedsMaxStack, failureKind);
        }

        private static async UniTask<(PacketWaitCompletionReason, RequestFailureKind)> Send(VanillaApi api, int kind)
        {
            // 4つのproduction要求口を直接通す
            // Exercise all four production request APIs
            switch (kind)
            {
                case 0: { var r = await api.Response.Block.BlockRemoveIfInstanceAwaitFinal(Vector3Int.zero, new BlockInstanceId(1), CancellationToken.None); r.TryGetServerFailure(out var k); return (r.Reason, k); }
                case 1: { var r = await api.Response.Removal.DisconnectRail(0, Guid.NewGuid(), 1, Guid.NewGuid(), CancellationToken.None); r.TryGetServerFailure(out var k); return (r.Reason, k); }
                case 2: { var r = await api.Response.Removal.DisconnectElectricWire(Vector3Int.zero, Vector3Int.one, CancellationToken.None); r.TryGetServerFailure(out var k); return (r.Reason, k); }
                case 3: { var r = await api.Response.Removal.DisconnectGearChain(Vector3Int.zero, Vector3Int.one, CancellationToken.None); r.TryGetServerFailure(out var k); return (r.Reason, k); }
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }
    }
}
```

`RequestFailureDeleteReason` の写像は `TrainCarRemovalRequestsTest` の追加ケースと、Task 5 の録画テストで固定する。

- [x] **Step 6: コンパイルしテストを実行して通ることを確認する**（Task 2 の分もここでまとめて確かめる）

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "RequestFailure|ProtocolPacketHeaderTest|LateRemoval|TrainCarRemovalRequestsTest|PendingBoxTarget|LateRemovalUndo|SpecialBlockResponseCodesTest|SpaceElevatorConnectResponseDecodeTest|VanillaSpecialBlockRequestSender|TrainPlatformEditModelTest"`
Expected: ErrorCount 0 / 全 PASS

- [x] **Step 7: コミットする**（Task 2 と Task 3 をまとめた 1 コミット）

```bash
git add Localization/localization.csv moorestech_client/Assets/Scripts/Client.Game moorestech_client/Assets/Scripts/Client.Network moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Commands/SpecialBlockResponseCodes.cs moorestech_client/Assets/Scripts/Client.Tests/Network moorestech_client/Assets/Scripts/Client.Tests/Ui/State/BlockInventory/Special/Commands/SpecialBlockResponseCodesTest.cs moorestech_client/Assets/Scripts/Client.Tests/UIState/DragDelete/Completion moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs
git commit -m "クライアントは失敗応答を見出しで見分けて待ちを完了し、削除ツールの撤去5種は失敗の種類ごとの理由つき拒否にして保留に残さない"
```

（`_CompileRequester.cs` は翻訳の再生成で変わったときだけ含める）

## Task 4: 既存テストの全体確認

- [x] **Step 1: 通信・削除・プロトコル周りを広く回す**

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "PacketTest|DragDelete|Client.Tests.Network|PacketExchange|Removal|Special" --timeout-seconds 1500`
Expected: 全 PASS。落ちたら原因を直してから Task 1〜3 の該当コミットへ追加コミットする。

## Task 5: unityプレイ録画テスト（削除ツールで失敗理由が出て保留にならない）

ランタイム挙動（削除ツールの表示と状態）に触れるので必須。

**Files:**
- Scenario（gitignore 下に置きコミットしない）: `moorestech_client/PlaytestResults/scratch/delete-server-failure-reason.cs`

前提: このブランチの土台（origin/master fb27356212）には PR #1724（建設コスト返却の分割）が入っていないため、核融合炉の撤去はサーバーで `ItemStackCountExceedsMaxStackException` を出す。PR #1724 が先に master へ入っていたら、このシナリオでは例外が起きないので、同 PR を含まない土台で撮った結果を証拠にする（このシナリオは土台依存の一回限りの証拠なのでコミットしない）。

- [x] **Step 1: シナリオを書く**

PR #1724 の `.agents/skills/unity-playmode-recorded-playtest/scenarios/building/delete-tool/delete-over-maxstack-cost-block.cs`（`git show origin/fix/construction-refund-split-maxstack:<そのパス>` で取れる）を写し、F を押し続けた後の検査を次に差し替える:

```csharp
    // サーバーは返却生成で失敗するので、撤去されず理由つきで拒否され、保留が残らない
    // The server fails while building the refund, so the removal is denied with a reason and nothing stays pending
    SemanticInput.KeyDown(Key.F);
    try
    {
        await p.Until(() => HasTooltipLine(LocalizationKeys.Ui.Delete.ItemStackLimitExceeded) &&
                            HasTooltipLine(LocalizationKeys.Ui.Tooltip.DeleteResultRejected),
            10f, "スタック上限の理由と撤去の拒否が表示される");
    }
    finally { SemanticInput.KeyUp(Key.F); }
    p.Assert(ReadRequiredTooltipCount(LocalizationKeys.Ui.Tooltip.DeleteResultRejected) == 1, "撤去が1件拒否される");
    p.Assert(p.GetBlock(origin) != null, "核融合炉は撤去されない");
    p.Assert(!HasTooltipLine(LocalizationKeys.Ui.Tooltip.DeleteRequestPending), "対象の撤去確認中の表示が消える");
    p.Assert(!HasTooltipLine(LocalizationKeys.Ui.Tooltip.DeleteResultPending), "撤去結果待ちの件数が残らない");
    p.Assert(!HasTooltipLine(LocalizationKeys.Ui.Tooltip.DeleteResultUnconfirmed), "撤去結果未確認の件数が残らない");
    await p.Screenshot("03-denied-with-reason");
```

（`HasTooltipLine` は翻訳前のキーを検査する。ツールチップが出る位置に照準を保ち、解決された訳文を録画とスクショで目視する）

- [x] **Step 2: 実行して result.json を確かめる**

```bash
uloop control-play-mode --project-path ./moorestech_client --action stop
.claude/skills/unity-playmode-recorded-playtest/scripts/run-scenario.sh ./moorestech_client "$PWD/moorestech_client/PlaytestResults/scratch/delete-server-failure-reason.cs"
```

Expected: `"Success": true`、全アサーション合格、`recording.mp4` と `03-denied-with-reason.png` に理由の文言が写る。

## Task 6: 全ブランチレビュー

- [x] 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）。レビュー指摘の反映がソースの判定経路・条件式に触れたら Task 5 を反映後のバイナリで撮り直す。

## Task 7: PR 作成

- [ ] セッション終了可能状態にすること: pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする（解消の実作業はpr-create経由でopus subagentに委譲される）。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。PR 本文の先頭行は報告ページ `https://review.moores.tech/pr/<N>/report/` の h1（Mac mini の環境ローカル規約）。Task 5 の録画とスクショを載せる。

## 判断記録（ADR）

- 設計 ADR: `docs/adr/0110-server-returns-failure-kind-on-request-exception.md`（ユーザー裁定 3 件・agent前提 8 件）
- `.decisions/2026-12-02-サーバーは処理失敗時に失敗の種類つき応答を必ず返し削除ツールは種類ごとの翻訳文で拒否として扱う.md`
- planning 中の判断（agent前提）:
  - 撤去 5 種のうち列車車両も対象に含める（ADR の「削除ツールはそれを拒否として扱う」「原因の種類ごとに翻訳文」を削除ツールの全撤去に字義どおり適用）。列車は応答待ちが期限付きの別経路なので `GetPacketResult` を足して種類を受け取る。
  - `GetPacketResponse`/`GetPacketResponseWithReason` の公開形は変えず、期限なしの `GetFinalPacketResponse` だけ戻り値を結果型へ変える（呼び出し元は撤去 4 種だけ）。
  - `SpecialBlockResponseCodes.FromWait` は `RequestFailed` を既存の timeoutCode に写す（ADR agent前提 7「今のタイムアウトと同じ」: 変更前はサーバー例外が期限切れとして期限切れの文言を出していたため。新しい理由値で `switch` が例外になるのも防ぐ。型の検査 7-1 で invalidResponseCode から修正）。
  - `InventoryQueryApi` は非受信を `DeserializeFailed` に畳んでいる既存挙動のまま（文言を変えない範囲。`RequestFailed` もそこへ入る）。
  - 録画シナリオは土台に PR #1724 が無いことに依存する一回限りの証拠なのでコミットしない。
  - 見出し判定のテストは既存 `Client.Tests/Network/ProtocolPacketHeaderTest.cs` に足し、復号のテストだけ同じディレクトリの `RequestFailureWaitTest.cs` に置く（配置検査 V1 で修正）。
  - `ItemStackCountExceedsMaxStackException` は `Core.Item.Interface` に置く（外のアセンブリが型で見分ける公開契約。Server.Protocol の asmdef 参照を増やさない。配置検査の注目点を採用）。
- 対象ファイルごとの判断（agent前提。根拠は ADR 0110 の agent前提 1〜8）:
  - `RequestFailureKind.cs`: 失敗の種類は Unknown と ItemStackCountExceedsMaxStack の 2 値から始める（実際に起きた原因だけを種類にする）。
  - `RequestFailureResponseMessagePack.cs`: 失敗応答は専用 Tag `va:requestFailure` の 1 種で返し、各プロトコルの応答型は変えない（前例 `EventStreamMessagePack` の専用 Tag envelope）。
  - `RequestFailureClassifier.cs`: 例外の型で種類を決め、想定外は Unknown（例外の説明文は画面へ出さない裁定）。
  - `PacketResponseCreator.cs`: catch で要求が読めていれば同じ SequenceId で失敗応答を返し、読めなければ今どおりログのみ。LogError は残す。
  - `PacketWaitCompletionReason.cs`: 非受信理由に RequestFailed を足す（Timeout・DeserializeFailed と並べる）。
  - `ProtocolPacketHeader.cs`: 失敗応答の判定を IsEventStream と同じ Tag 比較で足す。
  - `PacketExchangeResult.cs`: 応答・理由・失敗の種類を 1 つの結果型に束ね、削除ツールへ種類を渡す。
  - `PacketWaitResultDecoder.cs`: 復号を PacketExchangeManager から外へ出す（200 行制限と、失敗応答の分岐を 1 か所にまとめるため）。
  - `PacketExchangeManager.cs`: 受信の振り分けで失敗応答を RequestFailed にし、期限なしの待ちも同じく完了させる。GetPacketResponse / GetPacketResponseWithReason の公開形は変えない。
  - `BlockRequestApi.cs` / `RemovalRequestApi.cs` / `ITrainCarRemovalSender.cs`: 撤去 5 種の要求口の戻り値を結果型へ変え、削除ツールが失敗の種類を受け取れるようにする（呼び出し元は削除ツールとテストだけ）。
- 設計検査（Phase 2.6）への対応（agent前提。いずれもプレイヤーに見える差が無いので質問していない）:
  - 5-A/5-B（結果型に null と「意味を持たない欄」が同居）: `PacketExchangeResult` を private コンストラクタ＋`Received`/`NotReceived`/`ServerFailed` の生成メソッドにし、失敗の種類は `TryGetServerFailure` でだけ取り出す形へ直した。失敗応答の本体が読めないときも見出しでサーバー失敗は確定しているので `ServerFailed(Unknown)`（原因不明）にする（読めない＝DeserializeFailed にすると削除ツールが保留に戻り、今回の不具合を再発させるため）。
  - 5-G（クライアントも使う契約型を Server.Protocol に置く）: 問いの Yes（Interface 層へ移す）は採らない。クライアントが受け取る応答型はすべて Server.Protocol に置かれ、クライアントがそれを参照する作り（前例 `EventStreamMessagePack` と全プロトコルの応答型）で、1 種だけ別の層へ置くと前例から外れるため。
  - 検査7-1（ADR agent前提7「今のタイムアウトと同じ」との食い違い）: `FromWait` は timeoutCode に写すよう直した（文言が変更前と同じになる）。`WorldQueryApi.GetMapData` は `RequestFailed` で再送しない（同じ要求を送り直しても同じ例外になるため。読み込みは今のタイムアウト時の最終結果と同じく null で終わる）。`InventoryQueryApi` は `DeserializeFailed` に畳まれるが、画面は Success 以外を同じに扱うので文言は変わらない。ADR の「タイムアウトと同じ」はこの範囲（文言・null を受け取ること）を指すと読む。
  - 検査6（撤去 5 か所に同じ判定と翻訳キー変換が並ぶ）: 共通化しない。各撤去は既に自分の応答型ごとの null・拒否の分岐を持ち、失敗の種類→翻訳キーの対応は `RequestFailureDeleteReason` 1 か所にまとめてあるため。
  - 検査7-2（`[Key(2)] Kind { get; set; }` が単純プロパティ禁止と食い違う）: MessagePack の復号に setter が要り、全プロトコルの MessagePack 型が同じ形（前例 `EventStreamMessagePack`）なので、この形のままにする。
- 反証検査への対応（agent前提）:
  - `PacketWaitResultDecoder` は public にする（Client.Network に `InternalsVisibleTo("Client.Tests")` が無く、AssemblyInfo を新設するより前例の少ない変更で済むため）。
  - サーバーの新テストは catch の `LogError` を `LogAssert.Expect` で受ける（前例 `GetMapDataTerrainChunkTest`）。
  - `GetMapDataTerrainChunkTest` の 2 件は「例外後は応答 0 件」を固定していたので、「失敗応答 1 件・種類 Unknown」へ書き換える（ADR 0110 の決定どおりの挙動変化）。
  - Task 2 と Task 3 は 1 コミットにまとめる（`GetFinalPacketResponse` の戻り値変更で、Task 2 単体ではコンパイルが通らないため）。
  - 例外型のコンストラクタは `base(null, message)`（`ArgumentOutOfRangeException(string)` の引数は paramName のため）。
