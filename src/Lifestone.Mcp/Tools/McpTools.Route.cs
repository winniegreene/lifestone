using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// <c>route</c>: the reply to "send her to this place" (docs/session.md section 217.9), read only. It reads one generated ground's files from the grounds folder of the checkout (<c>cache/auto-ground/ready/&lt;character&gt;</c>)
/// and answers the route, her odds at levels 60, 80 and 100, what is not proved yet and what is not known yet, and the order's tries. It sends nothing: the hunt order is a separate <c>instruct</c> on "go". The odds are lines in the
/// answer and never a reason to refuse it.
/// </summary>
public sealed partial class McpTools
{
    private static readonly Regex GroundKey = new(@"^auto-[a-z0-9][a-z0-9\-]{0,80}$", RegexOptions.CultureInvariant);
    private static readonly Regex CharacterName = new(@"^[A-Za-z0-9][A-Za-z0-9 \-]{0,39}$", RegexOptions.CultureInvariant);

    private ToolSpec RouteTool() => new(
        "route",
        "Read only: the route to a generated place (a ground whose key starts auto-; catalog kind=grounds lists the embedded ones), her odds of dying at levels 60, 80 and 100 on the way in and at the spot, what is not proved yet, what is not known yet (each with the command that answers it), and the order's tries. It sends nothing; say go and instruct a hunt order. A route fails only when she cannot get through it; the odds are shown, never a gate.",
        Schema(("ground", Text("The generated ground's key, such as auto-small-icecave-01e6."), true), ("her", Text("The character whose grounds folder to read; omitted: the one folder there is."), false)),
        true,
        (args, _) => Task.FromResult(RouteAnswer(args)));

    private ToolAnswer RouteAnswer(JsonObject args)
    {
        var key = Arg(args, "ground");
        if (key is null || !GroundKey.IsMatch(key))
        {
            return ToolAnswer.Refused("bad-args: ground is a generated ground's key, such as auto-small-icecave-01e6");
        }

        if (Arg(args, "her") is { } her && !CharacterName.IsMatch(her))
        {
            return ToolAnswer.Refused("bad-args: her is a character's name");
        }

        var ready = FindGroundsFolder();
        if (ready is null || !Directory.Exists(ready))
        {
            return ToolAnswer.Refused("no-grounds: the checkout holds no cache/auto-ground/ready folder: pwsh -File tools\\grounds-ready.ps1 -Her <her> gathers one");
        }

        var characters = Directory.GetDirectories(ready);
        var folder = Arg(args, "her") is { } named
            ? Path.Combine(ready, named)
            : characters.Length == 1 ? characters[0] : null;
        if (folder is null || !Directory.Exists(folder))
        {
            return ToolAnswer.Refused($"bad-args: name her ({string.Join(", ", characters.Select(Path.GetFileName))}): the grounds folder is per character");
        }

        var dir = Path.Combine(folder, key);
        var profile = Path.Combine(dir, key + ".json");
        if (!File.Exists(profile))
        {
            return ToolAnswer.Refused($"unknown-ground: {Path.GetFileName(folder)}'s grounds folder holds no '{key}': either no route to it was generated, or the generator found she cannot get through it (pwsh -File tools\\grounds-ready.ps1 -Her {Path.GetFileName(folder)} -Rebuild -Only {key})");
        }

        string? Read(string suffix) => File.Exists(Path.Combine(dir, key + suffix)) ? File.ReadAllText(Path.Combine(dir, key + suffix)) : null;
        try
        {
            return new ToolAnswer(CleanTree(RouteReply.Compose(new RouteReply.GroundTexts(key, File.ReadAllText(profile), Read(".travel.json"), Read(".proof.json"), Read(".odds.json")))));
        }
        catch (Exception e) when (e is FormatException or System.Text.Json.JsonException or IOException)
        {
            return ToolAnswer.Refused($"bad-file: the files of '{key}' do not read: {e.Message}");
        }
    }

    // cache/auto-ground/ready of the checkout that holds the run folder (cache/avatar/<run>): the game and the grounds it loaded share one checkout.
    private string? FindGroundsFolder()
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(_run.Directory)); dir is not null; dir = dir.Parent)
        {
            var ready = Path.Combine(dir.FullName, "cache", "auto-ground", "ready");
            if (Directory.Exists(ready))
            {
                return ready;
            }
        }

        return null;
    }
}
