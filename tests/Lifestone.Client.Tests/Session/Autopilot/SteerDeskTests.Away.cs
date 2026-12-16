using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The <c>away</c> sheet over the desk rig. What this proves: the desk hands the order's pieces to the sheet, and the timed save never writes it.</summary>
public sealed partial class SteerDeskTests
{
    [Fact]
    public void The_away_sheet_judges_the_pieces_its_order_gives()
    {
        var rig = new DeskRig(output);
        rig.Drop("a", "sheet", "\"section\":\"away\",\"pieces\":[{\"guid\":\"0x8000D001\",\"name\":\"Held Ring\"}]");
        rig.Turn();
        Assert.Equal(("done", "sheet:away"), rig.Result("a"));
        using var sheet = JsonDocument.Parse(rig.Disk.Files["sheets/away.json"]);
        var piece = Assert.Single(sheet.RootElement.GetProperty("pieces").EnumerateArray());
        Assert.Equal(("Held Ring", false), (piece.GetProperty("name").GetString(), piece.GetProperty("examined").GetBoolean()));
        Assert.DoesNotContain(SteerPicture.AwaySection, SteerPicture.Sections);
    }
}
