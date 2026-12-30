namespace GullyScorecard.Scoring;

public static class Overs
{
    /// <summary>Legal balls to cricket overs, e.g. 8 balls -> "1.2".</summary>
    public static string Format(int legalBalls) => $"{legalBalls / 6}.{legalBalls % 6}";
}
