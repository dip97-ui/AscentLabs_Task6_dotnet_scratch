namespace GullyScorecard.Gemini;

public sealed class GeminiOptions
{
    public const string Section = "Gemini";
    public string Model { get; set; } = "gemini-3.1-flash-lite";
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public int TimeoutSeconds { get; set; } = 60;
}

/// <summary>Raised when the model answered but found no innings to score. This is a content problem, not an outage.</summary>
public sealed class NoInningsFoundException(string message) : Exception(message);
