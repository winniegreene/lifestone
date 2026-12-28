using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A pick-up from a creature the server makes again (<see cref="QuestStep.RespawnSeconds"/>; docs/session.md section 58): what she finds at its place decides, so the step goes on where it stood after a death, a restart or an
/// earlier step that took another thing from the same corpse. It stands: she kills and loots it. It lies dead: she takes the thing from its corpse. It is gone: she waits for it, fighting what comes.
/// </summary>
public sealed partial class QuestRun
{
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
        if (NearestLiving(wcid, cell, near) == 0 && CorpseAt(name, cell, near) is var corpse && corpse != 0)
        {
            Log(string.Create(c, $"pick-up: {name} lies dead (0x{corpse:X8}, {Distance(corpse):0.0} m): {step.Item.Name} is looked for in its corpse"));
            foreach (var h in Loot(new Victim { Guid = corpse, Name = name, Corpse = corpse }, step.Item)) { yield return h; }

            if (CountHeld(item) > 0)
            {
                yield break;
            }
        }

        var until = S.Clock.Now + respawnSeconds;
        if (NearestLiving(wcid, cell, near) == 0)
        {
            RoundForTheWait(step, name, respawnSeconds);
            Log(string.Create(c, $"pick-up: no living {name} ({wcid}) within {SearchMetres:0} m of its place: waiting up to {respawnSeconds} s for it to come back"));
            Say(AutopilotPlain.WaitsForItsReturn(name, respawnSeconds));
        }

        while (NearestLiving(wcid, cell, near) == 0 && S.Clock.Now < until)
        {
            foreach (var h in Until(() => NearestLiving(wcid, cell, near) != 0 || LiveAttacker() != 0, until - S.Clock.Now)) { yield return h; }

            foreach (var h in DefendIfAttacked()) { yield return h; }
        }

        if (NearestLiving(wcid, cell, near) == 0)
        {
            Stop("pick-up:creature-away", $"no living {name} ({wcid}) near its place within its respawn of {respawnSeconds} s, and no corpse of it holds {step.Item.Name}");
        }

        foreach (var h in KillAndLoot(step)) { yield return h; }
    }

    /// <summary>The nearest corpse of a <paramref name="name"/> in the landblock of <paramref name="cell"/> within <see cref="QuestStepLeg.SearchMetres"/> of <paramref name="near"/>, or 0.</summary>
    private uint CorpseAt(string name, uint cell, Vector3 near)
    {
        var called = MageLootRules.CorpseNameOf(name);
        return S.State.Objects.All
            .Where(o => o.Position is { } p && p.CellId >> 16 == cell >> 16 && Vector3.Distance(p.Origin, near) <= SearchMetres && string.Equals(o.Weenie.Name, called, StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => Vector3.Distance(o.Position!.Value.Origin, near))
            .Select(o => o.Guid)
            .FirstOrDefault();
    }
}
