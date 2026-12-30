using System.Net.Http.Json;
using System.Text.Json;
using GullyScorecard.Gemini;
using GullyScorecard.Scoring;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace GullyScorecard.Tests;

/// <summary>
/// Runs the five Task 5 commentaries through the real Gemini extraction and the scoring engine and
/// compares the result with the scorecard worked out by hand. Needs GEMINI_API_KEY in the environment.
/// </summary>
public class SampleMatchesTests
{
    public static IEnumerable<object[]> SampleIndexes()
    {
        var all = GullyScorecard.Samples.All;
        for (var i = 0; i < all.Count; i++) yield return [i];
    }

    [SkippableTheory]
    [MemberData(nameof(SampleIndexes))]
    public async Task Sample_scores_match_the_hand_worked_scorecard(int index)
    {
        var key = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        Skip.If(string.IsNullOrWhiteSpace(key), "GEMINI_API_KEY is not set, so the live extraction test is skipped.");

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["GEMINI_API_KEY"] = key,
            ["Gemini:Model"] = Environment.GetEnvironmentVariable("GEMINI_MODEL") ?? "gemini-3.1-flash-lite"
        }).Build();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        var extractor = new GeminiExtractor(http, configuration, NullLogger<GeminiExtractor>.Instance);

        var sample = GullyScorecard.Samples.All[index];
        var extraction = await extractor.ExtractAsync(sample.Commentary, CancellationToken.None);
        var card = ScoringEngine.Score(extraction);

        Assert.Equal(sample.Expected.Count, card.Innings.Count);
        for (var i = 0; i < sample.Expected.Count; i++)
        {
            var expected = sample.Expected[i];
            var actual = card.Innings[i];
            Assert.Equal(expected.Team, actual.Team);
            Assert.Equal(expected.Score, actual.Score);
            Assert.Equal(expected.Overs, actual.Overs);
            Assert.Equal(expected.TopScorer, $"{actual.TopScorer!.Name} {actual.TopScorer.Runs}");
            Assert.Equal(expected.BestBowler, $"{actual.BestBowler!.Name} {actual.BestBowler.Wickets}/{actual.BestBowler.RunsConceded}");
        }

        var expectedResult = sample.ExpectedSummary.Split(" - ").Last().Replace(" (deliberately messy Hinglish)", "");
        Assert.Equal(expectedResult, card.Result);
        Assert.Empty(card.Warnings);
    }
}
