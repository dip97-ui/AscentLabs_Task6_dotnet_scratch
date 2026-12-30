using GullyScorecard.Domain;
using GullyScorecard.Scoring;

namespace GullyScorecard.Tests;

public class ScoringEngineTests
{
    private static Delivery Ball(string ball, int over, string batter, string bowler, int bat = 0,
        ExtraType extra = ExtraType.None, int extraRuns = 0, bool wicket = false,
        DismissalType dismissal = DismissalType.None, string outBatter = "", string contradiction = "") =>
        new(ball, over, batter, bowler, bat, extra, extraRuns, wicket, dismissal, outBatter, contradiction);

    private static MatchScorecard Score(params InningsInput[] innings) =>
        ScoringEngine.Score(new ExtractionResult(innings));

    [Fact]
    public void Wide_adds_a_run_and_is_not_a_legal_ball()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", bat: 2),
            Ball("1.1w", 1, "Sam", "Imran", extra: ExtraType.Wide, extraRuns: 1),
            Ball("1.2", 1, "Sam", "Imran", bat: 1)
        }));

        var first = card.Innings[0];
        Assert.Equal(4, first.Runs);
        Assert.Equal(2, first.LegalBalls);
        Assert.Equal("0.2", first.Overs);
        Assert.Equal(1, first.Extras.Wides);
        Assert.Equal(3, first.Batters.Single(b => b.Name == "Sam").Runs);
        Assert.Equal(2, first.Batters.Single(b => b.Name == "Sam").Balls);
    }

    [Fact]
    public void No_ball_adds_a_run_plus_bat_runs_and_is_not_a_legal_ball()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", extra: ExtraType.NoBall, extraRuns: 1, bat: 4),
            Ball("1.1b", 1, "Sam", "Imran", bat: 1)
        }));

        var first = card.Innings[0];
        Assert.Equal(6, first.Runs);
        Assert.Equal(1, first.Extras.NoBalls);
        Assert.Equal(1, first.LegalBalls);
        Assert.Equal(5, first.Batters.Single(b => b.Name == "Sam").Runs);
        Assert.Equal(2, first.Batters.Single(b => b.Name == "Sam").Balls);
        Assert.Equal(6, first.Bowlers.Single(b => b.Name == "Imran").RunsConceded);
    }

    [Fact]
    public void Byes_and_leg_byes_count_for_the_team_but_not_the_batter_or_bowler()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", extra: ExtraType.Bye, extraRuns: 2),
            Ball("1.2", 1, "Sam", "Imran", extra: ExtraType.LegBye, extraRuns: 1)
        }));

        var first = card.Innings[0];
        Assert.Equal(3, first.Runs);
        Assert.Equal(2, first.LegalBalls);
        Assert.Equal(0, first.Batters.Single(b => b.Name == "Sam").Runs);
        Assert.Equal(0, first.Bowlers.Single(b => b.Name == "Imran").RunsConceded);
        Assert.Equal(2, first.Extras.Byes);
        Assert.Equal(1, first.Extras.LegByes);
    }

    [Fact]
    public void Caught_and_bowled_go_to_the_bowler_but_a_run_out_does_not()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", wicket: true, dismissal: DismissalType.Caught, outBatter: "Sam"),
            Ball("1.2", 1, "Ravi", "Imran", wicket: true, dismissal: DismissalType.RunOut, outBatter: "Ravi")
        }));

        var imran = card.Innings[0].Bowlers.Single(b => b.Name == "Imran");
        Assert.Equal(1, imran.Wickets);
        Assert.Equal(2, card.Innings[0].Wickets);
    }

    [Fact]
    public void Top_scorer_tie_goes_to_the_batter_who_faced_fewer_balls()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", bat: 4),
            Ball("1.2", 1, "Ravi", "Imran", bat: 2),
            Ball("1.3", 1, "Ravi", "Imran", bat: 2)
        }));

        Assert.Equal("Sam", card.Innings[0].TopScorer!.Name);
        Assert.Equal(1, card.Innings[0].TopScorer!.Balls);
    }

    [Fact]
    public void Best_bowler_tie_goes_to_the_bowler_who_conceded_fewer()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", bat: 6, wicket: true, dismissal: DismissalType.Bowled, outBatter: "Sam"),
            Ball("2.1", 2, "Ravi", "Zaid", wicket: true, dismissal: DismissalType.Bowled, outBatter: "Ravi")
        }));

        Assert.Equal("Zaid", card.Innings[0].BestBowler!.Name);
        Assert.Equal(0, card.Innings[0].BestBowler!.RunsConceded);
    }

    [Fact]
    public void Second_side_passing_the_total_wins_by_wickets_in_hand()
    {
        var card = Score(
            new InningsInput("A", new[] { Ball("1.1", 1, "Sam", "Imran", bat: 4) }),
            new InningsInput("B", new[]
            {
                Ball("1.1", 1, "Ravi", "Zaid", bat: 6),
                Ball("1.2", 1, "Anuj", "Zaid", wicket: true, dismissal: DismissalType.Bowled, outBatter: "Anuj")
            }));

        Assert.Equal("B won by 1 wicket", card.Result);
    }

    [Fact]
    public void First_side_defending_wins_by_runs()
    {
        var card = Score(
            new InningsInput("A", new[] { Ball("1.1", 1, "Sam", "Imran", bat: 6) }),
            new InningsInput("B", new[] { Ball("1.1", 1, "Ravi", "Zaid", bat: 4) }));

        Assert.Equal("A won by 2 runs", card.Result);
    }

    [Fact]
    public void Equal_totals_are_a_tie()
    {
        var card = Score(
            new InningsInput("A", new[] { Ball("1.1", 1, "Sam", "Imran", bat: 4) }),
            new InningsInput("B", new[] { Ball("1.1", 1, "Ravi", "Zaid", bat: 4) }));

        Assert.Equal("Match tied", card.Result);
    }

    [Fact]
    public void Balls_after_two_wickets_are_warned_and_left_out()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", wicket: true, dismissal: DismissalType.Bowled, outBatter: "Sam"),
            Ball("1.2", 1, "Ravi", "Imran", wicket: true, dismissal: DismissalType.Bowled, outBatter: "Ravi"),
            Ball("1.3", 1, "Anuj", "Imran", bat: 6)
        }));

        Assert.Equal(0, card.Innings[0].Runs);
        Assert.Equal("1.3", Assert.Single(card.Warnings).Ball);
        Assert.Contains("2 wickets", card.Warnings[0].Reason);
    }

    [Fact]
    public void A_batter_who_is_already_out_is_warned_and_left_out()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", wicket: true, dismissal: DismissalType.Caught, outBatter: "Sam"),
            Ball("1.2", 1, "Sam", "Imran", bat: 4)
        }));

        Assert.Equal(0, card.Innings[0].Runs);
        Assert.Equal("1.2", Assert.Single(card.Warnings).Ball);
        Assert.Contains("already out", card.Warnings[0].Reason);
    }

    [Fact]
    public void A_missing_bowler_for_an_over_is_warned_and_left_out()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", bat: 2),
            Ball("2.1", 2, "Ravi", "", bat: 4)
        }));

        Assert.Equal(2, card.Innings[0].Runs);
        var warning = Assert.Single(card.Warnings);
        Assert.Equal("2.1", warning.Ball);
        Assert.Contains("No bowler", warning.Reason);
    }

    [Fact]
    public void A_bowler_named_once_carries_within_the_over_only()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", bat: 1),
            Ball("1.2", 1, "Ravi", "", bat: 1),
            Ball("2.1", 2, "Sam", "", bat: 1)
        }));

        var imran = card.Innings[0].Bowlers.Single(b => b.Name == "Imran");
        Assert.Equal(2, imran.Balls);
        Assert.Equal(2, card.Innings[0].Runs);
        Assert.Single(card.Warnings);
    }

    [Fact]
    public void Runs_off_the_bat_on_a_wide_are_warned_and_left_out()
    {
        var card = Score(new InningsInput("A", new[]
        {
            Ball("1.1", 1, "Sam", "Imran", bat: 2, extra: ExtraType.Wide, extraRuns: 1)
        }));

        Assert.Equal(0, card.Innings[0].Runs);
        Assert.Contains("wide", Assert.Single(card.Warnings).Reason);
    }

    [Theory]
    [InlineData(0, "0.0")]
    [InlineData(6, "1.0")]
    [InlineData(7, "1.1")]
    [InlineData(13, "2.1")]
    public void Overs_are_formatted_from_legal_balls(int balls, string expected)
    {
        Assert.Equal(expected, Overs.Format(balls));
    }
}
