# 0109: 歯車をtick差分同期へ移し、電線・タンク・発電機のブロック状態は送り方を絞る

## Status
Accepted

## Context
ユーザー原文「次はこうです。あらたにブランチきって「差分通知の強化」をします。gear 電力 fluidについてベルコンやtrainみたいにサーバーとクライアントで同じシミュレーションをし、クライアントでの描画に使います。これでプレイヤー周囲の50mの制限も撤廃でき通信も大きく削減でき、gcもおさえられるはずです。」

2026-11-28〜29 の実測（Editor 上のサーバー、テスターのセーブ 約18,900ブロック、`-batchmode -nographics` の無人クライアント1〜3台を別PCから接続）:

- サーバー→クライアントは1台あたり 982KB/秒で、台数に比例する（2台 2,041KB/秒、3台 2,799〜2,946KB/秒）。98.8% が `va:event:blockStatesTickBundle`（1tick 約49KB、約250件、1件 約198バイト）。
- 状態を送っているのはワールド18,914個のうち約300個（加工機械と発電機）。
- 項目別（171tick・298ブロック、1tickあたり）: MachineBlock 14,298B、ElectricWire 9,951B、CommonMachine 8,606B、FluidMachineInventory 3,911B、GearStateData 2,698B、FuelGearGenerator 2,567B、PowerGenerator 2,439B、GearToElectricGenerator 836B、その他 614B。
- うち実際に前回と値が変わっていたのは 58.2%。ElectricWire・Pump・CommonMiner・TrainPlatformTransfer は 0%、GearStateData は 20.5%、FuelGearGenerator は 8.8%。1ブロックのどれか1項目が変わると全項目を送り直す作り（`BlockSystem`）が原因。
- クライアントで毎tick描画に使うのは歯車の回転数（回転アニメ・蒸気機関のエフェクト）だけ。MachineBlock・CommonMachine・FluidMachineInventory・PowerGenerator は画面を開いたときのUIだけが読む。FuelGearGenerator はクライアントの本番コードに読む箇所が無い。
- 歯車網・電力網の計算は float で、網の要素がブロックのコンポーネントそのもの。ワールドを持たない配列の計算（ベルト・液体パイプの形）になっていない。入力は発電側の出力と消費側の要求で、後者は機械が加工中か待機中かで変わる。クライアントは機械のインベントリを画面を開いている間しか受け取っていない。
- プレイヤー周囲50mの制限は描画の重さが理由（[[2026-10-20-歯車回転と流体の描画更新はカメラ周囲50mに限る]]）。範囲外でも状態の受信と保存は続いている。
- サーバーの tick スレッドの GC 確保の内訳（プロファイラのスレッド別確保バイト、GC抑制の修正後）: 全ブロックの更新 約51%、電力網 約22%、ベルト搬送 約11%、ブロック状態の一斉送信 約10%、歯車網 約4%。

先行例は ADR 0088（液体パイプ）と `BeltConveyor/Sync`。差分は外部入力だけを毎tick送り、全量は途中参加と再構築tick、ハッシュは列車の束に載せて4tickごとに照合し、食い違いでクライアント側の計算を恒久停止する。

## Decision

- **クライアントにサーバーと同じ計算を回させる対象は歯車・電力・液体の範囲に限り、機械の加工はクライアントで計算しない。**
  出所: ユーザー裁定 2026-11-29 原文「gear 電力 fluidについて…同じシミュレーションをし」→ 質問「機械の加工の進み具合もクライアントで同じ計算を回す対象に入れますか？」→ 選択「歯車・電力・液体だけ」（[[2026-11-29-差分同期の対象は歯車と電力と液体に限り機械の進捗は含めない]]）
  棄却案: 機械の進捗もクライアントで同じ計算を回す対象に入れる
