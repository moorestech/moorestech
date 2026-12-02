using Client.Game.InGame.UI.UIState;
using Client.Input;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using static Client.Playtest.Operations.Ui.DeleteBoxScenarioInput;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using UnityEngine;
using UnityEngine.InputSystem;
// 建設コストが1スタック上限を超える核融合炉を削除ツールで撤去でき、コスト全額が返ることを確かめる
// Verify the delete tool removes the fusion reactor whose cost exceeds one stack and refunds the full cost
return PlaytestRunner.Run("delete-over-maxstack-cost-block", new PlaytestRunOptions { Record = true }, async p =>
{
    await p.SetupDebugEnvironment(new PlaytestEnvironmentConfig());
    await p.SkipOpeningSkit();
    await PlaytestUiOps.PrepareBackgroundInputAndWaitEnabled(p);
    p.HideMapObjects();

    // 核融合炉(19x11x19)を足場に直接置き、全体が見える位置へ退く
    // Place the 19x11x19 fusion reactor directly and step back to see it
    var origin = new Vector3Int(0, 32, 8);
    await p.PlaceBlockDirect("核融合炉", origin, BlockDirection.North);
    await p.WaitBlockGameObject(origin);
    p.WarpPlayer(new Vector3(9.5f, 33.5f, 2f));
    await p.WaitSeconds(2f);
    var steelBefore = p.CountItem("鋼鉄板");
    var computerBefore = p.CountItem("コンピュータ");
    await p.Screenshot("01-placed");

    // 削除ツールで照準しFを押し続けて撤去する
    // Aim with the delete tool and hold F to remove
    p.Note("削除ツールで核融合炉を撤去する（鋼鉄板600は上限200を超えるコスト）");
    // 1回目のGで削除モードに入らない実行があった（原因未確認）。状態を見て未遷移のときだけ押し直す
    // A run once missed the first G (cause unconfirmed); re-press only while delete mode has not opened
    for (var attempt = 0; attempt < 3 && p.CurrentUiState != UIStateEnum.DeleteBar; attempt++)
    {
        await p.PressKey(Key.G);
        await p.WaitSeconds(2f);
    }
    await p.WaitUiState(UIStateEnum.DeleteBar, 5f);
    await AimAtCell(p, origin);
    await p.Screenshot("02-aimed");
    // 待ちが時間切れで例外になってもFキーを離す
    // Release F even if the wait times out and throws
    SemanticInput.KeyDown(Key.F);
    try { await p.Until(() => p.GetBlock(origin) == null, 20f, "核融合炉がサーバーから撤去される"); }
    finally { SemanticInput.KeyUp(Key.F); }

    // サーバー側で返却の総数がコストどおりであること（クライアントの保留表示は照準スクショで目視）
    // Server-side refund totals match the cost (the client pending state is checked visually in the aim screenshot)
    await p.Until(() => p.CountItem("鋼鉄板") - steelBefore == 600, 10f, "鋼鉄板600が返る");
    p.Assert(p.CountItem("コンピュータ") - computerBefore == 100, "コンピュータ100が返る");
    await p.WaitSeconds(1f);
    await p.Screenshot("03-removed");
});
