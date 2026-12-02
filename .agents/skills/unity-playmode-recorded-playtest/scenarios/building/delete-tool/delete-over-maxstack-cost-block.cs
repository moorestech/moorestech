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
    // 大型モデルの描画直後はキー入力を取りこぼすことがあるため、削除モードに入るまで押し直す
    // Re-press until delete mode opens, since key input can be dropped right after the large model renders
    for (var attempt = 0; attempt < 3 && p.CurrentUiState != UIStateEnum.DeleteBar; attempt++)
    {
        await p.PressKey(Key.G);
        await p.WaitSeconds(2f);
    }
    await p.WaitUiState(UIStateEnum.DeleteBar, 5f);
    await AimAtCell(p, origin);
    await p.Screenshot("02-aimed");
    SemanticInput.KeyDown(Key.F);
    await p.Until(() => p.GetBlock(origin) == null, 20f, "核融合炉がサーバーから撤去される");
    SemanticInput.KeyUp(Key.F);

    // 返却の総数がコストどおりで、確認中の保留が残らないこと
    // The refund totals match the cost and no pending confirmation remains
    await p.Until(() => p.CountItem("鋼鉄板") - steelBefore == 600, 10f, "鋼鉄板600が返る");
    p.Assert(p.CountItem("コンピュータ") - computerBefore == 100, "コンピュータ100が返る");
    await p.WaitSeconds(1f);
    await p.Screenshot("03-removed");
});
