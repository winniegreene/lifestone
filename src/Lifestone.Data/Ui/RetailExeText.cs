using System.Security.Cryptography;
using System.Text;

namespace Lifestone.Data.Ui;

/// <summary>
/// English lines the retail client builds into <c>acclient.exe</c> rather than the dats, read at run time from the user's own exe so Lifestone keeps no copy (the method of
/// <see cref="RetailMapNotes"/>: read-only, only the pinned 11.6096 build, virtual addresses mapped through the PE section table). See docs/retail-ui.md section 21.8.2.
/// </summary>
/// <remarks>Each address was located in the 11.6096 build as the string its function pushes (the push's operand inside the function's code).</remarks>
public sealed class RetailExeText
{
    /// <summary>The Zoom In row's line of <c>UIOption_ActionKeyMap::SetMouseTurningDefaults</c> (11.6096 0x00488A20), printed with <c>ClientSystem::AddTextToScroll</c> type 7.</summary>
    public const uint MouseTurningZoomInLine = 0x007A40B8;

    /// <summary>The Zoom Out row's line of the same function.</summary>
    public const uint MouseTurningZoomOutLine = 0x007A4070;

    /// <summary>The Config tab's camera stiffness line of <c>gmConfigUI::SetMouseTurningDefaults</c> (11.6096 0x0049EB70), printed with <c>ClientSystem::AddTextToScroll</c> type 7; it holds two <c>%f</c>.</summary>
    public const uint ConfigStiffnessLine = 0x007A9AC0;

    /// <summary>The camera adjustment speed line of the same function (two <c>%f</c>).</summary>
    public const uint ConfigAdjustmentSpeedLine = 0x007A9A70;

    /// <summary>The mouse sensitivity line of the same function (two <c>%f</c>).</summary>
    public const uint ConfigSensitivityLine = 0x007A9A20;

    /// <summary>The align-to-slope line of the same function (no field).</summary>
    public const uint ConfigAlignToSlopeLine = 0x007A99D0;

    /// <summary>The invert-mouse-look line of the same function (no field).</summary>
    public const uint ConfigInvertLine = 0x007A9978;

    /// <summary>The mouse turning line of the same function (no field).</summary>
    public const uint ConfigMouseTurningLine = 0x007A9920;

    /// <summary>The ten lines an Olthoi speaker's words become for a human hearer (<c>GetRandomOlthoiText</c>, 11.6096 0x00682710: its pushes, in the order of its roll from 1 to 10).</summary>
    public static IReadOnlyList<uint> OlthoiSpeechLines { get; } =
        [0x007FFB08, 0x007FFACC, 0x007FFAA8, 0x007FFA74, 0x007FFA40, 0x007FFA24, 0x007FF9FC, 0x007FF9C8, 0x007FF9A4, 0x007FF97C];

    /// <summary>The ten lines a human speaker's words become for an Olthoi hearer (<c>GetRandomHumanText</c>, 11.6096 0x00682870: its pushes, in its roll's order).</summary>
    public static IReadOnlyList<uint> HumanSpeechLines { get; } =
        [0x007FFC88, 0x007FFC58, 0x007FFC38, 0x007FFC04, 0x007FFBD8, 0x007FFBC4, 0x007FFB9C, 0x007FFB68, 0x007FFB3C, 0x007FFB1C];

    /// <summary>
    /// The paragraph <c>/endurance</c> prints in type 0 (<c>ClientCommunicationSystem::DoEndurance</c>, 11.6096 0x0057D3C0, pushes it at 0x0057D3DB): several sentences joined by line breaks, so it is read
    /// with <see cref="MaxParagraphLength"/> and its line breaks are kept.
    /// </summary>
    public const uint EnduranceHelpText = 0x007DF318;

    /// <summary>The virtual device's mouse-look control's name, which <c>CInputManager_WIN32::GetNameFromKey_Internal</c> (11.6096 0x00688890) gives when no override table names it.</summary>
    public const uint MouseLookName = 0x0080007C;

