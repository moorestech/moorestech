# モーダルの持ち手は using で受け、IDisposable を残す

## ユーザーの原文

- 「dispposeそのものよりもawaitやusingを使えることの重要性があると思うのだが」
- 問い「名前入力と改善方法モーダルの2か所の呼び手に `using var` を付ける小さな PR を出すかを決めてください」への回答: 「出して」

## 決定

- `ModalRequestHandle` の `IDisposable` は残す。本番で `Dispose` を明示的に呼ぶ呼び手が無いことは、消す理由にしない。
- 応答を `await` する呼び手は、持ち手を `using var` で受ける（`BlueprintNameInputModalBridge`）。

## 補足（agent前提）

- 改善方法モーダル（`CleanRoomYieldImprovementModalBridge`）は応答を待たない。`using` で受けるとその場で `Dispose` されモーダルが閉じるので、付けない。問いの「2か所」からはここだけ外した。
