using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using UnityEngine.Networking;

// Responses are filled in by reflection; keep IL2CPP stripping from removing their fields.
[assembly: UnityEngine.Scripting.Preserve]

namespace OneLeader
{
    /// <summary>Client for the OneLeader leaderboard API (https://oneleader.cloud). Create and await it on the main thread.</summary>
    public sealed class OneLeaderClient
    {
        public const string DefaultBaseUrl = "https://api.oneleader.cloud/v1";
        /// <summary>PlayerPrefs key the session is kept under between runs, so the same player comes back.</summary>
        public const string SessionPrefsKey = "oneleader-session";

        static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() },
            DateParseHandling = DateParseHandling.None, // keep "2026-01-01" a string
        };

        readonly string publishableKey;
        readonly string baseUrl;

        /// <summary>The current player, or null before <see cref="StartSession"/>. Loaded from PlayerPrefs by the constructor.</summary>
        public Session Session { get; private set; }

        /// <param name="publishableKey">The app's lb_pk_... key. Safe to ship; never ship a secret key.</param>
        public OneLeaderClient(string publishableKey, string baseUrl = DefaultBaseUrl)
        {
            this.publishableKey = publishableKey;
            this.baseUrl = baseUrl;
            var saved = PlayerPrefs.GetString(SessionPrefsKey, "");
            if (saved != "") Session = JsonConvert.DeserializeObject<Session>(saved, Json);
        }

        /// <summary>Creates a new anonymous player, uses it for every later call and saves it to PlayerPrefs.</summary>
        public async Task<Session> StartSession()
        {
            Session = null; // a stale token beside the key would be a 401
            Session = await Call<Session>("POST", "/sessions");
            PlayerPrefs.SetString(SessionPrefsKey, JsonConvert.SerializeObject(Session, Json));
            PlayerPrefs.Save();
            return Session;
        }

        /// <summary>Sets the name shown on leaderboards (1-32 characters, trimmed).</summary>
        public Task<Player> SetDisplayName(string displayName) =>
            Call<Player>("PATCH", "/players/me", new Dictionary<string, object> { ["display_name"] = displayName });

        /// <summary>Records a value on a metric; the receipt lists the player's standing on each leaderboard.</summary>
        public Task<EventResult> SubmitScore(string metricKey, double value) =>
            Call<EventResult>("POST", $"/metrics/{Uri.EscapeDataString(metricKey)}/events", new Dictionary<string, object> { ["value"] = value });

        /// <summary>Reads a leaderboard page. <paramref name="limit"/> is 1-100 (default 10); <paramref name="run"/> is a YYYY-MM-DD date of a past run.</summary>
        public Task<LeaderboardPage> GetLeaderboard(string key, int? limit = null, int? offset = null, string run = null)
        {
            var query = new List<string>();
            if (limit != null) query.Add($"limit={limit}");
            if (offset != null) query.Add($"offset={offset}");
            if (run != null) query.Add($"run={Uri.EscapeDataString(run)}");
            if (Session != null) query.Add($"user_id={Uri.EscapeDataString(Session.PlayerId)}");
            var qs = query.Count > 0 ? "?" + string.Join("&", query) : "";
            return Call<LeaderboardPage>("GET", $"/leaderboards/{Uri.EscapeDataString(key)}{qs}");
        }

        async Task<T> Call<T>(string method, string path, object body = null)
        {
            using var req = new UnityWebRequest(baseUrl + path, method) { downloadHandler = new DownloadHandlerBuffer() };
            req.SetRequestHeader("X-App-Key", publishableKey);
            if (Session != null) req.SetRequestHeader("Authorization", "Bearer " + Session.Token);
            if (body != null)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(body)));
                req.SetRequestHeader("Content-Type", "application/json");
            }

            var done = new TaskCompletionSource<bool>();
            req.SendWebRequest().completed += _ => done.TrySetResult(true);
            await done.Task;

            var status = (int)req.responseCode;
            var text = req.downloadHandler.text;
            if (req.result == UnityWebRequest.Result.Success) return JsonConvert.DeserializeObject<T>(text, Json);
            if (status == 0) throw new OneLeaderException(0, req.error ?? "no response");
            string message = null;
            try { message = (string)JObject.Parse(text)["error"]; } catch (JsonException) { }
            throw new OneLeaderException(status, message ?? req.error);
        }
    }

    /// <summary>
    /// A failed call. Branch on <see cref="Code"/>: bad_request (400), unauthorized (401), quota_exceeded (402), forbidden (403),
    /// not_found (404), conflict (409), rate_limited (429), network (status 0, no answer) or unknown.
    /// </summary>
    public sealed class OneLeaderException : Exception
    {
        static readonly Dictionary<int, string> Codes = new Dictionary<int, string>
        {
            [400] = "bad_request", [401] = "unauthorized", [402] = "quota_exceeded", [403] = "forbidden",
            [404] = "not_found", [409] = "conflict", [429] = "rate_limited",
        };

        public int Status { get; }
        public string Code { get; }

        public OneLeaderException(int status, string message) : base(message)
        {
            Status = status;
            Code = status == 0 ? "network" : Codes.TryGetValue(status, out var c) ? c : "unknown";
        }
    }

    public sealed class Session { public string PlayerId; public string Token; }

    public sealed class Player { public string PlayerId; public string DisplayName; }

    public sealed class EventResult { public string EventId; public List<Standing> Leaderboards; }

    /// <summary>The player's place on one leaderboard after a score. <see cref="Run"/> is the run's UTC start date (YYYY-MM-DD).</summary>
    public sealed class Standing { public string Key; public string Run; public int Rank; public int? PreviousRank; public double Value; }

    public sealed class LeaderboardPage
    {
        public LeaderboardInfo Leaderboard;
        public List<RankingRow> Rankings;
        /// <summary>The current player's own row, even when it is off this page; null if they have no score.</summary>
        public RankingRow User;
    }

    /// <summary><see cref="Direction"/> is asc or desc; <see cref="Status"/> is active, upcoming, ended or inactive.</summary>
    public sealed class LeaderboardInfo { public string Key; public string Name; public string Direction; public string Run; public string Status; }

    /// <summary>Tied players share a rank. <see cref="DisplayName"/> is null until the player sets one.</summary>
    public sealed class RankingRow { public string PlayerId; public string DisplayName; public int Rank; public double Value; }
}