- **機械の加工の進捗（MachineBlock・CommonMachine）も、タンク・発電機の状態と同じく、そのブロックの画面を開いているプレイヤーにだけ送る。機械が動いているかどうかを全員へ知らせる情報は送らない。**（上の選択の時点では「今までどおり毎tick全員へ送る」だったが、同日の後の裁定で覆った）
  出所: ユーザー裁定 2026-11-29 原文「機械の進捗もuiひらいたときだけ　にします。動いているかいないかの情報は必要？ならbitにつめてok」（[[2026-11-29-機械の進捗も画面を開いたプレイヤーにだけ送り稼働の有無は送らない]]）。稼働の有無を「不要」としたのは agent前提（クライアントのUI以外の読み手は、switch の中身が空の `CommonMachineBlockStateChangeProcessor` だけ）
  棄却案: 機械の進捗は今までどおり毎tick全員へ送る／動いているかどうかだけを1ビットに詰めて全員へ送る
- **同じ計算を回すのは歯車だけにする。電線の接続は変わったときだけ送り、機械・発電機のタンクと発電機の状態は画面を開いているプレイヤーにだけ送り、クライアントが読んでいない蒸気機関の状態は送るのをやめる。**
  出所: ユーザー裁定 2026-11-29 質問「どの進め方にしますか？」→ 選択「歯車だけ同じ計算、残りは送り方を直す」（[[2026-11-29-同じ計算を回すのは歯車だけにし電力とタンクは送り方を直す]]）
  棄却案: 歯車・電力・液体の3つとも同じ計算を回す／同じ計算は回さず送り方だけ直す
- **原文の「50mの制限も撤廃」は本件では行わない。** 50mの制限は遠方の歯車の回転処理と描画範囲更新の重さが理由で、回転数をクライアントが計算できても変わらない。
  出所: ユーザー裁定 2026-11-29（上の質問文に「50mの制限は描画の重さが理由なので、どの案でも外せません」と明記したうえでの選択）
- **歯車の計算がサーバーとクライアントで食い違ったときは、列車・ベルト・液体パイプと同じく、クライアント側の計算を全部止める。歯車の計算は小数（float）のまま進める。**
  出所: ユーザー裁定 2026-11-29 質問「歯車が食い違ったときはどうしますか？」→ 選択「列車・ベルトと同じく全部止める」（[[2026-11-29-歯車の食い違いは列車やベルトと同じく全部止める]]）
  棄却案: 歯車だけサーバーの値で上書きして続ける／歯車の計算を整数に作り直してから全部止める
- **送り方の修正と歯車の差分同期は、ブランチ `feat/tick-diff-sync-gear-electric-fluid` の1つのPRにまとめる。**
  出所: ユーザー裁定 2026-11-29 質問「どう届けますか？」→ 選択「1つのブランチ・1つのPRにまとめる」（[[2026-11-29-送り方の修正と歯車の差分同期は1つのPRにまとめる]]）
  棄却案: 送り方の修正を先に別PRで出す／歯車の計算を先にし送り方は後で別ブランチにする
- **歯車網の計算を作り直すついでに、歯車の毎tickの計算がメモリを確保しない作りにする。電力網とブロック更新の確保はこのPRで扱わない。**
  出所: ユーザー裁定 2026-11-29 原文「gcもおさえられるはずです」→ 質問「このPRで、サーバーのGCをどこまで扱いますか？」→ 選択「歯車の計算の中の確保もゼロにする」（[[2026-11-29-差分同期のPRで扱うサーバーのGCは歯車の計算の確保ゼロまでとする]]）
  棄却案: 通信に関わる分だけ／電力網とブロック更新の確保もこのPRで減らす
- **合否に数値の基準は置かない。同じ計測用ワールドで前後の実測（送信量の内訳・GC回数・tickの止まり）を本ADRの Verification に載せ、ユーザーの判断を仰ぐ。**
  出所: ユーザー裁定 2026-11-29 質問「どこまで減れば合格にしますか？」→ 選択「数値の基準は置かず、測って報告する」（[[2026-11-29-差分同期のPRの合否は数値基準を置かず前後の実測を報告して判断を仰ぐ]]）
  棄却案: 対象の分が9割以上減ることを合格とする／全体が毎秒500KBを切ることを合格とする

