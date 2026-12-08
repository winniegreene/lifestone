using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The spell components a character's first settings file marks DROP (<c>component-drops.json</c>, docs/session.md section 220): every spell component of the world but scarabs, scarab peas and
/// Prismatic Tapers, by name, with the SELECT that listed them in the file's <c>sources</c>.
/// </summary>
public static class AutopilotComponentDrops
{
    private const string ResourceName = "Lifestone.Client.Session.Autopilot.component-drops.json";

    private static readonly Lazy<IReadOnlyList<string>> Loaded = new(Load);

    /// <summary>The names, in the file's order.</summary>
    public static IReadOnlyList<string> Names => Loaded.Value;

    private static IReadOnlyList<string> Load()
    {
        using var stream = typeof(AutopilotComponentDrops).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded (Lifestone.Client.csproj)");
        using var doc = JsonDocument.Parse(stream);
        var names = new List<string>();
        foreach (var e in doc.RootElement.GetProperty("names").EnumerateArray())
        {
            var name = e.GetString();
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException($"{ResourceName}: names holds an empty name");
            }

            names.Add(name);
        }

        return names.AsReadOnly();
    }
}
