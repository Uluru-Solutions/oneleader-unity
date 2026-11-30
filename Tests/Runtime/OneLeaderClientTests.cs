using System;
using System.Collections;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace OneLeader.Tests
{
    /// <summary>
    /// Runs every call against a real API (it creates players and records a score), so point it at a test app with env vars:
    /// ONELEADER_KEY (required, else ignored), ONELEADER_URL, ONELEADER_METRIC, ONELEADER_LEADERBOARD (default highscore, alltime).
    /// </summary>
    public class OneLeaderClientTests
    {
        static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

        [UnityTest]
        public IEnumerator AgainstARealApi()
        {
            var key = Env("ONELEADER_KEY", "");
            if (!key.StartsWith("lb_pk_")) Assert.Ignore("Set ONELEADER_KEY to a publishable key (lb_pk_...)");
            var run = Run(key, Env("ONELEADER_URL", OneLeaderClient.DefaultBaseUrl), Env("ONELEADER_METRIC", "highscore"), Env("ONELEADER_LEADERBOARD", "alltime"));
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult(); // rethrows the assertion that failed
        }

        static async Task Run(string key, string url, string metric, string board)
        {
            PlayerPrefs.DeleteKey(OneLeaderClient.SessionPrefsKey);
            var client = new OneLeaderClient(key, url);
            Assert.IsNull(client.Session);

            var session = await client.StartSession();
            Assert.IsNotEmpty(session.Token);

            var player = await client.SetDisplayName("  Unity test ");
            Assert.AreEqual("Unity test", player.DisplayName);

            var receipt = await client.SubmitScore(metric, 42);
            Assert.IsNotNull(receipt.Leaderboards);

            var page = await client.GetLeaderboard(board, limit: 5);
            Assert.LessOrEqual(page.Rankings.Count, 5);
            Assert.AreEqual(session.PlayerId, page.User.PlayerId);

            Assert.AreEqual(session.PlayerId, new OneLeaderClient(key, url).Session.PlayerId, "a new client resumes the saved player");

            var missing = await Fails(client.GetLeaderboard("no-such-board-" + Guid.NewGuid()));
            Assert.AreEqual((404, "not_found"), (missing.Status, missing.Code));

            var bad = await Fails(new OneLeaderClient("lb_pk_nope", url).GetLeaderboard(board));
            Assert.AreEqual((401, "unauthorized"), (bad.Status, bad.Code));
            Assert.IsNotEmpty(bad.Message);

            var offline = await Fails(new OneLeaderClient(key, "http://127.0.0.1:9").GetLeaderboard(board));
            Assert.AreEqual((0, "network"), (offline.Status, offline.Code));
        }

        static async Task<OneLeaderException> Fails(Task call)
        {
            try { await call; }
            catch (OneLeaderException e) { return e; }
            throw new AssertionException("expected a OneLeaderException");
        }
    }
}