- **画面を開いてから現在値が届くまでの一瞬は、該当の欄を出さない（空欄）。閉じたら画面用の値は捨て、古い値は見せない。**
  出所: ユーザー裁定 2026-11-29 質問「この一瞬をどう見せますか？」→ 選択「届くまで空欄にする (推奨)」（[[2026-11-29-画面を開いた瞬間は現在値が届くまで空欄にする]]）
  棄却案: 前回見た値を出しておく／届いてから画面を開く

- **歯車の要求トルクの式の累乗（`GearConsumptionCalculator.CalcRequiredTorque` の `Mathf.Pow`）を、四則演算だけで組んだ自作の累乗関数に置き換える。別プロセスのクライアントを10分繋いで食い違いを見る実測は行わない。**
  出所: ユーザー裁定 2026-11-29 原文「10分とかどうでもいいのでpow関数を自作関数化して」（[[2026-11-29-歯車の要求トルクの累乗は自作の関数に置き換え別プロセスでの10分実測は行わない]]）
  棄却案: `Mathf.Pow` のまま進め、別プロセスで10分実測して食い違いが出たら切り分けて報告する

- **画面を開いているプレイヤー向けの状態（機械の進捗・採掘機・ポンプ・タンク・発電機）は、開いた時点で現在値を1回送り、開いている間は通知のたびに画面用の項目を全部送る。前回値との比較はせず、全員向けの束だけが変わった項目を載せる。**
  出所: ユーザー裁定 2026-12-05 原文「でも送るのってたかだか1blockの情報だよね？」→「ok」。画面を閉じて状態の組み立てを省いた間に前回値の記録が古くなる問題（A→B→A）を、比較をやめて根から無くす。

### agent前提（ユーザーへ問うていない。前例・原則から決めた）

- 歯車網の計算は、ワールドを持たない配列ベースの計算へ切り出し、サーバーとクライアントが同じクラスを使う。網の形の列挙順は BlockInstanceId 昇順に固定し、Dictionary・HashSet の列挙順に結果が依存しないようにする。
  出所: agent前提（`Core.BeltTransport`・`Game.Fluid` の `FluidSimulationStepper` と同形。食い違いで全部止める裁定の帰結として、順序依存を残せない）
- 歯車の差分に載せるのは外部入力だけ: 発電側の出力（回転数・トルク）の変化と、消費側の要求トルク倍率の変化。クライアントは機械・燃料・乱数を計算しない。差分は毎tick、空でも送る（複製を1tick進める合図）。
  出所: agent前提（機械の進捗を対象外とした裁定の帰結。ベルトが歯車由来の速度を `SpeedChanges` として受け取る前例と同形。連番運用は `BeltTransportTickEventPacket` と同じ）
- 歯車の全量は途中参加時（登録時push）と網を作り直したtickに送る。複製の形はサーバーの全量だけから組み立てる。
  出所: agent前提（`FluidNetworkReplicaAssembler`・`BeltTransportReplicaAssembler` と同形）
- 歯車のハッシュは列車の束（`TrainUnitTickDiffBundleMessagePack`）に5つ目として載せ、`ClassLibrary.ElementHash` の要素ごとの加算で畳む。
  出所: agent前提（ADR 0088 の流体ハッシュと同形）
- 歯車の回転アニメ・蒸気機関のエフェクト・歯車のUI（歯車機械の回転数表示、歯車⇔電力変換機の表示）は複製から読む。歯車網の集計値を1秒ごとに問い合わせるポーリング（`GearNetworkInfoPollSource`）は複製から読めるので廃止する。`GearStateData` のブロック状態は廃止する。
  出所: agent前提（ADR 0088「パイプの BlockState を廃止し、水位表示と WebUI は複製から読む」と同形）
