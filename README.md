# OneLeader for Unity

Unity client for the [OneLeader](https://oneleader.cloud) leaderboard API: anonymous players, scores and leaderboards. `async`/`await`, built on `UnityWebRequest`, works on every platform including WebGL. Unity 2021.3 or later.

## Install

**Window > Package Manager > + > Add package from git URL**:

```
https://github.com/Uluru-Solutions/oneleader-unity.git
```

Or add it to `Packages/manifest.json` (pin a tag with `#v0.1.0`):

```json
"cloud.oneleader.sdk": "https://github.com/Uluru-Solutions/oneleader-unity.git"
```

It pulls in Unity's `com.unity.nuget.newtonsoft-json` package.

## Before you start

In the [dashboard](https://dash.oneleader.cloud):

1. Create an app and copy its **publishable key** (`lb_pk_...`) from **API keys**. It is safe to ship in your game. Never ship a secret key.
2. Create a **metric** (what you record, e.g. `highscore`) and pick how scores combine: `max`, `min`, `sum` or `latest`.
3. Create a **leaderboard** on that metric (e.g. `alltime`), choosing high-to-low or low-to-high and, optionally, a schedule that restarts it every day, month or year.
4. WebGL only: add the origin your game is served from (e.g. `https://mygame.itch.zone`) under **Allowed origins**. Desktop, mobile and console builds send no origin and need nothing here.

## Quick start

```csharp
using OneLeader;
using UnityEngine;

public class Scores : MonoBehaviour
{
    OneLeaderClient leader;

    async void Start()
    {
        leader = new OneLeaderClient("lb_pk_...");
        if (leader.Session == null) await leader.StartSession(); // saved to PlayerPrefs, so the same player comes back next run
        await leader.SetDisplayName("Ann");

        try
        {
            var receipt = await leader.SubmitScore("highscore", 42);
            var page = await leader.GetLeaderboard("alltime", limit: 10);
            foreach (var row in page.Rankings) Debug.Log($"{row.Rank} {row.DisplayName ?? "Anonymous"} {row.Value}");
            if (page.User != null) Debug.Log($"You are #{page.User.Rank}"); // the player's own row, even when it is off this page
        }
        catch (OneLeaderException e) when (e.Code == "rate_limited") { /* slow down and retry later */ }
    }
}
```

Players are anonymous. `StartSession()` creates one and saves it in `PlayerPrefs` under `oneleader-session`; the next `new OneLeaderClient(...)` loads it again. Tokens never expire. Delete that key (or call `StartSession()` again) to start a new player.

Create and await the client on the main thread (as above): it uses `UnityWebRequest` and `PlayerPrefs`.

## API

### `new OneLeaderClient(publishableKey, baseUrl = "https://api.oneleader.cloud/v1")`

`Session` (`PlayerId`, `Token`) is the saved player, or `null` before `StartSession()`.

### `Task<Session> StartSession()`

Creates a new anonymous player and uses it for every later call.

### `Task<Player> SetDisplayName(string name)`

Sets the name shown on leaderboards (1-32 characters, trimmed). Until it is set, `DisplayName` is `null`.

### `Task<EventResult> SubmitScore(string metricKey, double value)`

Records `value` on a metric. Every active leaderboard on that metric is updated using the metric's aggregation. `Leaderboards` lists the player's standing on each one: `Key`, `Run` (the run's UTC start date, `YYYY-MM-DD`), `Rank`, `PreviousRank` (`int?`) and `Value`.

### `Task<LeaderboardPage> GetLeaderboard(string key, int? limit = null, int? offset = null, string run = null)`

Reads a leaderboard page. `limit` is 1-100 (default 10), `offset` pages through it, and `run` (a `YYYY-MM-DD` date) reads a past run of a repeating board (default: the current run).

Returns `Leaderboard` (`Key`, `Name`, `Direction` `asc`/`desc`, `Run`, `Status` `active`/`upcoming`/`ended`/`inactive`), `Rankings` (`PlayerId`, `DisplayName`, `Rank`, `Value`) and `User`, the current player's own row (`null` if they have no score). Tied players share a rank.

## Errors

Every failed call throws a `OneLeaderException` with `Status`, `Code` and `Message`:

| `Code` | Status | Usually means |
| --- | --- | --- |
| `bad_request` | 400 | Invalid value, display name or query. |
| `unauthorized` | 401 | Wrong key, or a saved session from another app. Call `StartSession()` again. |
| `quota_exceeded` | 402 | The app used its monthly events. Upgrade the plan in the dashboard. |
| `forbidden` | 403 | WebGL origin not in **Allowed origins**, the player is banned, or the account is suspended. |
| `not_found` | 404 | No metric or leaderboard with that key. |
| `conflict` | 409 | Not expected from this client's calls. |
| `rate_limited` | 429 | Too many requests. Slow down and retry later. |
| `network` | 0 | No answer: offline, DNS, TLS, or a bad `baseUrl`. |
| `unknown` | other | Anything else. |

## Development

`Tests/Runtime` holds a PlayMode test that runs every call against a real API. It creates players and records a score, so point it at a test app. Add the package to a project's `testables` in `Packages/manifest.json`, then run it from **Window > General > Test Runner** with these env vars set before launching Unity:

| Env | |
| --- | --- |
| `ONELEADER_KEY` | Required (the test is ignored without it). A publishable key. |
| `ONELEADER_URL` | Default the hosted API. For a local API, `http://localhost:3000/v1` (Unity 2022+ also needs **Player > Allow downloads over HTTP**). |
| `ONELEADER_METRIC`, `ONELEADER_LEADERBOARD` | Default `highscore`, `alltime`. |

## License

MIT
