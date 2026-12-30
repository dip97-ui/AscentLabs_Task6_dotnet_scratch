namespace GullyScorecard;

public sealed record ExpectedInnings(string Team, string Score, string Overs, string TopScorer, string BestBowler);

public sealed record SampleMatch(string Name, string Commentary, string ExpectedSummary, IReadOnlyList<ExpectedInnings> Expected);

/// <summary>The five Task 5 commentaries, each with the scorecard worked out by hand.</summary>
public static class Samples
{
    public static IReadOnlyList<SampleMatch> All { get; } = SampleData.Load();
}
