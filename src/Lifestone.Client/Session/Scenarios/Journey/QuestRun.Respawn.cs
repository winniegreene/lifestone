using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A pick-up from a creature the server makes again (<see cref="QuestStep.RespawnSeconds"/>; docs/session.md section 58): what she finds at its place decides, so the step goes on where it stood after a death, a restart, a fight on the way in
/// or an earlier step that took another thing from the same corpse. It stands: she kills it. It lies dead: she takes the thing from its corpse. It is gone: she waits for it, fighting what comes.
/// </summary>
public sealed partial class QuestRun
{
    /// <inheritdoc />
    private protected override IReadOnlyList<uint> WantedFromKills =>
        [.. _quest.Steps.Where(s => s is { Kind: QuestStepKind.PickUp, RespawnSeconds: not null }).Select(s => s.Item!.Wcid!.Value).Where(wcid => CountHeld(wcid) == 0)];

    private IEnumerable<ActionHandle?> PickUpFromCreature(QuestStep step, int respawnSeconds)
    {
        var c = CultureInfo.InvariantCulture;
        var (wcid, name, item) = (step.Target!.Wcid!.Value, step.Target.Name, step.Item!.Wcid!.Value);
        if (CountHeld(item) > 0)
        {
            Log($"pick-up: {step.Item.Name} ({item}) is held already: {name} is left alone");
            yield break;
        }

        var (cell, near) = LastPlace is { Point: { } point } place ? (Cell(place.Cell), point) : (Here().CellId, Here().Origin);
        var left = new HashSet<uint>(); // the corpses she looked for the thing in, or could not open
        var fought = double.NegativeInfinity;
        double? until = null; // the end of the wait; null before it begins
        bool Something() => LiveAttacker() != 0 || NearestLiving(wcid, cell, near) != 0 || CorpseOf(name, cell, near, left) != 0;
        while (CountHeld(item) == 0)
        {
            if (LiveAttacker() != 0)
            {
                foreach (var h in DefendIfAttacked()) { yield return h; }

                fought = S.Clock.Now;
            }
            else if (NearestLiving(wcid, cell, near) != 0)
            {
                foreach (var h in KillOne(wcid, name, cell, near, new Victim(), waits: false)) { yield return h; }

                foreach (var h in PeaceMode()) { yield return h; }

                fought = S.Clock.Now;
            }
            else if (CorpseOf(name, cell, near, left) is var corpse && corpse != 0)
            {
                Log(string.Create(c, $"pick-up: {name} lies dead (0x{corpse:X8}, {Distance(corpse):0.0} m): {step.Item.Name} is looked for in its corpse"));
                Say(AutopilotPlain.LootsTheKill(name));
                foreach (var h in TakeFrom(corpse, step.Item, sought: true)) { yield return h; }

                if (LiveAttacker() == 0) // an attack ends the look: the corpse is opened again after the fight
                {
                    left.Add(corpse);
                }
            }
            else if (S.Clock.Now - fought < CorpseSeconds)
            {
                foreach (var h in Until(Something, fought + CorpseSeconds - S.Clock.Now)) { yield return h; } // the corpse of the last kill
            }
            else if (until is not { } end)
            {
                RoundForTheWait(step, name, respawnSeconds);
                until = S.Clock.Now + respawnSeconds;
                Log(string.Create(c, $"pick-up: no living {name} ({wcid}) within {SearchMetres:0} m of its place: waiting up to {respawnSeconds} s for it to come back"));
                Say(AutopilotPlain.WaitsForItsReturn(name, respawnSeconds));
            }
            else if (S.Clock.Now < end)
            {
                foreach (var h in Until(Something, end - S.Clock.Now)) { yield return h; }
            }
            else
            {
                Stop("pick-up:creature-away", $"no living {name} ({wcid}) near its place within its respawn of {respawnSeconds} s, and no corpse of the name holds {step.Item.Name}");
            }
        }
    }

    /// <summary>The corpse of a <paramref name="name"/> nearest <paramref name="near"/>, in the landblock of <paramref name="cell"/> within <see cref="QuestStepLeg.SearchMetres"/>, that she has not looked in; or 0.</summary>
    private uint CorpseOf(string name, uint cell, Vector3 near, HashSet<uint> left) =>
        S.State.Objects.All
            .Where(o => o.Position is { } p && p.CellId >> 16 == cell >> 16 && Vector3.Distance(p.Origin, near) <= SearchMetres
                && (o.DescriptionFlags & WorldObjectTable.CorpseFlag) != 0 && MageLootRules.IsCorpseOf(o.Name, name) && !left.Contains(o.Guid) && !HeldNothingWanted(o.Guid))
            .OrderBy(o => Vector3.Distance(o.Position!.Value.Origin, near))
            .Select(o => o.Guid)
            .FirstOrDefault();
}