- ベルトの速度は従来どおりサーバーがベルトの差分（`SpeedChanges`）で確定する。歯車の複製からベルトの速度を導出しない。
  出所: agent前提（依頼外の既存経路を変えない。歯車とベルトは同じtickの連番で適用されるので見た目の差は出ない）
- 全員向けのブロック状態の束は「変わった項目だけ」を載せる。クライアントは受け取った項目を、保持している状態へ項目単位で上書きする。途中参加時の初回取得は全員向けの全項目。
  出所: agent前提（電線を「変わったときだけ送る」裁定の実現手段。項目単位にするのは、同じ無駄が Pump・CommonMiner・TrainPlatformTransfer・歯車以外の全項目にあるため）
- ブロック状態の配り先は状態を出す側のコンポーネントが宣言し、共通の送信口はそれを読むだけにする。
  出所: agent前提（「画面を開いているプレイヤーにだけ送る」裁定の実現手段。`BlockInventoryUpdateService` の購読と同形）
- FuelGearGenerator の状態は、ブロック状態から外す（クライアントに読み手が無い）。
  出所: agent前提（送るのをやめる裁定の実現手段）
- 中身が空の `CommonMachineBlockStateChangeProcessor`（状態が届かないとエラーログを出す）は削除する。採掘機の状態（CommonMiner）とポンプの状態（Pump）も読み手はUIだけなので、同じく画面を開いているプレイヤーにだけ送る。
  出所: agent前提（機械の進捗を画面を開いた人にだけ送る裁定の帰結。読み手は MinerDetailModel・PumpDetailModel・BlockFluidSlotReading）
- 電力網の集計のポーリング（`ElectricNetworkInfoPollSource`）、電力網・ブロック更新の計算には手を入れない。
  出所: agent前提（対象範囲の裁定の帰結）
- 旧セーブとの互換の分岐は作らない。歯車の計算結果はセーブに含まれない前提で進め、含まれていた場合は AGENTS.md どおり移行を同梱する。
  出所: agent前提（grill 規約「互換だけが理由の分岐は聞かない」）
- grill 規約の Codex 独立質問の段は、個人スキル codex-audit がこのPCに無いため、`codex exec` を直接呼んで代用した。依頼原文と調査で確認した事実だけを、設計記録を含まない隔離 worktree（origin/master の detach）で渡し、13問を得た。11問は上の裁定・agent前提で回答済み、残り2問（GCの範囲・合否基準）をユーザーへ聞いて上に記録した。
  出所: ユーザー裁定 2026-11-29 質問「Codex 段は…どうしますか？」→ 選択「Codexを直接呼んで代用する」

## Placement
実装計画（`docs/superpowers/plans/2026-11-29-gear-tick-diff-sync.md`）のファイル構成を正とする。骨格:

- 歯車の計算の中身（ワールド非依存・配列ベース）と全量・差分・複製・ハッシュ: `Game.Gear` 配下に `Simulation` と `Sync`（`State`・`Diff`・`Replica`・`Message`）。
- サーバーの送信: `Server.Event/EventReceive/GearNetworkSync`（差分・再構築全量・登録時push）。`TrainUnitTickDiffBundleEventPacket` に歯車ハッシュ。`MasterTickUpdater` に送信位置。
- クライアント: `Client.Game/InGame/GearNetwork`（ClientCache・NetworkHandler・BufferedEvent・回転の表示）。`TrainUnitHashVerifier`・`TrainUnitFutureMessageBuffer` に歯車ハッシュ。
- 全員向けのブロック状態の項目単位の差分と、画面を開いている人への配信: サーバーは `Game.Block.Interface` の `BlockStateDetail`（配り先の宣言）、`Server.Event/EventReceive/ChangeBlockStateEventPacket` と `Server.Event/EventReceive/BlockState`、購読ストア（`Game.PlayerInventory`）。クライアントは `BlockGameObject` と保持している状態（`HeldBlockState`）、受け取りの開閉（`OpenScreenBlockStateGate`）、`SubInventoryState`。
- 決定論的な累乗: `ClassLibrary`（`DeterministicMath`）。`Game.Gear` と `Game.Block` の両方が使う。

