using System.Globalization;
using System.Text;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The chat settings Lifestone keeps per character (docs/retail-ui.md section 21.2.1, a documented deviation): the two opacities and each floating chat's visibility and title. Retail keeps them in the
/// character's gameplay options on the server (<c>Option_DefaultOpacity</c> 0x10000080, <c>Option_ActiveOpacity</c> 0x10000081, and per window the <c>Option_Placement</c> 0x1000008B struct's visibility
/// 0x1000008A and title 0x1000008D; <c>PlayerModule::GetChatOptionStructure</c>, 11.6096 0x005D6450); Lifestone does not encode that archive (<c>TODO(m5-options-block-gameplayoptions)</c>), so, as the
/// masks are (M5 6 u1, D33), they are kept client-side through the layout store.
/// </summary>
public sealed class ChatWindowSettings
{
    /// <summary>The idle and active opacities, or null while none was applied (retail: no stored option).</summary>
    public (float Default, float Active)? Opacities { get; set; }

    /// <summary>The floating chats' visibility by layout tag (<c>&lt;FCH1&gt;</c> ...).</summary>
    public Dictionary<string, bool> Shown { get; } = new(StringComparer.Ordinal);

    /// <summary>The floating chats' titles by layout tag.</summary>
    public Dictionary<string, string> Titles { get; } = new(StringComparer.Ordinal);
}

/// <summary>The chat settings file: <c>LS-CHAT-&lt;world&gt;-&lt;character&gt;.txt</c>, lines <c>OPACITY &lt;default&gt; &lt;active&gt;</c>, <c>SHOWN &lt;TAG&gt; 0|1</c>, <c>TITLE &lt;TAG&gt; &lt;text&gt;</c>.</summary>
public static class ChatWindowSettingsFile
{
    /// <summary>The file's name for a character (the same cleaning as the layout file's, <see cref="ScreenLayoutFile.FileNamePart"/>); independent of the window size, as retail's options are.</summary>
    public static string Name(string world, string character) =>
        "LS-CHAT-" + ScreenLayoutFile.FileNamePart(world) + "-" + ScreenLayoutFile.FileNamePart(character) + ".txt";

    /// <summary>The file's text.</summary>
    public static string Format(ChatWindowSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var builder = new StringBuilder();
        if (settings.Opacities is { } o)
        {
            builder.Append(CultureInfo.InvariantCulture, $"OPACITY {o.Default.ToString("0.###", CultureInfo.InvariantCulture)} {o.Active.ToString("0.###", CultureInfo.InvariantCulture)}").Append('\n');
        }

        foreach (var (tag, shown) in settings.Shown.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            builder.Append("SHOWN ").Append(tag).Append(' ').Append(shown ? '1' : '0').Append('\n');
        }

        foreach (var (tag, title) in settings.Titles.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            builder.Append("TITLE ").Append(tag).Append(' ').Append(title.ReplaceLineEndings(" ")).Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Reads the text; <paramref name="badLines"/> counts the lines not understood (a blank line is not counted). An opacity that is not a finite number is a bad line; the two are clamped to 0..1 and
    /// ordered as the Chat tab's sliders keep them (<see cref="Options.ChatOptionLink.DefaultMoved"/>: the active opacity never below the idle one).
    /// </summary>
    public static ChatWindowSettings Parse(string text, out int badLines)
    {
        ArgumentNullException.ThrowIfNull(text);
        var settings = new ChatWindowSettings();
        badLines = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0)
            {
                continue;
            }

            var parts = line.Split(' ', 3);
            switch (parts[0])
            {
                case "OPACITY" when parts.Length == 3
                    && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var idle)
                    && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var active)
                    && float.IsFinite(idle) && float.IsFinite(active):
                    settings.Opacities = Options.ChatOptionLink.DefaultMoved(Math.Clamp(idle, 0f, 1f), Math.Clamp(active, 0f, 1f));
                    break;
                case "SHOWN" when parts.Length == 3 && IsTag(parts[1]) && parts[2] is "0" or "1":
                    settings.Shown[parts[1]] = parts[2] == "1";
                    break;
                case "TITLE" when parts.Length == 3 && IsTag(parts[1]):
                    settings.Titles[parts[1]] = parts[2];
                    break;
                default:
                    badLines++;
                    break;
            }
        }

        return settings;
    }

    private static bool IsTag(string tag) => tag.Length > 2 && tag[0] == '<' && tag[^1] == '>';
}