    /// <summary>Every line Lifestone reads, in one read.</summary>
    public static IReadOnlyList<uint> AllLines { get; } =
        [MouseTurningZoomInLine, MouseTurningZoomOutLine, ConfigStiffnessLine, ConfigAdjustmentSpeedLine, ConfigSensitivityLine, ConfigAlignToSlopeLine, ConfigInvertLine, ConfigMouseTurningLine, EnduranceHelpText,
         MouseLookName, .. OlthoiSpeechLines, .. HumanSpeechLines];

    /// <summary>The longest line accepted.</summary>
    public const int MaxLength = 256;

    /// <summary>The longest paragraph accepted (<see cref="EnduranceHelpText"/>; a paragraph may hold line breaks).</summary>
    public const int MaxParagraphLength = 4096;

    private static bool IsParagraph(uint address) => address == EnduranceHelpText;

    private readonly Dictionary<uint, string> _lines;

    private RetailExeText(Dictionary<uint, string> lines, string? problem)
    {
        _lines = lines;
        Problem = problem;
    }

    /// <summary>Why nothing was read, or null.</summary>
    public string? Problem { get; }

    /// <summary>A read that found nothing, for <paramref name="problem"/>.</summary>
    public static RetailExeText Missing(string problem) => new([], problem);

    /// <summary>Lines given directly (tests).</summary>
    public static RetailExeText From(IReadOnlyDictionary<uint, string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return new RetailExeText(new Dictionary<uint, string>(lines), null);
    }

    /// <summary>The line at <paramref name="address"/>, or null when it was not read.</summary>
    public string? Line(uint address) => _lines.TryGetValue(address, out var line) ? line : null;

    /// <summary>Reads the lines at <paramref name="addresses"/> from the exe at <paramref name="exePath"/> (read-only; the hash is checked first). Any bad line refuses the whole read.</summary>
    public static RetailExeText Read(string exePath, IReadOnlyList<uint> addresses)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        ArgumentNullException.ThrowIfNull(addresses);
        if (!File.Exists(exePath))
        {
            return Missing($"no {RetailMapNotes.ExeFileName} at {exePath}");
        }

        byte[] image;
        try
        {
            image = File.ReadAllBytes(exePath);
        }
        catch (IOException e)
        {
            return Missing($"{RetailMapNotes.ExeFileName} could not be read: {e.Message}");
        }
        catch (UnauthorizedAccessException e)
        {
            return Missing($"{RetailMapNotes.ExeFileName} could not be read: {e.Message}");
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(image));
        return hash == RetailMapNotes.PinnedSha256
            ? Parse(image, addresses)
            : Missing($"{RetailMapNotes.ExeFileName} is not the 11.6096 build the lines' addresses are for (SHA-256 {hash})");
    }

    /// <summary>Reads a null-terminated single-byte line at each address of a PE <paramref name="image"/> (no hash check).</summary>
    public static RetailExeText Parse(ReadOnlySpan<byte> image, IReadOnlyList<uint> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        if (!RetailMapNotes.PeSections.TryRead(image, out var sections, out var problem))
        {
            return Missing(problem);
        }

        var lines = new Dictionary<uint, string>();
        foreach (var address in addresses)
        {
            if (!sections.TryOffset(address, 1, out var start))
            {
                return Missing($"the line at 0x{address:X8} is outside the image");
            }

            var text = new StringBuilder();
            var ended = false;
            var paragraph = IsParagraph(address);
            var max = paragraph ? MaxParagraphLength : MaxLength;
            for (var offset = start; offset < image.Length && text.Length <= max; offset++)
            {
                var c = image[offset];
                if (c == 0)
                {
                    ended = true;
                    break;
                }

                if ((c < 0x20 && !(paragraph && c == 0x0A)) || c > 0x7E)
                {
                    return Missing($"the line at 0x{address:X8} is not printable text");
                }

                text.Append((char)c);
            }

            if (!ended || text.Length == 0)
            {
                return Missing($"the line at 0x{address:X8} is empty or does not end within {max} characters");
            }

            lines[address] = text.ToString();
        }

        return new RetailExeText(lines, null);
    }
}