## Verification
- サーバー: 歯車の差分が毎tick1件・連番に欠番なし。イベントだけで進めた複製がサーバーの全量・ハッシュと一致する（発電機の起動・停止、消費側の要求変化、歯車の追加・撤去による再構築、ロック停止・過負荷停止）。歯車の毎tickの計算でGC確保が無い。
- クライアント: 受信口→順序待ち→複製→検証器の一式で歯車ハッシュを通す。複製の食い違いで恒久停止。回転アニメが複製の値で回る。歯車のUIが複製から埋まる。
- ブロック状態: 全員向けの束には変わっていない項目が載らない。途中参加の初回は全員向けの全項目が届く。タンクや発電機などの画面用の項目は、画面を開いているプレイヤーにだけ届き、通知のたびに変わっていない項目も含めて全部届く。
- 実測（前後・同じ計測用ワールド・無人クライアント）: 送信量の項目別内訳、GC回数、tickの止まり。結果は実装後にこの節へ追記する。

- 実測（2026-12-04、テスターの `world_1`・ロード後18,914ブロック、同一PC・Windows）:
  前は `4253a44620`（origin/master との merge-base）、後は `af08b15426`、マスタは両方 `84ca888b`。同じPC（Windows、Ryzen 9 9950X）で Unity Editor 6000.3.9f1 の PlayMode にサーバーのみを起動し、Windows Player の無人クライアント1台（`-batchmode -nographics --directConnect`）を `127.0.0.1:11568` へつないだ。各側で同じセーブの写しをロードし、クライアントの初期化から20秒後に計測開始。画面なしで60秒を2回ずつ。接続先のサーバー側イベント配信口（前回の `probe_start` 相当）で payload のみ計測。KB は 1,024 B で、個別リクエストへの応答、タグ等のエンベロープ、TCPの転送量は含まない。ブロック状態は束を計測後に復号し、各項目の値の長さをサーバーtick数で割った。tick間隔は `GameUpdater.Update` の開始時刻の差、GC は同じ60秒の `GC.CollectionCount(0)` の差。歯車の確保は別の約6秒の Profiler 窓で tick スレッドの `GearTickUpdater.Update` の確保バイト数と、同スレッド全体に占める割合。

  | 項目 | 前（master）1回目 | 2回目 | 後（本PR）1回目 | 2回目 |
  |---|---|---|---|---|
  | サーバー→クライアント合計（KB/秒） | 948.929 | 980.053 | 12.800 | 12.652 |
  | タグ別（KB/秒 / 件/秒） | `blockStatesTickBundle` 940.173 / 19.77<br>`gearNetworkTickDiff` 0.000 / 0.00<br>`gearNetworkRebuiltFullState` 0.000 / 0.00<br>`gearNetworkFullSnapshot` 0.000 / 0.00<br>`beltTransportTickDiff` 2.082 / 19.77<br>`fluidNetworkTickDiff` 4.073 / 19.77<br>`trainUnitTickDiffBundle` 2.601 / 19.78 | `blockStatesTickBundle` 971.186 / 19.78<br>`gearNetworkTickDiff` 0.000 / 0.00<br>`gearNetworkRebuiltFullState` 0.000 / 0.00<br>`gearNetworkFullSnapshot` 0.000 / 0.00<br>`beltTransportTickDiff` 2.373 / 19.78<br>`fluidNetworkTickDiff` 3.890 / 19.78<br>`trainUnitTickDiffBundle` 2.605 / 19.78 | `blockStatesTickBundle` 0.000 / 0.00<br>`gearNetworkTickDiff` 3.774 / 19.80<br>`gearNetworkRebuiltFullState` 0.000 / 0.00<br>`gearNetworkFullSnapshot` 0.000 / 0.00<br>`beltTransportTickDiff` 2.117 / 19.80<br>`fluidNetworkTickDiff` 4.113 / 19.80<br>`trainUnitTickDiffBundle` 2.797 / 19.80 | `blockStatesTickBundle` 0.000 / 0.00<br>`gearNetworkTickDiff` 3.782 / 19.80<br>`gearNetworkRebuiltFullState` 0.000 / 0.00<br>`gearNetworkFullSnapshot` 0.000 / 0.00<br>`beltTransportTickDiff` 2.357 / 19.80<br>`fluidNetworkTickDiff` 3.826 / 19.80<br>`trainUnitTickDiffBundle` 2.687 / 19.78 |
  | ブロック状態の項目別（B/tick） | MachineBlock 12,199.74<br>ElectricWire 7,618.72<br>CommonMachine 6,169.33<br>FluidMachineInventory 2,508.39<br>GearStateData 1,220.86<br>FuelGearGenerator 1,554.91<br>PowerGenerator 1,409.12<br>GearToElectricGenerator 430.36<br>その他 293.32 | MachineBlock 12,876.11<br>ElectricWire 7,746.47<br>CommonMachine 6,458.20<br>FluidMachineInventory 2,453.76<br>GearStateData 1,287.20<br>FuelGearGenerator 1,573.98<br>PowerGenerator 1,423.25<br>GearToElectricGenerator 421.27<br>その他 285.97 | 0（項目なし） | 0（項目なし） |
  | サーバー GC gen0（60秒） | 16 | 16 | 16 | 17 |
  | サーバー tick 間隔 p99 / 最大（ms） | 156.31 / 188.22 | 148.04 / 175.61 | 127.32 / 162.27 | 134.77 / 159.12 |
  | 歯車tickの確保（歯車 / tick スレッド） | 9,236,664 / 368,856,030 B（2.50%） | 9,054,103 / 367,386,940 B（2.46%） | 2,458,642 / 318,691,442 B（0.77%） | 2,528,386 / 306,372,242 B（0.83%） |
  | 同期の恒久停止ログ | 0件 | 0件 | 0件 | 0件 |

  機械画面を開いた回（後のみ、電気機械 `(371,97,542)`、60秒）は合計 13.908 KB/秒、ブロック状態の束 0.678 KB/秒・4.10 件/秒。画面用の状態 252 件はこの座標だけ。項目別は CommonMachine 8.16、MachineBlock 17.14、FluidMachineInventory 0.32 B/tick。恒久停止ログ 0 件。

  残った通信は主に歯車・ベルト・流体の差分と列車の束。画面なしの合計は2回の平均で 964.5 → 12.7 KB/秒（98.7%減）。後のブロック状態の束は2回とも0件。参加時の全量は定常計測窓の対象外であり、表で0件でも初回送信が無いという意味ではない。後の実ワールドでは `GearTickUpdater.Update` 全体で 2,458,642・2,528,386 B の確保を観測した。この範囲には過負荷判定・発電機の毎tick駆動も入る。計算本体や状態の直列化の内訳はこの計測からは判別できない。GC 回数と tick 間隔は同一 PC で両プロセスを動かしたときの値。数値による合否判定は行わない。

- 再実測（2026-12-05、同じ `world_1` の v12 写し・18,914ブロック、Editor batchmode でサーバーのみを本番手順で起動し受信側1人を直結、画面なし60秒×2の平均）: サーバー→クライアント合計 `4253a44620` 1,063.6 → master `0755945f47` 13.3 → #1747 `f09d64b206` 13.3 KB/秒、GC gen0（60秒）8.5 → 4 → 2 回、ヒープ増分（全スレッド・1ms 標本の増加分の和）1,729 → 846 → 460 KB/tick。マスタは前 `84ca888b`・後 `b7c63285`（新旧のコードが互いのマスタを読めないため）。
