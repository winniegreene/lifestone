using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The Oils of Rendering a new character carries, used on the training weapons its role names (<see cref="CharacterRole.OilCrafts"/>): a war mage's on her town trip, a swordsman's at the end of his first journey
/// (<see cref="CharacterRole.OilsOnFirstJourney"/>).
/// <para>ACE's craft (<c>RecipeManager.UseObjectOnTarget</c> @95ef426d): refused while busy or out of peace (<c>allow_combat_mode_crafting</c> off), no confirmation dialog for a recipe with no difficulty; the comment at its
/// <c>UpdateObj</c> notes retail likely wanted sources and targets in the pack, not equipped, so a wielded target goes to the pack first. Check before (the oil and the target held, peace), act (the use), check after (the made item
/// held, the target gone).</para>
/// </summary>
public abstract partial class StationLeg
{
    /// <summary>The wait for the made item to show in the pack after the use (Lifestone's own: the craft's ClapHands motion and the created object's 0xF745).</summary>
    private const double OilArrivalSeconds = 5;

    /// <summary>The longest wait for the server to end the action before the use (Lifestone's own bound): a pick-up from the chest holds the player busy for 0.73 s after it is confirmed.</summary>
    private const double OilFreeSeconds = 5;

    /// <summary>The targets an oil was used on this run, or was found refused for: each is tried once a run.</summary>
    private readonly HashSet<uint> _oilsTried = [];

    /// <summary>The role's crafts in their order, each with an oil of its own; a craft whose oil or target is not held is passed over. A failed craft is named and the leg goes on.</summary>
    protected IEnumerable<ActionHandle?> UseOils()
    {
        foreach (var craft in S.State.Policy.Role.OilCrafts)
        {
            foreach (var h in UseOil(craft)) { yield return h; }
        }
    }

    private IEnumerable<ActionHandle?> UseOil(OilCraft craft)
    {
        if (_oilsTried.Contains(craft.Target))
        {
            yield break;
        }

        var held = new List<uint>();
        GearInventory.Collect(S.State, held);
        uint oil = 0, target = 0, pinned = 0;
        var pins = Quartermaster.Wardrobe.For(S.State);
        foreach (var guid in held)
        {
            if (!S.State.Objects.TryGet(guid, out var o))
            {
                continue;
            }

            oil = oil == 0 && o.Weenie.WeenieClassId == OilCraft.OilWcid ? guid : oil;
            if (o.Weenie.WeenieClassId == craft.Target)
            {
                // the craft destroys its target: a pinned one is never its target (docs/instructions.md section 4, "Pins and keeps")
                pinned = pinned == 0 && pins.IsPinned(guid) ? guid : pinned;
                target = target == 0 && !pins.IsPinned(guid) ? guid : target;
            }
        }

        if (oil != 0 && target == 0 && pinned != 0)
        {
            _oilsTried.Add(craft.Target);
            LogOil($"no use: the {craft.TargetName} 0x{pinned:X8} is pinned (policy), and the oil's craft would destroy it");
        }

        if (oil == 0 || target == 0)
        {
            yield break;
        }

        _oilsTried.Add(craft.Target);
        if (InCombatMode())
        {
            var peace = S.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
            yield return peace;
            if (InCombatMode())
            {
                LogOil($"no use: the combat mode is {S.State.Self.Qualities.CombatMode}, not peace, after asking peace (ACE refuses a craft out of peace): the next visit tries again");
                _oilsTried.Remove(craft.Target);
                yield break;
            }
        }

        LogOil($"check before: Oil of Rendering 0x{oil:X8} and the {craft.TargetName} 0x{target:X8} held, peace: the oil makes it an {craft.MadeName} (recipe {craft.Recipe}, no skill, no difficulty: {craft.Gives}) (m6-academy-oil)");
        if (S.State.Self.Inventory.Find(target).Kind == InventoryPlaceKind.Equipped)
        {
            var off = S.Actions.MoveToPack(target, S.State.Self.Guid, 0, ActionSource.Automation);
            yield return off;
            if (S.State.Self.Inventory.Find(target).Kind == InventoryPlaceKind.Equipped)
            {
                LogOil($"the {craft.TargetName} stays wielded ({Describe(off)}): no use this visit (ACE's craft wants it in the pack)");
                _oilsTried.Remove(craft.Target);
                yield break;
            }
        }

        ActionHandle use;
        for (var again = false; ; again = true)
        {
            // ACE refuses a craft while the player is busy (RecipeManager.cs:45), and a pick-up's return motion keeps him so (Player.EnqueuePickupDone)
            foreach (var h in Until(() => S.Actions.UseBusyReason is null, OilFreeSeconds)) { yield return h; }
            use = S.Actions.UseWithTarget(oil, target, ActionSource.Automation);
            yield return use;
            if (again || use.Outcome is not { Code: WeenieErrorText.YoureTooBusy })
            {
                break;
            }

            LogOil($"recovery=use-after-busy: the server was busy with the action before ({Describe(use)}): the oil is used once more when it is free");
        }

        foreach (var h in Until(() => HeldOf(craft.Made).Count != 0, OilArrivalSeconds)) { yield return h; }

        var made = HeldOf(craft.Made).FirstOrDefault();
        var targetLeft = S.State.Self.Inventory.Contains(target);
        if (made != 0)
        {
            LogOil($"check after: the {craft.MadeName} 0x{made:X8} is in the pack and the {craft.TargetName} {(targetLeft ? "is still held (TODO(m6-academy-oil-target): ACE should have destroyed it)" : "is gone")} ({Describe(use)}); {craft.Next} (m6-academy-oil)");
            yield break;
        }

        LogOil($"check after: no {craft.MadeName} in the pack {OilArrivalSeconds:0} s after the use ({Describe(use)}); the {craft.TargetName} {(targetLeft ? "is still held" : "is gone")}: TODO(m6-academy-oil-failed): not tried again this trip (m6-academy-oil)");
    }

    /// <summary>True while the server last said a combat mode (melee, missile or magic), not peace.</summary>
    protected bool InCombatMode() => S.State.Self.Qualities.CombatMode is CombatModes.Melee or CombatModes.Missile or CombatModes.Magic;

    private void LogOil(FormattableString text) => Log("gear: academy oil: " + text.ToString(CultureInfo.InvariantCulture));
}
