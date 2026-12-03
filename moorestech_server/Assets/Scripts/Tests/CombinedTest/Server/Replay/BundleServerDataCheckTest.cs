using System;
using System.IO;
using System.Text.RegularExpressions;
using Game.Paths;
using Game.SaveLoad.Json.WorldVersions;
using NUnit.Framework;
using Server.Boot.Replay;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Server.Replay
{
    // 記録時と違うサーバーデータを渡すと、マスタローダーが data[NN] のような読み解けない例外で落ちていた（2026-09-12 実測）
    // Passing server data other than the recording's used to die in the master loader with an unreadable exception like data[NN] (measured 2026-09-12)
    public class BundleServerDataCheckTest
    {
        private string _bundle;

        [SetUp]
        public void CreateBundle()
        {
            _bundle = Path.Combine(Path.GetTempPath(), $"moorestech-bundle-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_bundle);
        }

        [TearDown]
        public void DeleteBundle()
        {
            Directory.Delete(_bundle, true);
        }

        [Test]
        public void 壊れたスナップショットの再生は対象ファイル名と読み取り失敗の理由を返す()
        {
            var snapshot = Path.Combine(_bundle, "snapshot_42.json");
            File.WriteAllText(snapshot, "{\"worldVersion\":14,\"productionPlans\":[");
            var request = new ReplayRequest(_bundle, WorldDataDirectory.FromWorldRoot(_bundle), snapshot, Array.Empty<string>(), 42);

            LogAssert.Expect(LogType.Error, new Regex("snapshot_42.*UnreadableJson"));
            var error = Assert.Throws<InvalidOperationException>(() => SnapshotReplayer.Replay(request));
            StringAssert.Contains(snapshot, error.Message);
            StringAssert.Contains("UnreadableJson", error.Message);
        }

        [Test]
        public void スナップショット比較は壊れた側のファイル名を返す()
        {
            var given = CreateServerData("server_v8");
            WriteManifest("server_v8", given);
            var world = WorldDataDirectory.FromWorldRoot(Path.Combine(_bundle, BugReportBundleLayout.WorldDirectoryName));
            Directory.CreateDirectory(world.Root);
            File.WriteAllText(world.MapJsonFilePath, "{}");

            // 正しい1枚の後で切れた2枚目を読ませ、比較を始める前の拒否理由を調べる
            // Put a truncated second snapshot after a valid first file and inspect the preflight rejection.
            var snapshots = Path.Combine(_bundle, BugReportBundleLayout.SnapshotDirectoryName);
            Directory.CreateDirectory(snapshots);
            var broken = Path.Combine(snapshots, WorldDataDirectory.SnapshotFileName(42));
            File.WriteAllText(Path.Combine(snapshots, WorldDataDirectory.SnapshotFileName(1)), "{\"worldVersion\":" + WorldSaveAllInfo.CurrentVersion + "}");
            File.WriteAllText(broken, "{");
            LogAssert.Expect(LogType.Error, new Regex("tick_42.*UnreadableJson"));
            var result = BugReportBundleTools.ReplayCheck(_bundle, given);
            StringAssert.Contains(broken, result);
            StringAssert.Contains("UnreadableJson", result);
        }

        [Test]
        public void 記録時と同じサーバーデータなら食い違いは無い()
        {
            WriteManifest("moorestech_client/Assets/ServerData", "/report/moorestech_client/Assets/ServerData");
            var given = CreateServerData(Path.Combine("worktree", "moorestech_client", "Assets", "ServerData"));

            Assert.IsNull(BundleServerDataCheck.FindMismatch(_bundle, given));
        }

        [Test]
        public void 記録時と違うサーバーデータは期待と実際を添えて拒否される()
        {
            WriteManifest("moorestech_client/Assets/ServerData", "/report/moorestech_client/Assets/ServerData");
            var given = CreateServerData(Path.Combine("master-worktree", "server_v8"));

            var mismatch = BundleServerDataCheck.FindMismatch(_bundle, given);

            StringAssert.Contains("moorestech_client/Assets/ServerData", mismatch);
            StringAssert.Contains(given, mismatch);
        }

        [Test]
        public void サーバーデータでないディレクトリはmods不在として拒否される()
        {
            WriteManifest("server_v8", "/report/server_v8");
            var given = Path.Combine(_bundle, "not-server-data");
            Directory.CreateDirectory(given);

            StringAssert.Contains("mods/", BundleServerDataCheck.FindMismatch(_bundle, given));
        }

        [Test]
        public void 渡されなかった場合も理由付きで拒否される()
        {
            WriteManifest("server_v8", "/report/server_v8");

            StringAssert.Contains("渡されていません", BundleServerDataCheck.FindMismatch(_bundle, ""));
        }

        // serverData を持たない古い箱は突き合わせを諦めるが、黙って通さず理由を開発者へ出す
        // An older box without serverData forfeits the check, but the reason is told to the developer rather than passed in silence
        [Test]
        public void serverDataの無い箱は理由をログして続行する()
        {
            File.WriteAllText(Path.Combine(_bundle, "manifest.json"), "{\"schemaVersion\":1}");
            var given = CreateServerData("server_v8");
            LogAssert.Expect(LogType.Warning, new Regex("serverData"));

            Assert.IsNull(BundleServerDataCheck.FindMismatch(_bundle, given));
        }

        private void WriteManifest(string relativePath, string recordedPath)
        {
            var json = $"{{\"serverData\":{{\"path\":\"{recordedPath}\",\"relativeTo\":\"repository\",\"relativePath\":\"{relativePath}\"}}}}";
            File.WriteAllText(Path.Combine(_bundle, "manifest.json"), json);
        }

        private string CreateServerData(string relativePath)
        {
            var directory = Path.Combine(_bundle, relativePath);
            Directory.CreateDirectory(Path.Combine(directory, "mods"));
            return directory;
        }
    }
}
