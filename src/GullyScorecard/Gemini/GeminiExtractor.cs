using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GullyScorecard.Domain;

namespace GullyScorecard.Gemini;

/// <summary>
/// Turns free-form commentary into structured deliveries. The model only extracts; every run,
/// wicket and extra is counted afterwards by <see cref="Scoring.ScoringEngine"/>.
/// </summary>
public sealed class GeminiExtractor(HttpClient http, IConfiguration config, ILogger<GeminiExtractor> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const string SystemInstruction = """
        You are a cricket scorecard clerk for gully cricket. Read ball-by-ball commentary and return
        one JSON object that matches the schema exactly. No prose, no extra fields.

        Counting rules the deliveries must follow:
        1. A wide adds 1 run (or the number stated), is not a legal ball, is charged to the bowler, and is never credited to the batter.
        2. A no ball adds 1 run plus any runs off the bat; it is not a legal ball, it is charged to the bowler, and the bat runs go to the batter.
        3. A bye or leg bye is a legal ball, counts for the team, is not credited to the batter and is not charged to the bowler.
        4. Six legal balls make an over.
        5. Two wickets end the innings.
        6. Bowled, caught, lbw and stumped are credited to the bowler. A run out is not.
        7. Keep the exact ball label from the commentary. Do not renumber after extras.
        8. The commentary may be English, Hindi or Hinglish ("ek run" = 1, "do run" = 2, "teen run" = 3, "chauka" = 4, "chhakka" = 6, "wide" = wide, "no ball" = no ball, "OUT" = wicket).

        Bowler attribution:
        - A bowler named for an over applies to every ball in that over.
        - Never carry a bowler into a different over. If no bowler is named anywhere in an over, leave bowler empty and set contradiction_reason to "No bowler named for this over".

        Contradictions (set contradiction_reason, short plain English, and leave the ball to the scorer to exclude):
        - a batter who is already out appears again, or is dismissed twice: "<name> is already out"
        - a ball appears after two wickets have fallen: "Innings already ended after 2 wickets"
        - runs off the bat on a wide: "Runs off the bat cannot be scored on a wide"
        - bowled, caught, lbw or stumped off a wide or no ball.
        Otherwise contradiction_reason must be an empty string.
        """;

    public async Task<ExtractionResult> ExtractAsync(string commentary, CancellationToken ct)
    {
        var apiKey = config["GEMINI_API_KEY"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new GeminiUnavailableException("GEMINI_API_KEY is not set on the server.");

        var options = config.GetSection(GeminiOptions.Section).Get<GeminiOptions>() ?? new GeminiOptions();
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = SystemInstruction } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = commentary } } } },
            generationConfig = new
            {
                temperature = 0,
                responseMimeType = "application/json",
                responseSchema = Schema()
            }
        };

        var url = $"{options.BaseUrl.TrimEnd('/')}/models/{options.Model}:generateContent";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json")
        };
        request.Headers.Add("x-goog-api-key", apiKey);

        using var response = await http.SendAsync(request, ct);
        var payload = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Gemini returned {Status}: {Body}", (int)response.StatusCode, Truncate(payload));
            var message = response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => "The Gemini key is rate limited right now. Try again in a minute.",
                HttpStatusCode.ServiceUnavailable => "Gemini is busy right now. Try again in a minute.",
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "The Gemini key was rejected by the API.",
                _ => $"Gemini returned {(int)response.StatusCode}."
            };
            throw new GeminiUnavailableException(message);
        }

        var text = ExtractText(payload);
        if (string.IsNullOrWhiteSpace(text))
            throw new GeminiUnavailableException("Gemini returned an empty response.");

        ExtractedPayload? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<ExtractedPayload>(text, Json);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Gemini response was not valid JSON: {Body}", Truncate(text));
            throw new GeminiUnavailableException("Gemini returned something that was not valid JSON.");
        }

        if (parsed?.Innings is null || parsed.Innings.Count == 0)
            throw new GeminiUnavailableException("Gemini found no innings in that commentary.");

        return new ExtractionResult(parsed.Innings.Select(i => new InningsInput(
            string.IsNullOrWhiteSpace(i.Team) ? "Innings" : i.Team!.Trim(),
            (i.Deliveries ?? []).Select(ToDelivery).ToList())).ToList());
    }

    private static Delivery ToDelivery(ExtractedDelivery d) => new(
        d.Ball ?? "",
        d.OverNumber,
        d.Batter ?? "",
        d.Bowler ?? "",
        Math.Max(0, d.RunsOffBat),
        ParseExtra(d.ExtraType),
        Math.Max(0, d.ExtraRuns),
        d.IsWicket,
        ParseDismissal(d.DismissalType),
        d.OutBatter ?? "",
        d.ContradictionReason ?? "");

    private static ExtraType ParseExtra(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "wide" => ExtraType.Wide,
        "no_ball" or "no ball" => ExtraType.NoBall,
        "bye" => ExtraType.Bye,
        "leg_bye" or "leg bye" => ExtraType.LegBye,
        _ => ExtraType.None
    };

    private static DismissalType ParseDismissal(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "bowled" => DismissalType.Bowled,
        "caught" => DismissalType.Caught,
        "lbw" => DismissalType.Lbw,
        "stumped" => DismissalType.Stumped,
        "run_out" or "run out" => DismissalType.RunOut,
        _ => DismissalType.None
    };

    private static string ExtractText(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            return "";
        var parts = candidates[0].GetProperty("content").GetProperty("parts");
        var sb = new StringBuilder();
        foreach (var part in parts.EnumerateArray())
            if (part.TryGetProperty("text", out var t)) sb.Append(t.GetString());
        return sb.ToString();
    }

    private static string Truncate(string value) => value.Length <= 400 ? value : value[..400] + "...";

    private static object Schema() => new
    {
        type = "object",
        properties = new
        {
            innings = new
            {
                type = "array",
                items = new
                {
                    type = "object",
                    properties = new
                    {
                        team = new { type = "string" },
                        deliveries = new
                        {
                            type = "array",
                            items = new
                            {
                                type = "object",
                                properties = new
                                {
                                    ball = new { type = "string" },
                                    over_number = new { type = "integer" },
                                    batter = new { type = "string" },
                                    bowler = new { type = "string" },
                                    runs_off_bat = new { type = "integer" },
                                    extra_type = new { type = "string", @enum = new[] { "none", "wide", "no_ball", "bye", "leg_bye" } },
                                    extra_runs = new { type = "integer" },
                                    is_wicket = new { type = "boolean" },
                                    dismissal_type = new { type = "string", @enum = new[] { "none", "bowled", "caught", "lbw", "stumped", "run_out" } },
                                    out_batter = new { type = "string" },
                                    contradiction_reason = new { type = "string" }
                                },
                                required = new[] { "ball", "over_number", "batter", "bowler", "runs_off_bat", "extra_type", "extra_runs", "is_wicket", "dismissal_type", "out_batter", "contradiction_reason" }
                            }
                        }
                    },
                    required = new[] { "team", "deliveries" }
                }
            }
        },
        required = new[] { "innings" }
    };

    private sealed class ExtractedPayload
    {
        [JsonPropertyName("innings")] public List<ExtractedInnings>? Innings { get; set; }
    }

    private sealed class ExtractedInnings
    {
        [JsonPropertyName("team")] public string? Team { get; set; }
        [JsonPropertyName("deliveries")] public List<ExtractedDelivery>? Deliveries { get; set; }
    }

    private sealed class ExtractedDelivery
    {
        [JsonPropertyName("ball")] public string? Ball { get; set; }
        [JsonPropertyName("over_number")] public int OverNumber { get; set; }
        [JsonPropertyName("batter")] public string? Batter { get; set; }
        [JsonPropertyName("bowler")] public string? Bowler { get; set; }
        [JsonPropertyName("runs_off_bat")] public int RunsOffBat { get; set; }
        [JsonPropertyName("extra_type")] public string? ExtraType { get; set; }
        [JsonPropertyName("extra_runs")] public int ExtraRuns { get; set; }
        [JsonPropertyName("is_wicket")] public bool IsWicket { get; set; }
        [JsonPropertyName("dismissal_type")] public string? DismissalType { get; set; }
        [JsonPropertyName("out_batter")] public string? OutBatter { get; set; }
        [JsonPropertyName("contradiction_reason")] public string? ContradictionReason { get; set; }
    }
}

public sealed class GeminiUnavailableException(string message) : Exception(message);
