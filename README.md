# Gully Scorecard

Turns ball-by-ball gully cricket commentary into a checked scorecard. You paste commentary, the app reads it,
counts it, and shows both innings with the ball-by-ball table, the warnings for any line that breaks the rules,
and the match result. Every scored match is kept in a small database so you can see the history.

**Live:** _set after the Render deploy_
**Built for:** Ascent Labs Generative AI internship, Task 6 (Bonus)

## How it works

```
commentary ──► Gemini (structured output) ──► deliveries ──► scoring engine ──► scorecard
                    extraction only                          all the counting        + warnings
                                                                                        │
                                                                                  SQLite history
```

The model is only a parser. It turns messy Hinglish commentary into a list of deliveries (ball, batter, bowler,
runs off the bat, extra type, extra runs, wicket, dismissal). Every run, wicket, over and extra is then counted
in C# by `ScoringEngine`, so the arithmetic is testable without the model and the same input always gives the
same scorecard. `DeliveryValidator` decides which lines may be counted at all: a batter who is already out, an
over with no bowler named, a ball after two wickets, runs off the bat on a wide, or a caught/bowled/lbw/stumped
off a wide or no ball is listed in the warnings panel and left out of the totals.

### Endpoints

| Method | Path | What it does |
| --- | --- | --- |
| `GET` | `/api/health` | Service status, the model in use, whether the key is configured |
| `GET` | `/api/samples` | The five test commentaries with the scorecards worked out by hand |
| `POST` | `/api/scorecards` | `{ "commentary": "..." }` → scorecard, warnings, ball by ball; stores the match |
| `GET` | `/api/scorecards?take=20` | Match history from the database |
| `GET` | `/api/scorecards/{id}` | One stored match with its full scorecard |

Field-level validation errors come back as `400` with `{ "errors": { "commentary": "..." } }`; a Gemini outage
comes back as `503` with `{ "errors": { "gemini": "..." } }` so the UI can show the real reason.

### Layout

```
src/GullyScorecard/
  Domain/Models.cs          delivery, innings and scorecard records
  Scoring/ScoringEngine.cs  the counting: runs, wickets, overs, extras, top scorer, best bowler, result
  Scoring/DeliveryValidator.cs  contradiction detection and the warnings
  Gemini/GeminiExtractor.cs Gemini call, response schema, JSON → deliveries
  Data/AppDbContext.cs      EF Core + SQLite (match history)
  Samples/samples.json      the five Task 5 commentaries + hand-worked scorecards
  wwwroot/                  the UI (plain HTML/CSS/JS, no build step)
tests/GullyScorecard.Tests/ engine unit tests + live sample tests
```

## Run it locally

```bash
export GEMINI_API_KEY=your-key          # from aistudio.google.com/apikey
dotnet run --project src/GullyScorecard
# http://localhost:5xxx
```

The key is read from the environment only. It is never in the repository, never sent to the browser, and the
frontend has no key handling at all.

## Tests

```bash
dotnet test              # 18 engine tests, plus 5 live sample tests when GEMINI_API_KEY is set
```

The engine tests cover wide and no-ball legality, byes counting for the team and not the batter, bowler credit
for caught/bowled but not run out, both tie-breaks, the three result cases, the innings ending on two wickets,
an already-out batter, a missing bowler for an over, a bowler carrying within an over only, and overs formatting.
The sample tests run the five Task 5 commentaries through the real API and compare every innings, top scorer,
best bowler and result with the scorecards worked out by hand.

## Model choice

`gemini-3.1-flash-lite` is the default. `gemini-3.8-flash` produced the same structured output but took over
110 seconds on one commentary, which is too slow for a web request and would hit the host's request timeout.
The model is a config value (`Gemini:Model`), so it can be changed without touching code.

## What is not done

- SQLite lives on the instance. On the free host the filesystem is ephemeral, so the history resets when the
  service redeploys or restarts. A paid disk or an external database would fix that; it is not in scope here.
- The warnings depend on the model noticing the contradiction in the text. The scorer enforces the ones it can
  see from the extracted deliveries; a contradiction the model fails to flag is not caught.
- No authentication, no multi-user support, no rate limiting of its own. It is a single-purpose demo.
