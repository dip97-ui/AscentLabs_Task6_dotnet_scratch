namespace GullyScorecard.Domain;

public enum ExtraType { None, Wide, NoBall, Bye, LegBye }

public enum DismissalType { None, Bowled, Caught, Lbw, Stumped, RunOut }

/// <summary>One line of commentary, as extracted from the text.</summary>
public sealed record Delivery(
    string Ball,
    int OverNumber,
    string Batter,
    string Bowler,
    int RunsOffBat,
    ExtraType Extra,
    int ExtraRuns,
    bool IsWicket,
    DismissalType Dismissal,
    string OutBatter,
    string ContradictionReason = "");

public sealed record InningsInput(string Team, IReadOnlyList<Delivery> Deliveries);

public sealed record ExtractionResult(IReadOnlyList<InningsInput> Innings);

public sealed record BatterLine(string Name, int Runs, int Balls, bool Out, string Dismissal)
{
    public string Summary => $"{Runs} ({Balls})";
}

public sealed record BowlerLine(string Name, int Balls, int RunsConceded, int Wickets)
{
    public string Overs => Scoring.Overs.Format(Balls);
}

public sealed record ExtrasBreakdown(int Wides, int NoBalls, int Byes, int LegByes)
{
    public int Total => Wides + NoBalls + Byes + LegByes;
}

public sealed record InningsScorecard(
    string Team,
    int Runs,
    int Wickets,
    int LegalBalls,
    ExtrasBreakdown Extras,
    IReadOnlyList<BatterLine> Batters,
    IReadOnlyList<BowlerLine> Bowlers,
    BatterLine? TopScorer,
    BowlerLine? BestBowler,
    IReadOnlyList<Delivery> Balls)
{
    public string Overs => Scoring.Overs.Format(LegalBalls);
    public string Score => $"{Runs}/{Wickets}";
}

public sealed record Warning(string Ball, string Reason);

public sealed record MatchScorecard(
    IReadOnlyList<InningsScorecard> Innings,
    string Result,
    IReadOnlyList<Warning> Warnings,
    IReadOnlyList<Delivery> Deliveries);
