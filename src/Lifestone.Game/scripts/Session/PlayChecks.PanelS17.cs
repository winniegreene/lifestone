using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// The examine window's re-ask, creature view and words (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"). This file is the slice's alone: its checks on the stand-in, run by PlayChecks.Panels.cs after
// the built pages' checks, and its creature rows run by PlayChecks.Examine.cs in the second session, where the stand-in vendor stands. Every row ends in peace with the window closed, so the examine rows that read a one-shot
// answer are not re-asked.
public sealed partial class PlayChecks
{
    /// <summary>The stand-in chest of the words item (beside the examine rows' chest).</summary>
    public const uint ExamineWordsChestGuid = 0x80000B1E;

    /// <summary>
    /// The words item's tables (a placeholder for ACE's loot roll, <c>TODO(m5-standin-magic-item)</c>): an imbue, attuned and bonded, retained, unique, a level range, a use level and skill, item XP, a rare number and a craftsman, so
    /// the frame shows the lines <c>Appraisal_ShowSpecialProperties</c>, <c>ShowLevelLimitInfo</c>, <c>ShowUsageLimitInfo</c>, <c>ShowItemLevelInfo</c>, <c>ShowCraftsman</c> and <c>ShowRareInfo</c> write.
    /// </summary>
    private static readonly StandInMagicItem ExamineWordsMagic = new([1033u], ArcaneLore: 50, Spellcraft: 100, Mana: 300, MaxMana: 300, Workmanship: 5, Value: 900)
    {
        ExtraInts = ImmutableDictionary<uint, int>.Empty.Add(179, 0x1).Add(114, 1).Add(33, 1).Add(279, 1).Add(86, 30).Add(87, 80).Add(369, 20).Add(319, 5).Add(320, 1).Add(17, 42),
        ExtraBools = ImmutableDictionary<uint, bool>.Empty.Add(91, true),
        ExtraInt64s = ImmutableDictionary<uint, long>.Empty.Add(5, 1000).Add(4, 2500),
        ExtraStrings = ImmutableDictionary<uint, string>.Empty.Add(25, "Stand-in Smith"),
    };

