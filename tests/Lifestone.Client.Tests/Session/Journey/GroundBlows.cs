using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>A catalog ground that names no damage types (the outskirts keep their creatures under <c>outdoor.creatures</c>, the Den's targets carry none) given the bludgeon blow, so the armour scores that read the ground's damage types have an input.</summary>
internal static class GroundBlows
{
    private const uint Bludgeon = 0x4;

    public static HuntingGround WithBlows(this HuntingGround ground)
    {
        var targets = ground.Targets.Select(t => t.Role == GroundRole.Target && t.DamageTypes == 0 ? t with { DamageTypes = Bludgeon } : t).ToList();
        if (targets.Count == 0 && ground.Outdoor?.Creatures.FirstOrDefault() is { } creature)
        {
            targets.Add(new GroundTarget(creature.Wcid, creature.Name, creature.Level, GroundRole.Target) { DamageTypes = Bludgeon });
        }

        return ground with { Targets = targets };
    }
}
