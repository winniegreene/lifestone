using Lifestone.Client.Session;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The facts and figures that were typed in more than one place and now have one owner (docs/automation-engine.md section 8): each owner holds the value its copies had, and each copy that is reachable from here reads it.
/// A copy that is private, or typed again, is held by the ratchet concerns of <c>EngineRatchetTests</c>.
/// </summary>
public sealed class FoldedFactOwnersTests
{
    [Fact]
    public void Each_fact_owner_holds_the_value_its_copies_had_typed()
    {
        Assert.Equal(273u, WeenieIds.Pyreal);
        Assert.Equal(0x10u, ItemTypeIds.Creature);
        Assert.Equal(0x001Du, WeenieErrorText.YoureTooBusy);
        Assert.Equal(7u, ChatTypeIds.Magic);
        Assert.Equal(0xA9B4013Fu, ShopLeg.RenaldFrontRoomCell);
        Assert.Equal(87u, AppraisalIds.ItemEfficiency);
        Assert.Equal(628u, FighterKit.HealingKitWcid);
        Assert.Equal(377u, FighterKit.PotionWcid);
        Assert.Equal(20631u, GearKit.PrismaticTaperWcid);
        Assert.Equal(1237u, DrainPicker.LevelI);
        Assert.Equal(200.0 / 3.0, ArmorReport.ArmorMod);
        Assert.Equal((1u, 3u, 5u), (MageTemplate.MaxHealth, MageTemplate.MaxStamina, MageTemplate.MaxMana));
        Assert.Equal(10.0, HostileReach.HeardSeconds);
        Assert.Equal(30.0, FightScenario.RestAsideSeconds);
        Assert.Equal(0.09, FightRates.SeedSecondsPerMana);
    }

    [Fact]
    public void Every_copy_of_the_pyreal_reads_the_one_owner_and_the_wire_layer_agrees()
    {
        uint[] copies =
        [
            BotKit.PyrealWcid, SellRules.PyrealWcid, VillaFacts.PyrealWcid, DeathDropModel.CoinWcid, GearKit.PyrealWcid,
            StandInItemKind.PyrealWcid, StandInWorld.PyrealWcid,
            HousePayment.PyrealWcid, // the wire layer cannot read the client's owner
        ];
        Assert.All(copies, copy => Assert.Equal(WeenieIds.Pyreal, copy));
    }

    [Fact]
    public void Every_copy_of_a_kit_wcid_reads_its_kit_and_the_server_mods_taper_agrees()
    {
        Assert.Equal(FighterKit.HealingKitWcid, StationItems.KitWcid);
        Assert.Equal(FighterKit.HealingKitWcid, StandInWorld.HandyKitWcid);
        Assert.Equal(FighterKit.PotionWcid, StationItems.PotionWcid);
        Assert.Equal(FighterKit.PotionWcid, StandInWorld.HealingPotionWcid);
        Assert.Equal(GearKit.PrismaticTaperWcid, FociComponents.PrismaticTaperWcid);
        Assert.Equal(GearKit.PrismaticTaperWcid, BuffBotWire.TaperWcid); // the server mod's shared file cannot read the client's owner
    }

    [Fact]
    public void Every_copy_of_the_creature_item_type_reads_the_one_owner()
    {
        Assert.All(
            new[] { HostileReach.CreatureItemType, StandInSessions.CreatureItemType, StandInWorld.HandyKitTargetType },
            copy => Assert.Equal(ItemTypeIds.Creature, copy));
    }

    [Fact]
    public void Every_copy_of_the_too_busy_code_and_the_magic_chat_type_reads_the_one_owner()
    {
        uint[] busy = [ActionApi.BusyUseDoneCode, AttackTrackerBase.TooBusyCode, HealLaneTracker.TooBusyCode, SuicideTracker.YoureTooBusy, CastAttempt.BusyCode, BuffBotStation.YoureTooBusy, StandInWorld.YoureTooBusy];
        Assert.All(busy, copy => Assert.Equal(WeenieErrorText.YoureTooBusy, copy));
        Assert.Equal(ActionReason.Busy, ActionReasons.FromCode(WeenieErrorText.YoureTooBusy));

        uint[] magic = [BotEars.MagicChatType, CastChatProof.MagicChatType, VitaeLedger.MagicChatType, DeathTally.MagicChatType, FightTally.MagicChatType, (uint)StandInWorld.MagicChat];
        Assert.All(magic, copy => Assert.Equal(ChatTypeIds.Magic, copy));
    }

    [Fact]
    public void Every_copy_of_the_vitals_ids_the_cells_the_efficiency_the_drain_and_the_armour_reads_the_one_owner()
    {
        Assert.Equal((MageTemplate.MaxHealth, MageTemplate.MaxStamina, MageTemplate.MaxMana), (FighterTemplate.MaxHealth, FighterTemplate.MaxStamina, FighterTemplate.MaxMana));
        Assert.Equal(MageTemplate.MaxStamina, QualitiesWeenie.StaminaVitalId);
        Assert.Equal(MageTemplate.MaxMana, CastTracker.MaxManaVital);
        Assert.Equal(ShopLeg.RenaldFrontRoomCell, HuntScenario.RenaldFrontRoomCell);
        Assert.Equal(ShopLeg.RenaldFrontRoomCell, HeadlessJourneyRunnerHost.RenaldFrontRoomCell);
        Assert.Equal(AppraisalIds.ItemEfficiency, WornManaRefill.ItemEfficiencyFloat);
        Assert.Equal(DrainPicker.LevelI, GearKit.EmergencyDrainSpellId);
        Assert.Equal(DrainPicker.LevelI, FightScenario.EmergencySpellId);
        Assert.Equal(DrainPicker.LevelI, DrainPicker.Ids[0]);
        Assert.Equal(ArmorReport.ArmorMod, ProtectiveValue.ArmorScale);
    }

    [Fact]
    public void Every_copy_of_a_window_or_a_rate_reads_the_one_owner()
    {
        Assert.Equal(HostileReach.HeardSeconds, HuntScenario.DefendHeardSeconds);
        Assert.Equal(HostileReach.HeardSeconds, RebuffDriver.FightQuietSeconds);
        Assert.Equal(FightScenario.RestAsideSeconds, FightRefill.AsideSeconds);
        Assert.Equal(FightScenario.RestAsideSeconds, FightDrain.AsideSeconds);
        Assert.Equal(FightRates.SeedSecondsPerMana, new WarPickSettings().DanceSecondsPerMana);
    }
}
