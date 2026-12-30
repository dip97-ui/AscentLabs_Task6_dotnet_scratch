using System.Text.Json;

namespace GullyScorecard;

internal static class SampleData
{
    public static IReadOnlyList<SampleMatch> Load()
    {
        var assembly = typeof(SampleData).Assembly;
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("samples.json", StringComparison.OrdinalIgnoreCase));
        if (name is null) return [];

        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        var json = reader.ReadToEnd();
        return JsonSerializer.Deserialize<List<SampleMatch>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
    }
}
