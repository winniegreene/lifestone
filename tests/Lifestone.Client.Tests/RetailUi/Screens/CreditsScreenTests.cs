using System.Diagnostics;
using System.Globalization;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.StandIn;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Screens;

/// <summary>
/// The credits (<see cref="CreditsScreen"/>, gmCreditsUI; docs/retail-ui.md section 18.1) over the user's dats: the layout the screen reads, the roll from character management's Credits button,
/// the pictures in the layout's order and at their images' size, the leave through Please Wait (Escape, Enter, the roll's end), the alternate roll with Ctrl and Alt, and the picture-removal glitch.
/// Every id and value is read from the dats at run time; the credit text is never written out.
/// </summary>
public sealed class CreditsScreenTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private LoginRig Rig(UiRetailGlitches glitches = UiRetailGlitches.None) => new(
        fixture,
        h =>
        {
            StandInSessions.CharacterSelect(h, new StandInCharacter("Credits Watcher"));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        },
        glitches: glitches);

    private static CreditsScreen OpenCredits(LoginRig rig)
    {
        rig.ToCharacterManagement();
        Assert.True(rig.Click(rig.Element<UiButton>(CharacterManagementScreen.CreditsButtonId)));
        rig.Frame();
        rig.Frame();
        Assert.Equal(UiModes.Credits, rig.Flow.CurrentMode);
        return Assert.IsType<CreditsScreen>(rig.Flow.CurrentScreen);
    }

    private static int CountCredits(LoginRig rig, uint table)
    {
        var strings = rig.Manager.Services.Strings!;
        var n = 1;
        while (strings.TryGetString(new UiStringRef(StringHash.Tokenize(CreditsRules.StringToken + n.ToString(CultureInfo.InvariantCulture)), table), out _))
        {
            n++;
        }

        return n - 1;
    }

    private static void Key(LoginRig rig, int dik)
    {
        rig.Manager.Input.KeyDown(dik);
        rig.Manager.Input.KeyUp(dik);
    }

    [RequiresLocalDatsFact]
    public void The_credits_layout_holds_what_the_screen_reads()
    {
        using var rig = Rig();
        var manager = rig.Manager;
        var fields = new[] { CreditsRules.TextField, CreditsRules.AlternateTextField };
        var tables = new List<uint>();
        var pictures = new List<uint[]>();
        foreach (var id in fields)
        {
            var field = Assert.IsAssignableFrom<UiElement>(manager.CreateRootElement(CreditsRules.LayoutEnum, id));
            Assert.True(field.TryGetEnumProperty(CreditsRules.TextElementProperty, out var textId));
            Assert.IsAssignableFrom<Lifestone.Client.RetailUi.Text.UiTextElement>(field.GetChildRecursive(textId));
            Assert.True(field.TryGetDataIdProperty(CreditsRules.StringTableProperty, out var table));
            Assert.True(field.TryGetFloatProperty(CreditsRules.SpeedProperty, out var speed) && speed > 0);
            Assert.True(CountCredits(rig, table) > 0);
            tables.Add(table);
            manager.DeleteElement(field);
        }

        foreach (var id in new[] { CreditsRules.PictureField, CreditsRules.AlternatePictureField })
        {
            var field = Assert.IsAssignableFrom<UiElement>(manager.CreateRootElement(CreditsRules.LayoutEnum, id));
            Assert.True(field.InqProperty(CreditsRules.PicturesProperty, out var property));
            pictures.Add([.. Assert.IsType<UiArrayProperty>(property).Items.OfType<UiDataIdProperty>().Select(static p => p.Value)]);
            manager.DeleteElement(field);
        }

        Assert.NotEqual(tables[0], tables[1]); // the alternate roll has its own table
        Assert.NotEmpty(pictures[0]);
        Assert.Equal(pictures[0], pictures[1]); // and the same pictures
    }

    [RequiresLocalDatsFact]
    public void Credits_open_from_character_management_and_roll()
    {
        using var rig = Rig();
        var watch = Stopwatch.StartNew();
        var screen = OpenCredits(rig);
        watch.Stop();

        Assert.False(screen.IsAlternate);
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs);
        var field = Assert.IsAssignableFrom<UiElement>(rig.Manager.Roots.Single(r => r.ElementId == CreditsRules.TextField));
        Assert.True(field.TryGetDataIdProperty(CreditsRules.StringTableProperty, out var table));
        Assert.Equal(CountCredits(rig, table), screen.StringCount);
        Assert.True(field.TryGetFloatProperty(CreditsRules.SpeedProperty, out var speed));
        Assert.Equal(speed, screen.Speed);
        Assert.True(screen.TextHeight > screen.FieldHeight);
        Assert.Equal(CreditsRules.Duration(screen.FieldHeight, screen.TextHeight, screen.StringCount + 1, speed), screen.Duration, 9);
        Assert.Contains(rig.Log.Lines, static l => l.Contains("gmCreditsUI: the credits roll", StringComparison.Ordinal));

        var startTop = screen.TextTop!.Value;
        rig.Run(screen.Duration / 2);
        Assert.False(screen.Leaving);
        Assert.Equal(CreditsRules.TextTop(screen.FieldHeight, screen.TextHeight, screen.Progress), screen.TextTop);
        Assert.True(screen.TextTop < startTop);

        Assert.NotEmpty(screen.Pictures);
        Assert.Equal(screen.PictureSet.Take(screen.PictureIds.Count), screen.PictureIds.Take(screen.PictureSet.Count)); // element 0 first, then the array's order
        var images = rig.Manager.Services.Images!;
        foreach (var (picture, did) in screen.Pictures.Zip(screen.PictureIds.Skip(screen.PictureIds.Count - screen.Pictures.Count)))
        {
            if (images.TryGetImage(did, out var image) == UiImageLookup.Ready)
            {
                Assert.Equal((image!.Width, image.Height), (picture.Box.Width, picture.Box.Height));
            }
        }

        // A new judge is report-only: the times are written out, not asserted. The screen's own build is the roll line's build_ms (gather_ms, append_ms, layout_ms); the stopwatch here
        // also holds the way there (the login screens to character management, the click and two frames).
        Console.WriteLine(rig.Log.Lines.First(static l => l.Contains("gmCreditsUI: the credits roll", StringComparison.Ordinal)));
        Console.WriteLine($"credits: to character management, the click and the roll's build {watch.ElapsedMilliseconds} ms for {screen.StringCount} strings, text {screen.TextHeight} px, field {screen.FieldHeight} px, speed {screen.Speed}, roll {screen.Duration:0.0} s");
    }

    [RequiresLocalDatsFact]
    public void Escape_shows_please_wait_and_returns_to_character_management_leaving_nothing_behind()
    {
        using var rig = Rig();
        var screen = OpenCredits(rig);

        Key(rig, DikScanCodes.Escape);

        Assert.True(screen.Leaving);
        Assert.IsType<UiWaitDialog>(rig.Dialog(screen.WaitDialog));
        rig.Frame();
        rig.Frame();
        Assert.IsType<CharacterManagementScreen>(rig.Flow.CurrentScreen);
        Assert.Empty(rig.Manager.Dialogs.OpenDialogs);
        Assert.DoesNotContain(rig.Manager.Roots, static r => r.ElementId is CreditsRules.TextField or CreditsRules.PictureField);
        Assert.True(rig.Manager.IsDisplayForced); // the login screens keep the forced display
    }

    [RequiresLocalDatsFact]
    public void Enter_leaves_too()
    {
        using var rig = Rig();
        var screen = OpenCredits(rig);

        Key(rig, DikScanCodes.Return);
        rig.Frame();
        rig.Frame();

        Assert.True(screen.Leaving);
        Assert.IsType<CharacterManagementScreen>(rig.Flow.CurrentScreen);
    }

    [RequiresLocalDatsFact]
    public void The_end_of_the_roll_leaves_by_itself()
    {
        using var rig = Rig();
        var screen = OpenCredits(rig);

        rig.Frame(screen.Duration + 1);

        Assert.True(screen.Leaving);
        Assert.True(screen.TextTop <= -screen.TextHeight); // the last frame still moved the text off the top
        rig.Frame();
        Assert.IsType<CharacterManagementScreen>(rig.Flow.CurrentScreen);
    }

    [RequiresLocalDatsFact]
    public void Ctrl_and_Alt_held_give_the_alternate_roll_and_Shift_cancels_it()
    {
        using var rig = Rig();
        rig.ToCharacterManagement();
        rig.Manager.Input.KeyDown(DikScanCodes.LControl);
        rig.Manager.Input.KeyDown(DikScanCodes.LMenu);
        var screen = OpenCredits(rig);

        Assert.True(screen.IsAlternate);
        var field = Assert.IsAssignableFrom<UiElement>(rig.Manager.Roots.Single(r => r.ElementId == CreditsRules.AlternateTextField));
        Assert.True(field.TryGetDataIdProperty(CreditsRules.StringTableProperty, out var table));
        Assert.Equal(CountCredits(rig, table), screen.StringCount);

        rig.Manager.Input.KeyDown(DikScanCodes.LShift);
        Key(rig, DikScanCodes.Escape);
        rig.Frame();
        rig.Frame();
        var again = OpenCredits(rig);
        Assert.False(again.IsAlternate); // Shift as well: the normal roll
    }

    [RequiresLocalDatsFact]
    public void Retail_flag_keeps_retails_picture_removal()
    {
        static int SharedTops(CreditsScreen screen) => screen.Pictures.Count - screen.Pictures.Select(static p => p.Box.Y0).Distinct().Count();

        using var fixedRig = Rig();
        var lifestone = OpenCredits(fixedRig);
        using var retailRig = Rig(UiRetailGlitches.CreditsPictures);
        var retail = OpenCredits(retailRig);
        var seconds = Math.Min(lifestone.Duration, retail.Duration) * 0.6;

        fixedRig.Run(seconds);
        retailRig.Run(seconds);

        Assert.Equal(0, SharedTops(lifestone));
        Assert.True(SharedTops(retail) > 0, "retail's removal places a picture exactly on the one before it");
        Assert.True(retail.Pictures.Count > lifestone.Pictures.Count); // and keeps the ones that left
    }
}