    /// <summary>
    /// The slice's rows that need no creature: the window follows the selection and hides when it clears (<c>examine-follows-the-selection</c>); a known spell shows the spell window (<c>examine-spell-shown</c>); the words item shows its
    /// new lines (<c>examine-words-shown</c>). The creature rows are <see cref="ExamineCreatureChecksAsync"/>'s.
    /// </summary>
    private async Task PanelS17ChecksAsync(GamePlayScreen shell)
    {
        const string followName = "examine-follows-the-selection";
        const string wordsName = "examine-words-shown";
        const string spellName = "examine-spell-shown";
        if (_host.Session is not { } session || _host.StandIn is not { } server || shell.PanelHost?.Examine is not { } examine)
        {
            foreach (var name in (ReadOnlySpan<string>)[followName, wordsName, spellName])
            {
                Check(name, false, "setup: no session, no stand-in levers or no examine panel");
            }

            return;
        }

        examine.Close(); // an earlier slice's row may have left the window open or an answer awaited
        await EnterModeAsync(session, CombatMode.NonCombat);

        // --- the selection: the window follows a new selection and hides when it clears. RecvNotice_SelectionChanged (0x004AB750) follows only a shown window, so it is shown first on another pack item ---
        var kit = PanelFramesPlan.KitInPack(session.State);
        var first = session.State.Self.Inventory.Pack.Select(static e => e.Guid).FirstOrDefault(g => g != kit);
        var fills = examine.Fills;
        var shownFirst = kit != 0 && first != 0 && examine.Open(first) && await WaitFor(() => examine.Fills > fills && !examine.Pending && examine.IsOpen, 10.0);
        _mode.Selection.Select(kit);
        var followed = shownFirst && await WaitFor(() => examine.ShownGuid == kit && examine.IsOpen, 1.0);
        _mode.Selection.Select(0);
        var hidden = await WaitFor(() => !examine.IsOpen, 1.0);
        Check(followName, followed && hidden, string.Create(CultureInfo.InvariantCulture, $"first=0x{first:X8} shown_first={shownFirst} kit=0x{kit:X8} followed={followed} hidden={hidden} shown=0x{examine.ShownGuid:X8}"));
        examine.Close();

        // --- the spell window: the spellbook's first listed cell examined as its right press does (UiItemList.Examine, UIElement_ItemList::ListenToElementMessage param 8 -> ClientUISystem::ExamineSpell), filled from the
        // SpellTable with no server answer ---
        var book = shell.PanelControllers?.ControllersOf(GameSpellbookPage.Page).OfType<GameSpellbookPage>().FirstOrDefault();
        var bookOpened = book is not null && await OpenPanelAsync(shell, GameSpellbookPage.Page, 6);
        var bookFilled = bookOpened && await WaitFor(() => session.SpellTableLoaded.IsCompleted && !book!.IsFilling, 20.0); // bounded: the table's load and the list's staged fill
        var spellCell = bookFilled ? book!.List.Items.OfType<UiItem>().FirstOrDefault(static c => c.SpellId != 0) : null;
        var known = spellCell?.SpellId ?? 0;
        var pressed = spellCell is not null && book!.List.Examine(spellCell);
        var spellShown = pressed && examine.IsOpen && examine.Kind == ExamineKind.Spell && examine.ShownSpell == known && examine.Title == session.Spell(known)?.Name;
        Check(spellName, spellShown, string.Create(CultureInfo.InvariantCulture, $"book={book is not null} opened={bookOpened} filled={bookFilled} spell={known} pressed={pressed} kind={examine.Kind} title='{examine.Title}' school='{examine.SpellPage?.School}' lines=[{string.Join(" | ", examine.SpellPage?.Lines ?? [])}]"));
        examine.Close();
        if (bookOpened)
        {
            await ClosePanelAsync(shell, GameSpellbookPage.Page);
        }

        // --- the words: a stand-in item with the new tables, examined in its chest ---
        await CloseViewedAsync(session);
        var placed = server.PlaceChest(ExamineWordsChestGuid, new Vector3(1.5f, 2f, 0f), ("Smock", StandInSmockWcid, 1));
        var item = placed is null ? 0 : server.StockMagicItem(ExamineWordsChestGuid, "Stand-in Words Wand", 2472, ExamineWordsMagic);
        var present = placed is not null && await WaitFor(() => session.State.Objects.Contains(ExamineWordsChestGuid), 10.0);
        var open = present ? session.Actions.OpenContainer(ExamineWordsChestGuid, ActionSource.Host) : null;
        var opened = open is not null && await WaitFor(() => open.IsCompleted, 15.0) && open.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        fills = examine.Fills;
        if (opened)
        {
            examine.Open(item);
        }

        var shown = opened && await WaitFor(() => examine.Fills > fills && !examine.Pending && examine.ShownGuid == item, 10.0);
        string[] wanted = ["This item cannot be further imbued.", "Restricted to characters of Levels 30 to 80.", "Use requires level 20.", "Item Level: 2 / 5", "Rare #42", "Created by Stand-in Smith."];
        var properties = examine.Lines.FirstOrDefault(static l => l.StartsWith("Properties: ", StringComparison.Ordinal)) ?? string.Empty;
        var missing = wanted.Where(w => !examine.Lines.Contains(w)).ToArray();
        Check(
            wordsName,
            shown && missing.Length == 0 && properties.Contains("Critical Strike", StringComparison.Ordinal) && properties.Contains("Attuned", StringComparison.Ordinal) && properties.Contains("Retained", StringComparison.Ordinal),
            $"opened={opened} shown={shown} properties='{properties}' missing=[{string.Join(" | ", missing)}] lines=[{string.Join(" | ", examine.Lines)}]");
        if (_framesDirectory is not null && shown)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.ExamineWordsFrame);
            RestoreLightsHud();
        }

        examine.Close();
        await CloseViewedAsync(session);
        server.Remove(ExamineWordsChestGuid);
    }

    /// <summary>
    /// The slice's creature rows, on Thelnoth (the first session holds no creature, so <see cref="ExamineChecksAsync"/> runs them in the second, in his shop): the busy count follows the awaited answer
    /// (<c>examine-busy-count-follows-the-answer</c>); the creature view is served and framed (<c>examine-creature-view-served</c>); the window re-asks the creature only out of peace (<c>examine-poll-asks-again-in-combat</c>).
    /// Every row ends in peace with the window closed.
    /// </summary>
    private async Task ExamineCreatureChecksAsync(IGameSessionView session, GameExaminePanel examine)
    {
        const string busyName = "examine-busy-count-follows-the-answer";
        const string viewName = "examine-creature-view-served";
        const string pollName = "examine-poll-asks-again-in-combat";
        var vendorHere = await WaitFor(() => session.State.Objects.Contains(VendorThelnothGuid), 10.0); // the vendor-present wait (bounded, 10 s)
        if (_host.StandIn is not { } server || _ui?.Manager is not { } manager || !vendorHere)
        {
            foreach (var name in (ReadOnlySpan<string>)[busyName, viewName, pollName])
            {
                Check(name, false, $"setup: stand_in={_host.StandIn is not null} manager={_ui?.Manager is not null} vendor_present={vendorHere}");
            }

            return;
        }

        var q = session.State.Self.Qualities;
        examine.Close(); // the counts below are deltas from a closed window
        await EnterModeAsync(session, CombatMode.NonCombat);

        // --- the busy count: one up from Open to the answer (a delta: portal space and other owners raise the same count) ---
        var busyBefore = manager.Busy.Count;
        var fills = examine.Fills;
        var buildsBefore = examine.ViewBuilds;
        examine.Open(VendorThelnothGuid);
        var busyDuring = manager.Busy.Count;
        var answered = await WaitFor(() => examine.Fills > fills && !examine.Pending, 10.0);
        await Frames(1);
        Check(
            busyName,
            answered && busyDuring == busyBefore + 1 && manager.Busy.Count == busyBefore && examine.CurrentGuid == VendorThelnothGuid && examine.AwaitingGuid == 0,
            string.Create(CultureInfo.InvariantCulture, $"answered={answered} busy={busyBefore}->{busyDuring}->{manager.Busy.Count} current=0x{examine.CurrentGuid:X8} awaiting=0x{examine.AwaitingGuid:X8}"));

        // --- the creature view: built from the vendor's object, framed from its box, a re-ask's answer does not rebuild it (the default) ---
        var view = examine.View;
        var preview = view?.Preview;
        var setup = session.State.Objects.TryGet(VendorThelnothGuid, out var vendor) ? vendor.FigureFields().SetupId : 0;
        var framed = view is not null && view.CameraPosition.Y < view.Box.Min.Y && view.Box.Size.Z > 0f;
        var buildsAfterFirst = examine.ViewBuilds;
        var builtByFirst = buildsAfterFirst - buildsBefore;
        if (_framesDirectory is not null && preview is not null)
        {
            HideLightsHud(); // the developer HUD would cover the window
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.ExamineCreatureViewFrame);
            RestoreLightsHud();
        }

        (_firstStatRowsBacking, _firstStatRowsSettled) = await StatRowsBackingAsync(); // the stat rows' backing at one answer, before the re-asks repaint them (PlayChecks.Examine.cs)

        // --- the re-ask: none in peace; out of peace, a poll whose answer reaches the window; none again back in peace ---
        var pollsBefore = examine.Polls;
        await WaitSeconds(1.5);
        var peacePolls = examine.Polls - pollsBefore;
        var caster = await HoldCasterAsync(session);
        var inMagic = await EnterModeAsync(session, CombatMode.Magic);
        var health = examine.VitalLines.Count > 0 ? examine.VitalLines[0] : string.Empty;
        server.SetNextCreatureHealth(40);
        pollsBefore = examine.Polls;
        fills = examine.Fills;
        var polled = await WaitFor(() => examine.Polls > pollsBefore && examine.Fills > fills, 3.0);
        var healthAfter = examine.VitalLines.Count > 0 ? examine.VitalLines[0] : string.Empty;
        var rebuilt = examine.ViewBuilds != buildsAfterFirst;
        await EnterModeAsync(session, CombatMode.NonCombat);
        await StowAsync(session, caster);
        await Frames(2);
        var pollsAtPeace = examine.Polls;
        await WaitSeconds(1.5);
        var laterPolls = examine.Polls - pollsAtPeace;
        Check(
            viewName,
            view is not null && preview is not null && preview.Setup.Id == setup && builtByFirst == 1 && framed && !rebuilt,
            string.Create(CultureInfo.InvariantCulture, $"view={(view is null ? "none" : "served")} setup=0x{preview?.Setup.Id ?? 0:X8} object_setup=0x{setup:X8} builds={builtByFirst} camera={view?.CameraPosition} box_min={view?.Box.Min} rebuilt_by_poll={rebuilt}"));
        Check(
            pollName,
            peacePolls == 0 && inMagic && polled && healthAfter != health && laterPolls == 0 && q.CombatMode == CombatModes.NonCombat,
            string.Create(CultureInfo.InvariantCulture, $"peace_polls={peacePolls} in_magic={inMagic} polled={polled} health='{health}'->'{healthAfter}' later_polls={laterPolls} mode={q.CombatMode}"));

        examine.Close();
    }

    /// <summary>Asks the server for <paramref name="mode"/> and waits for its 0x02CD (bounded, 10 s); true when the quality reads it.</summary>
    private async Task<bool> EnterModeAsync(IGameSessionView session, CombatMode mode)
    {
        var change = session.Actions.SetCombatMode(mode, ActionSource.Host);
        var done = await WaitFor(() => change.IsCompleted, 10.0);
        return done && session.State.Self.Qualities.CombatMode == (int)mode;
    }

    /// <summary>Runs frames for <paramref name="seconds"/> of the frame clock (bounded by the frames it takes).</summary>
    private async Task WaitSeconds(double seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        await WaitFor(() => DateTime.UtcNow >= until, seconds + 1.0);
    }
}
