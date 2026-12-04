using Client.Network.API.Identity;
using Client.Starter.Initialization.Refusal;
using Mooresmaster.Localization.Generated;
using NUnit.Framework;
using Server.Protocol.PacketResponse.Handshake;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.Starter.Initialization
{
    public class HandshakeRejectionDisplayTest
    {
        [Test]
        public void 受理後の初期データ取得失敗には既存の初期化失敗を表示する()
        {
            const string logReason = "GetResearchNodeStates の取得に失敗しました";
            var attempt = InitialHandshakeAttempt.InitialDataFetchFailed(logReason);
            LogAssert.Expect(LogType.Warning, logReason);
            var refusal = HandshakeRejectionDisplay.ToRefusal(attempt);

            // 起動元が拒否として扱い、要求名は診断へ渡す
            // The startup caller handles a refusal and keeps the request name for diagnostics
            Assert.IsTrue(attempt.IsRefused);
            Assert.AreEqual(LocalizationKeys.Ui.Loading.InitializationFailed, refusal.Key);
            Assert.AreEqual(logReason, refusal.LogReason);
        }

        [Test]
        public void プロトコル不整合には既存の接続応答エラーを表示する()
        {
            const string logReason = "地図レイアウト取得に失敗しました";
            LogAssert.Expect(LogType.Warning, logReason);
            var refusal = HandshakeRejectionDisplay.ToRefusal(InitialHandshakeAttempt.Refused(HandshakeRejection.None, logReason));

            Assert.AreEqual(LocalizationKeys.Ui.Loading.HandshakeProtocolError, refusal.Key);
            Assert.AreEqual(logReason, refusal.LogReason);
        }
    }
}
