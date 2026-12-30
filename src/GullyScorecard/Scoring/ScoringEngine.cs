using GullyScorecard.Domain;

namespace GullyScorecard.Scoring;

/// <summary>
/// Counts a validated innings. All arithmetic lives here so it can be tested without the model.
/// </summary>
public static class ScoringEngine
{
    public static MatchScorecard Score(ExtractionResult extraction)
    {
        var innings = new List<InningsScorecard>();
        var warnings = new List<Warning>();
        var allDeliveries = new List<Delivery>();

        foreach (var raw in extraction.Innings)
        {
            var validated = DeliveryValidator.Validate(raw);
            warnings.AddRange(validated.Warnings);
            allDeliveries.AddRange(validated.Counted);
            innings.Add(CountInnings(raw.Team, validated.Counted));
        }

        return new MatchScorecard(innings, ResultLine(innings), warnings, allDeliveries);
    }

    private static InningsScorecard CountInnings(string team, IReadOnlyList<Delivery> deliveries)
    {
        var batters = new Dictionary<string, BatterAccumulator>(StringComparer.OrdinalIgnoreCase);
        var bowlers = new Dictionary<string, BowlerAccumulator>(StringComparer.OrdinalIgnoreCase);
        int runs = 0, wickets = 0, legalBalls = 0;
        int wides = 0, noBalls = 0, byes = 0, legByes = 0;

        foreach (var d in deliveries)
        {
            var isLegal = d.Extra != ExtraType.Wide && d.Extra != ExtraType.NoBall;
            if (isLegal) legalBalls++;

            switch (d.Extra)
            {
                case ExtraType.Wide: wides += d.ExtraRuns; break;
                case ExtraType.NoBall: noBalls += d.ExtraRuns; break;
                case ExtraType.Bye: byes += d.ExtraRuns; break;
                case ExtraType.LegBye: legByes += d.ExtraRuns; break;
            }

            runs += d.ExtraRuns + d.RunsOffBat;

            if (!string.IsNullOrWhiteSpace(d.Batter))
            {
                var bat = batters.TryGetValue(d.Batter, out var b) ? b : batters[d.Batter] = new BatterAccumulator();
                bat.Runs += d.RunsOffBat;
                if (d.Extra != ExtraType.Wide) bat.Balls++;
                if (d.IsWicket && (string.IsNullOrWhiteSpace(d.OutBatter) || Names.Match(d.OutBatter, d.Batter)))
                {
                    bat.Out = true;
                    bat.Dismissal = Describe(d.Dismissal);
                }
            }

            if (!string.IsNullOrWhiteSpace(d.Bowler))
            {
                var bowl = bowlers.TryGetValue(d.Bowler, out var w) ? w : bowlers[d.Bowler] = new BowlerAccumulator();
                if (isLegal) bowl.Balls++;
                if (d.Extra is ExtraType.Wide or ExtraType.NoBall) bowl.RunsConceded += d.ExtraRuns + d.RunsOffBat;
                else if (d.Extra == ExtraType.None) bowl.RunsConceded += d.RunsOffBat;
                if (d.IsWicket && d.Dismissal is DismissalType.Bowled or DismissalType.Caught or DismissalType.Lbw or DismissalType.Stumped)
                    bowl.Wickets++;
            }

            if (d.IsWicket) wickets++;
        }

        var batterLines = batters
            .Select(kv => new BatterLine(Names.Clean(kv.Key), kv.Value.Runs, kv.Value.Balls, kv.Value.Out, kv.Value.Dismissal))
            .OrderByDescending(b => b.Runs).ThenBy(b => b.Balls).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var bowlerLines = bowlers
            .Select(kv => new BowlerLine(Names.Clean(kv.Key), kv.Value.Balls, kv.Value.RunsConceded, kv.Value.Wickets))
            .OrderByDescending(b => b.Wickets).ThenBy(b => b.RunsConceded).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var topScorer = batterLines.Where(b => b.Balls > 0).OrderByDescending(b => b.Runs).ThenBy(b => b.Balls).FirstOrDefault();
        var bestBowler = bowlerLines.OrderByDescending(b => b.Wickets).ThenBy(b => b.RunsConceded).FirstOrDefault();

        return new InningsScorecard(team, runs, wickets, legalBalls,
            new ExtrasBreakdown(wides, noBalls, byes, legByes), batterLines, bowlerLines, topScorer, bestBowler,
            deliveries);
    }

    /// <summary>Second side wins by wickets in hand if it passes the total, otherwise the first side wins by runs.</summary>
    public static string ResultLine(IReadOnlyList<InningsScorecard> innings)
    {
        if (innings.Count < 2) return innings.Count == 1 ? "Only one innings in the commentary" : "No innings found";

        var first = innings[0];
        var second = innings[1];

        if (second.Runs > first.Runs)
        {
            var wicketsInHand = 2 - second.Wickets;
            return $"{second.Team} won by {wicketsInHand} wicket{(wicketsInHand == 1 ? "" : "s")}";
        }
        if (first.Runs > second.Runs)
        {
            var margin = first.Runs - second.Runs;
            return $"{first.Team} won by {margin} run{(margin == 1 ? "" : "s")}";
        }
        return "Match tied";
    }

    private static string Describe(DismissalType type) => type switch
    {
        DismissalType.RunOut => "run out",
        DismissalType.Lbw => "lbw",
        DismissalType.Bowled => "bowled",
        DismissalType.Caught => "caught",
        DismissalType.Stumped => "stumped",
        _ => ""
    };

    private sealed class BatterAccumulator { public int Runs; public int Balls; public bool Out; public string Dismissal = ""; }
    private sealed class BowlerAccumulator { public int Balls; public int RunsConceded; public int Wickets; }
}

internal static class Names
{
    public static bool Match(string a, string b) =>
        string.Equals(Clean(a), Clean(b), StringComparison.OrdinalIgnoreCase);

    public static string Clean(string name) =>
        string.Join(' ', name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
