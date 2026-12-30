namespace GullyScorecard.Gemini;

public sealed class GeminiOptions
{
    public const string Section = "Gemini";
    public string Model { get; set; } = "gemini-3.1-flash-lite";
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public int TimeoutSeconds { get; set; } = 60;
}
