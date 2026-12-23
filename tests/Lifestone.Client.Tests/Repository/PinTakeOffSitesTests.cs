using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// Every line of the session layer that can take a piece off her (<c>MoveToPack(</c>, <c>Unwield(</c>, <c>SendTakeOff(</c>), each with its answer to a pin (docs/instructions.md section 4, "Pins and keeps"): the one judge
/// covers it, it reads the pin by name, it takes a piece off and puts the same one back, it is a reflex that acts with a warning, it is a person's, it moves no worn piece, or it is a path pins do not reach. A new line fails here
/// until it is classed in <see cref="Sites"/>; a site gone leaves a row that matches nothing, which fails too. Not a ratchet: it lowers nothing and raises no ceiling.
/// <para>Every line that drops an item on the ground (<c>Actions.Drop(</c>, <c>Actions.SplitTo3D(</c>) is classed the same way in <see cref="DropSites"/>: a pinned piece and a kept weenie are never dropped for room, so a drop reads
/// both by name in the lines before it, or drops only what the sale's verdict picks, whose <c>order-protected</c> row holds both.</para>
/// </summary>
public sealed class PinTakeOffSitesTests
{
    private const string Session = "src/Lifestone.Client/Session/";
    private static readonly Regex TakeOff = new(@"\bMoveToPack\(|\bUnwield\(|\bSendTakeOff\(", RegexOptions.CultureInvariant);
    private static readonly Regex DropLine = new(@"\b(?:[Aa]ctions|_actions)\.(?:Drop|SplitTo3D)\(|\bActionHandle (?:Drop|SplitTo3D)\(", RegexOptions.CultureInvariant);

    /// <summary>How far before a drop its reads of the pin and the keep may stand, in lines.</summary>
    private const int ReadWindow = 30;

    private const string Send = "the send itself: its callers are classed";
    private const string Judge = "covered by the one judge (it never displaces a pinned piece)";
    private const string Reads = "reads the pin by name";
    private const string OffAndOn = "the same piece off and back on: allowed";
    private const string Reflex = "a reflex: it acts, with a warning naming the pin";
    private const string Person = "a person's own act: a pin never limits it";
    private const string PackMove = "moves no worn piece";
    private const string OtherPath = "a path pins do not reach (the melee and archer paths, the gate characters' builds and drills, the buff bot, the live test character's build)";
    private const string ReadsBoth = "reads the pin and the keep by name before the drop";
    private const string Verdict = "drops only what the sale's verdict picks: its order-protected row holds a pinned piece and a kept weenie";

