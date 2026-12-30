using GullyScorecard.Domain;

namespace GullyScorecard.Scoring;

public sealed record ValidatedInnings(string Team, IReadOnlyList<Delivery> Counted, IReadOnlyList<Warning> Warnings);

/// <summary>
/// Decides which commentary lines may be counted. A line that contradicts the rules is
/// kept out of the totals and reported with its ball number and a plain reason.
/// </summary>
public static class DeliveryValidator
{
    public static ValidatedInnings Validate(InningsInput innings)
    {
        var counted = new List<Delivery>();
        var warnings = new List<Warning>();
        var outBatters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wickets = 0;
        var overBowler = new Dictionary<int, string>();
        var inningsOver = false;

        foreach (var delivery in innings.Deliveries)
        {
            var d = delivery;
            string? reason = null;

            if (!string.IsNullOrWhiteSpace(d.ContradictionReason))
                reason = d.ContradictionReason.Trim();
            else if (inningsOver)
                reason = "Innings already ended after 2 wickets";
            else if (!string.IsNullOrWhiteSpace(d.Bowler))
                overBowler[d.OverNumber] = d.Bowler.Trim();
            else if (overBowler.TryGetValue(d.OverNumber, out var known))
                d = d with { Bowler = known };

            if (reason is null && string.IsNullOrWhiteSpace(d.Bowler))
                reason = "No bowler named for this over";

            if (reason is null && !string.IsNullOrWhiteSpace(d.Batter) && outBatters.Contains(d.Batter))
                reason = $"{d.Batter} is already out";

            if (reason is null && d.Extra == ExtraType.Wide && d.RunsOffBat > 0)
                reason = "Runs off the bat cannot be scored on a wide";

            if (reason is null && (d.Extra == ExtraType.Wide || d.Extra == ExtraType.NoBall)
                               && d.IsWicket
                               && d.Dismissal is DismissalType.Bowled or DismissalType.Caught or DismissalType.Lbw or DismissalType.Stumped)
                reason = "Bowled, caught, lbw and stumped cannot happen off a wide or no ball";

            if (reason is not null)
            {
                warnings.Add(new Warning(d.Ball, reason));
                continue;
            }

            counted.Add(d);

            if (d.IsWicket)
            {
                wickets++;
                var outName = string.IsNullOrWhiteSpace(d.OutBatter) ? d.Batter : d.OutBatter;
                if (!string.IsNullOrWhiteSpace(outName)) outBatters.Add(outName);
                if (wickets >= 2) inningsOver = true;
            }
        }

        return new ValidatedInnings(innings.Team, counted, warnings);
    }
}
