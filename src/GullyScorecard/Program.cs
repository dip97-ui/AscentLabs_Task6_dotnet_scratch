using System.Text.Json;
using GullyScorecard;
using GullyScorecard.Data;
using GullyScorecard.Domain;
using GullyScorecard.Gemini;
using GullyScorecard.Scoring;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Data Source=" + Path.Combine(builder.Environment.ContentRootPath, "gully.db");
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

builder.Services.AddHttpClient<GeminiExtractor>(client => client.Timeout = TimeSpan.FromSeconds(120));
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.Section));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    model = app.Configuration["Gemini:Model"] ?? "gemini-3.8-flash",
    keyConfigured = !string.IsNullOrWhiteSpace(app.Configuration["GEMINI_API_KEY"])
}));

app.MapGet("/api/samples", () => Results.Ok(Samples.All));

app.MapGet("/api/scorecards", async (AppDbContext db, int take = 20) =>
{
    var matches = await db.Matches
        .OrderByDescending(m => m.CreatedAt)
        .Take(Math.Clamp(take, 1, 100))
        .Select(m => new { m.Id, m.CreatedAt, m.Teams, m.ResultLine, m.Runs1, m.Wickets1, m.Runs2, m.Wickets2, m.WarningCount })
        .ToListAsync();
    return Results.Ok(matches);
});

app.MapGet("/api/scorecards/{id:int}", async (AppDbContext db, int id) =>
{
    var match = await db.Matches.FindAsync(id);
    if (match is null) return Results.NotFound(new { errors = new { id = "No scorecard with that id." } });
    return Results.Ok(new
    {
        match.Id,
        match.CreatedAt,
        match.Teams,
        match.ResultLine,
        match.Commentary,
        scorecard = JsonSerializer.Deserialize<MatchScorecard>(match.ScorecardJson, ScoreJson.Default)
    });
});

app.MapPost("/api/scorecards", async (ScoreRequest request, AppDbContext db, GeminiExtractor extractor, ILogger<Program> logger, CancellationToken ct) =>
{
    var errors = new Dictionary<string, string>();
    var commentary = (request.Commentary ?? "").Trim();

    if (commentary.Length == 0)
        errors["commentary"] = "Paste some ball-by-ball commentary first.";
    else if (commentary.Length < 20)
        errors["commentary"] = "That is too short to be a match. Paste the full ball-by-ball lines.";
    else if (commentary.Length > 20000)
        errors["commentary"] = "That is over 20,000 characters. Score one match at a time.";

    if (errors.Count > 0) return Results.BadRequest(new { errors });

    ExtractionResult extraction;
    try
    {
        extraction = await extractor.ExtractAsync(commentary, ct);
    }
    catch (NoInningsFoundException ex)
    {
        return Results.Json(new { errors = new { commentary = ex.Message } }, statusCode: StatusCodes.Status422UnprocessableEntity);
    }
    catch (GeminiUnavailableException ex)
    {
        return Results.Json(new { errors = new { gemini = ex.Message } }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (TaskCanceledException)
    {
        return Results.Json(new { errors = new { gemini = "Gemini took too long to answer. Try again." } }, statusCode: StatusCodes.Status504GatewayTimeout);
    }

    var scorecard = ScoringEngine.Score(extraction);

    if (scorecard.Deliveries.Count == 0)
        return Results.BadRequest(new { errors = new { commentary = "No countable balls were found in that commentary." } });

    var teams = string.Join(" v ", scorecard.Innings.Select(i => i.Team));
    var record = new MatchRecord
    {
        CreatedAt = DateTimeOffset.UtcNow,
        Teams = teams,
        ResultLine = scorecard.Result,
        Runs1 = scorecard.Innings.ElementAtOrDefault(0)?.Runs ?? 0,
        Wickets1 = scorecard.Innings.ElementAtOrDefault(0)?.Wickets ?? 0,
        Runs2 = scorecard.Innings.ElementAtOrDefault(1)?.Runs ?? 0,
        Wickets2 = scorecard.Innings.ElementAtOrDefault(1)?.Wickets ?? 0,
        WarningCount = scorecard.Warnings.Count,
        Commentary = commentary,
        ScorecardJson = JsonSerializer.Serialize(scorecard, ScoreJson.Default)
    };

    db.Matches.Add(record);
    await db.SaveChangesAsync(ct);
    logger.LogInformation("Scored match {Id} for {Teams}: {Result}", record.Id, teams, scorecard.Result);

    return Results.Created($"/api/scorecards/{record.Id}", new
    {
        record.Id,
        record.CreatedAt,
        record.Teams,
        scorecard
    });
});

app.Run();

internal static class ScoreJson
{
    public static readonly JsonSerializerOptions Default = new(JsonSerializerDefaults.Web);
}

public sealed record ScoreRequest(string? Commentary);

public partial class Program;