    /// <summary>Each site: its file under the session layer, a fragment that names its line, and its answer.</summary>
    private static readonly (string File, string Line, string Answer)[] Sites =
    [
        ("Actions/ActionApi.cs", "public ActionHandle Unwield(", Send),
        ("Actions/ActionApi.cs", "public ActionHandle MoveToPack(", Send),
        ("Contracts/IActionApi.cs", "ActionHandle Unwield(", Send),
        ("Contracts/IActionApi.cs", "ActionHandle MoveToPack(", Send),
        ("Quartermaster/Wardrobe.Wield.cs", "var handle = SendTakeOff(session, blocker)", Send),
        ("Quartermaster/Wardrobe.Wield.cs", "public static ActionHandle SendTakeOff(", Send),
        ("Quartermaster/Wardrobe.Wield.cs", "? session.Actions.MoveToPack(blocker.Guid", Send),
        ("Quartermaster/Wardrobe.Wield.cs", ": session.Actions.Unwield(blocker.Guid", Send),
        ("Quartermaster/CarriedDrop.cs", "var off = Wardrobe.SendTakeOff(session, new WieldBlocker(guid, name))", Reads), // the owner's discard of a worn piece: the pin is read before it comes off
        ("Autopilot/ControlDrill.cs", "MoveToPack(_caster, pack, 0, ActionSource.Ui)", Person),
        ("BuffBot/BotBrainScenario.cs", ": session.Actions.MoveToPack(step.Item, step.Container, 0, ActionSource.Host)", OtherPath),
        ("BuffBot/BotKitScenario.cs", "BotKitStepKind.Pack => actions.MoveToPack(", OtherPath),
        ("Scenarios/DoraBuildScenario.cs", "DoraStepKind.Unwield => actions.MoveToPack(", OtherPath),
        ("Fighter/CasterSwap.cs", "_actions.Unwield(ammo,", OtherPath),
        ("Fighter/CasterSwap.cs", "_actions.Unwield(launcher.Guid,", OtherPath),
        ("Fighter/CasterSwap.cs", "_actions.Unwield(inHand,", OtherPath),
        ("Fighter/CasterSwap.cs", "_actions.Unwield(caster,", OtherPath),
        ("Fighter/GearRecharge.cs", "Wardrobe.SendTakeOff(session, new Quartermaster.WieldBlocker(read.Guid, piece.Name))", OtherPath),
        ("Housing/StorageTripStation.cs", "MoveToPack(item.Guid, chest.Guid,", PackMove), // a pack item only: a worn one is refused by name before, and its list holds no pin or keep (VillaSchedule.StoreList)
        ("Housing/StorageTripStation.cs", "MoveToPack(item.Guid, 0, 0,", PackMove), // the take-back: a chest item into her main pack
        ("Mage/DeathHandler.cs", "SendTakeOff(session, new Quartermaster.WieldBlocker(other.Guid, other.Name))", Reads), // the kit wand's line meets a pinned caster in hand
        ("Mage/HandsRun.cs", "Wardrobe.SendTakeOff(session, new WieldBlocker(piece.Guid, piece.Name) { Into = into })", Reads), // what is in the way of a swordsman's weapon or shield
        ("Mage/PackSorter.cs", "MoveToPack(_current.Guid, _current.Container,", PackMove),
        ("Mage/PackSorter.cs", "MoveToPack(_currentColumn.Guid, 0,", PackMove), // the side column's order: a pack or a focus moved within her own column
        ("Mage/WornRestorer.cs", "MoveToPack(guid, container, 0, ActionSource.Automation)", Judge), // the caster through BestCaster
        ("Scenarios/DeathScenario.LieDown.cs", "_undressPending = session.Actions.MoveToPack(", OtherPath),
        ("Scenarios/FightScenario.LootGear.cs", "MoveToPack(old.Guid, s.Pack,", Judge), // the WithWear copy carries the pins; a relight is off and back on
        ("Scenarios/FightScenario.LootGear.cs", "MoveToPack(s.Choice.Guid, pack,", PackMove),
        ("Scenarios/FighterBuildScenario.cs", "Wardrobe.SendTakeOff(session, new WieldBlocker(blocker, item.Name)", OtherPath),
        ("Scenarios/FighterBuildScenario.cs", "Wardrobe.SendTakeOff(session, new WieldBlocker(guid, what)", OtherPath),
        ("Scenarios/FighterBuildScenario.cs", "session.Actions.MoveToPack(entry.Guid, target,", OtherPath),
        ("Scenarios/GearScenario.cs", "_wield = Wardrobe.SendTakeOff(session, new WieldBlocker(blocker,", OtherPath),
        ("Scenarios/HuntScenario.cs", "MoveToPack(mace, source:", OtherPath),
        ("Scenarios/HuntScenario.cs", "the other ammunition", OtherPath),
        ("Scenarios/HuntScenario.cs", "the other launcher", OtherPath),
        ("Scenarios/HuntScenario.cs", "MoveToPack(stack.Guid, source:", OtherPath),
        ("Scenarios/HuntScenario.cs", "MoveToPack(ammunition, source:", OtherPath),
        ("Scenarios/HuntScenario.cs", "MoveToPack(launcher.Guid, source:", OtherPath),
        ("Scenarios/Journey/ItemManaRefillStep.cs", "MoveToPack(e.Guid, S.State.Self.Guid,", OffAndOn), // the worn-mana rewear
        ("Scenarios/Journey/PathwardenStation.cs", "SendTakeOff(S, new Quartermaster.WieldBlocker(inTheWay.Guid, inTheWay.Name) { Source = ActionSource.Host })", Reads), // the wear plan's and the shed's
        ("Scenarios/Journey/QuestStepLeg.cs", "WieldBlocker(other.Guid, other.Name) { Source = ActionSource.Host }", Reflex), // ReadyMagic: her hands must hold a caster
        ("Scenarios/Journey/QuestStepLeg.cs", "WieldBlocker(inTheWay.Guid, inTheWay.Name) { Source = source }", Reads), // the wear plan: the blocker road; a person's wear takes it off
        ("Scenarios/Journey/ResupplyStation.AcademyOil.cs", "MoveToPack(wand, S.State.Self.Guid,", Reads), // a pinned Training Wand is never the craft's target
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "MoveToPack(move.Guid, move.Container,", PackMove),
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "MoveToPack(candidate.Guid, pack.Guid,", PackMove),
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "MoveToPack(choice.Replaces, into,", Judge), // the trip's caster swap through BestCaster
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "MoveToPack(stone.Guid, S.State.Self.Guid,", PackMove), // the shed stone (a keep is read before it)
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "MoveToPack(old, into,", Reads), // WieldCaster: the mana swap offers no spare for a pinned caster (CasterInput)
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "MoveToPack(guid, into,", OffAndOn), // the caster rewield
        ("Scenarios/Journey/ResupplyStation.PackSwap.cs", "MoveToPack(move.Guid, 0,", PackMove), // the side column's order: a pack or a focus moved within her own column
        ("Scenarios/Journey/ResupplyStation.PackSwap.cs", "MoveToPack(item, into, 0,", PackMove), // the Sack's contents, out of a side pack into the main pack or the new Pack
        ("Scenarios/Journey/ResupplyStation.Leather.cs", "MoveToPack(robeGuid,", Reads), // leather-pinned
        ("Scenarios/Journey/ResupplyStation.Leather.cs", "var undo = S.Actions.MoveToPack(guid,", OffAndOn), // the undo of the pieces it put on
        ("Quartermaster/ArmourSetSwap.cs", "var move = session.Actions.MoveToPack(w.Guid,", Reads), // armour-set-pinned: a pinned piece in the set's way stops the swap before anything comes off
        ("Quartermaster/ArmourSetSwap.cs", "var undo = session.Actions.MoveToPack(guid,", OffAndOn), // the undo of the pieces it put on
        ("Scenarios/VillaProofScenario.cs", "MoveToPack(_kit, Chest,", PackMove),
        ("Scenarios/WrenStorage.cs", "MoveToPack(move.Item, move.Container, move.Slot,", PackMove),
        ("Scenarios/WrenWorkshop.cs", "MoveToPack(own.Id, source:", Reads),
        ("Scenarios/WrenWorkshop.cs", "MoveToPack(item, source:", Reads),
        ("Scenarios/WrenWorkshop.cs", "MoveToPack(piece.Id, source:", Reads),
        ("Scenarios/WrenWorkshop.cs", "if (slot != 0) yield return session.Actions.MoveToPack(item)", Reads),
    ];

    /// <summary>Each line that drops an item on the ground: its file under the session layer, a fragment that names its line, and its answer.</summary>
    private static readonly (string File, string Line, string Answer)[] DropSites =
    [
        ("Actions/ActionApi.cs", "public ActionHandle Drop(", Send),
        ("Actions/ActionApi.cs", "public ActionHandle SplitTo3D(", Send),
        ("Contracts/IActionApi.cs", "ActionHandle Drop(", Send),
        ("Contracts/IActionApi.cs", "ActionHandle SplitTo3D(", Send),
        ("Autopilot/RecoveryTable.cs", "_pending = session.Actions.Drop(stone.Guid,", ReadsBoth), // the recovery's stone shed
        ("Autopilot/AutopilotScenario.ItemDrops.cs", "session.Actions.Drop(g, ActionSource.Automation)", ReadsBoth), // the settings file's DROP words: a pinned piece or a kept weenie is refused by name (AutopilotItemDropRule)
        ("BuffBot/BotBrainScenario.cs", "session.Actions.SplitTo3D(step.Item,", OtherPath),
        ("Fighter/CorpseLooter.cs", "_exchange = actions.Drop(old.Guid,", ReadsBoth), // replacing an empty mana stone with a better one
        ("Scenarios/FightScenario.LootRoom.cs", "_pending = session.Actions.Drop(loot.Guid,", Verdict), // the field's room: CantripRoom.SellLoot
        ("Scenarios/Journey/PathwardenStation.cs", "var drop = S.Actions.Drop(g, ActionSource.Host)", ReadsBoth), // ShedOne: the shed-first's and the shed's
        ("Scenarios/Journey/ResupplyStation.cs", "var drop = S.Actions.Drop(cheapest,", Verdict), // the sale's offer
        ("Scenarios/Journey/HoltburgStations.cs", "var drop = S.Actions.Drop(loot.Guid, ActionSource.Host)", Verdict), // the refused take's room (floor, corpse, chest, villa storage): CantripRoom.SellLoot
        ("Scenarios/Journey/ResupplyStation.cs", "var drop = S.Actions.Drop(guid, ActionSource.Automation)", Verdict), // DropRefused: the offer's refusals
        ("Scenarios/Journey/ResupplyStation.Gear.cs", "var drop = S.Actions.Drop(stone.Guid,", ReadsBoth), // the gear stones' shed
        ("Scenarios/Journey/ResupplyStation.PackRules.cs", "var drop = S.Actions.Drop(guid, ActionSource.Automation)", Verdict), // the pack rules' drop
        ("Scenarios/Journey/ResupplyStation.PackSwap.cs", "var drop = S.Actions.Drop(sack.Guid,", ReadsBoth), // ShedSack: the emptied Sack no buyer took; a pinned or kept Sack is never parted with
        ("Scenarios/Journey/ResupplyStation.PackRules.cs", "var discard = S.Actions.Drop(guid, ActionSource.Automation)", ReadsBoth), // DropDiscards: the owner's discard list; a pin or a keep holds the piece
        ("Quartermaster/CarriedDrop.cs", "var drop = session.Actions.Drop(guid, ActionSource.Automation)", ReadsBoth), // the owner's discard of a piece she carries; a pin or a keep holds the piece
        ("Scenarios/DoraBuildScenario.cs", "_pending = session.Actions.Drop(item.Guid,", Verdict), // her pack clear (DoraBuild.ClearOf): the verdict's sell and drop rows, and a blocked kit piece the order-protected row does not hold
        ("Scenarios/DoraBuildScenario.cs", "? session.Actions.Drop(step.Item,", ReadsBoth), // her supply trim: a whole stack over the fit's target; a pin or a keep fails the build by name
        ("Scenarios/DoraBuildScenario.cs", ": session.Actions.SplitTo3D(step.Item,", ReadsBoth), // her supply trim: the amount over the fit's target split off a stack
    ];

    [Fact]
    public void Every_take_off_line_of_the_session_layer_is_classed_once_and_every_row_names_a_line()
    {
        var (unclassed, stale) = Scan(TakeOff, Sites, (_, _, _) => null);
        Assert.True(unclassed.Count == 0, "a line that can take a piece off her is not classed by its answer to a pin (docs/instructions.md section 4); add its row:\n" + string.Join("\n", unclassed));
        Assert.True(stale.Count == 0, "a row names no line now; remove or move it:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void Every_drop_line_of_the_session_layer_is_classed_once_and_one_that_reads_names_the_pin_and_the_keep_before_it()
    {
        var (unclassed, stale) = Scan(DropLine, DropSites, (row, lines, i) =>
        {
            if (DropSites[row].Answer != ReadsBoth)
            {
                return null;
            }

            var before = string.Join("\n", lines[Math.Max(0, i - ReadWindow)..i]);
            return before.Contains("IsPinned(", StringComparison.Ordinal) && before.Contains("ReasonOf(", StringComparison.Ordinal) ? null : $"no IsPinned( and ReasonOf( in the {ReadWindow} lines before it";
        });

        Assert.True(unclassed.Count == 0, "a line that drops an item is not classed by its answer to a pin and a keep, or does not read them (docs/instructions.md section 4); add its row or its reads:\n" + string.Join("\n", unclassed));
        Assert.True(stale.Count == 0, "a row names no line now; remove or move it:\n" + string.Join("\n", stale));
    }

    /// <summary>The lines of the session layer <paramref name="pattern"/> matches that no single row classes or <paramref name="check"/> refuses, and the rows that match no line.</summary>
    /// <param name="pattern">The lines to class.</param>
    /// <param name="sites">The rows.</param>
    /// <param name="check">The row's own check of its line (the row, the file's lines, the line's index): null when it holds, else what is missing.</param>
    private static (List<string> Unclassed, List<string> Stale) Scan(Regex pattern, (string File, string Line, string Answer)[] sites, Func<int, string[], int, string?> check)
    {
        var unclassed = new List<string>();
        var matched = new HashSet<int>();
        foreach (var path in CheckoutFiles.CSharpUnder(Session))
        {
            var file = path[Session.Length..];
            var lines = CheckoutFiles.Lines(CheckoutFiles.ReadText(path));
            for (var i = 0; i < lines.Length; i++)
            {
                var code = lines[i].TrimStart();
                if (code.StartsWith("//", StringComparison.Ordinal) || !pattern.IsMatch(code))
                {
                    continue;
                }

                var rows = Enumerable.Range(0, sites.Length).Where(r => sites[r].File == file && code.Contains(sites[r].Line, StringComparison.Ordinal)).ToList();
                if (rows.Count != 1)
                {
                    unclassed.Add($"  {file}:{i + 1}: {(rows.Count == 0 ? "no row" : $"{rows.Count} rows")}: {code}");
                    continue;
                }

                matched.Add(rows[0]);
                if (check(rows[0], lines, i) is { } missing)
                {
                    unclassed.Add($"  {file}:{i + 1}: {missing}: {code}");
                }
            }
        }

        return (unclassed, [.. Enumerable.Range(0, sites.Length).Where(r => !matched.Contains(r)).Select(r => $"  {sites[r].File}: '{sites[r].Line}'")]);
    }
}
