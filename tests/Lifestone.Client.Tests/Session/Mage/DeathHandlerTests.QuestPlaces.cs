using System.Numerics;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

public sealed partial class DeathHandlerTests
{
    /// <summary>
    /// He dies in a dungeon of the Lost Light quest, which is on no ground: his body is fetched by the quest's portals while Koji's round lasts as long as the quest asks for its walks on that way, and else left by that name. The way to the
    /// Halls leads through the Carved Cave, so it asks for the cave's, and so does the road from Zaikhal to the cave. The first town dungeon asks for none.
    /// </summary>
    [Theory]
    [InlineData(0x01CE011E, 50f, -45f, -18f, 3300, "halls-of-the-lost-light")]
    [InlineData(0x01CE011E, 50f, -45f, -18f, 1500, null)]
    [InlineData(0x018F0177, 73.5f, -22f, -12f, 3300, "carved-cave")]
    [InlineData(0x018F0177, 73.5f, -22f, -12f, 1500, null)]
    [InlineData(0x808A0001, 12f, 12f, 0f, 3300, "zaikhal")]
    [InlineData(0x808A0001, 12f, 12f, 0f, 1500, null)]
    [InlineData(0x01F601FA, 87.3f, -58f, -6f, 0, "lost-light-holtburg")]
    public void His_body_in_a_quests_own_place_is_fetched_while_the_round_lasts(uint cell, float x, float y, float z, int round, string? place)
    {
        var rig = new HandlerRig("tusker-burrow", spare: false, kitless: true, level: 32);
        rig.R.H.State.Policy = Policies.Swordsman();
        rig.PackItem(0x80000220, "Handy Healing Kit", 628);
        rig.Drops.Clear();
        rig.Drops.Add(0x80000220);
        rig.Worn.Snapshot(rig.R.H.State);
        rig.ExactStops = true;
        var routes = TravelRoutes.For(CharacterRole.Fighter);
        rig.Portals(routes, "holtburg-to-network", "network-to-zaikhal", "into-carved-cave", "into-halls-of-the-lost-light", "into-lost-light-holtburg");
        var journey = new JourneyTravel("Hazzard", rig.Facts, rig.Log, new RigRunner(rig.Travel), dungeon: rig.Ground);
        rig.Facts.BuffBotProfile = CharacterRole.Fighter.BuffBotRound;
        _ = new JourneyContext { Character = "Hazzard", Account = "test-tools", Log = rig.Log, Travel = journey, Spells = rig.Caster.Table, Dungeon = rig.Ground, Facts = rig.Facts, Grounds = [rig.Ground], Routes = routes };
        rig.StandAt(cell, new Vector3(x, y, z));
        rig.Die("Lich Lord");
        rig.Settle();
        rig.R.H.State.Self.Qualities.SetActiveEnchantments([.. CharacterRole.Fighter.BuffBotRound.Lines.Select(line => new ActiveEnchantment(
            new EnchantmentDesc { SpellId = (ushort)line.SpellId, Caster = BotTestId.Guid, Duration = round }, rig.Now))]);
        var handler = new DeathHandler(rig.Ground, rig.Tally, journey, rig.LegFactory, rig.Walk, rig.Kit, rig.Caster.Table, new BuffOptions(), new FightOptions { Kills = 4 }, new DeathOptions { Facts = rig.Facts, Worn = rig.Worn, AbortSeconds = 90, Fight = false }, rig.Log);
        handler.Begin(rig.View, rig.Now, DeathFacts.From(rig.Tally), respawned: true);
        rig.Run(handler);

        var trip = Assert.Single(rig.Log.Entries, e => e.Message.Contains("handler: corpse trip: ", StringComparison.Ordinal)).Message;
        Assert.Contains(place is null ? "-> leave-corpse:round-short" : "-> walk:", trip, StringComparison.Ordinal);
        Assert.Equal(place is null ? DeathLegVerdict.TripAbortRoundShort : DeathLegVerdict.TripAbortNone, handler.TripAbort);
        Assert.Equal(place is null ? 0 : 1, rig.Log.Entries.Count(e => e.Message.Contains($"stop_at={place}, then the corpse leg on foot", StringComparison.Ordinal)));
        Assert.Equal(place is null ? DeathCorpse.No : DeathCorpse.Yes, handler.Corpse);
    }
}
