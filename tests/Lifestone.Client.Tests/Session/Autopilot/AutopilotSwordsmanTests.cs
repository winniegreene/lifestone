using System.Text.RegularExpressions;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The level up job for a swordsman (<see cref="CharacterRole.Fighter"/>) over the scripted ACE of <see cref="AutopilotRig"/>, his hands answered by <see cref="HandsServer"/>'s rules.</summary>
[Collection(SharedComponentNeedsCollection.Name)]
public sealed partial class AutopilotSwordsmanTests(ITestOutputHelper output) : IDisposable
{
    private readonly BurnPlan _before = ComponentNeeds.Shared.Plan;

    public void Dispose() => ComponentNeeds.Shared.StatePlan(_before);

    private const string Outskirts = "holtburg-outskirts";

    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void The_start_audit_ends_with_weapon_and_shield_in_his_hands_and_the_melee_mode(string key)
    {
        var (w, hands) = Swordsman(key, atHome: false);
        hands.Give(HandItem.TrainingDirk);
        hands.Give(HandItem.RoundShield);
        hands.Give(SwordsmanSheet.FociOfArtifice);
        hands.Wear(HandItem.TrainingWand); // a cast left the wand in his hand, in magic mode
        w.Trip.Vendor.R.CombatModeIs(CombatModes.Magic);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var notices = new List<string>();
        autopilot.ChatNotice += notices.Add;

        w.Run(autopilot, a => a.Audits >= 1, perFrame: _ => hands.Pump());

        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
        Assert.Equal(["mode:1", "pack:Training Wand", "wield:Training Dirk", "wield:Round Shield", "mode:2"], hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal)));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot audit waits: hands: the hands hold 'Training Wand'", StringComparison.Ordinal));
        Assert.StartsWith("autopilot audit hands: the hands hold 'Training Dirk' and 'Round Shield': ", AuditLine(w, "hands"), StringComparison.Ordinal);
        Assert.Equal("autopilot audit stance: peace; fix=the melee mode asked: Confirmed (combat mode 1 -> 2); after: melee", AuditLine(w, "stance"));
        Assert.Contains(" hands=set stance=melee-set ", autopilot.LastAudit, StringComparison.Ordinal);
        Assert.Contains(notices, n => n.Contains("'Training Dirk' and 'Round Shield' in the hands", StringComparison.Ordinal) && n.Contains("melee stance set", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot audit caster: the hands", StringComparison.Ordinal));
    }

    [Fact]
    public void Hands_the_audit_cannot_fill_are_a_named_gap_and_the_audit_goes_on()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        hands.Give(HandItem.RoundShield);
        hands.Give(HandItem.TrainingWand);
        hands.Give(SwordsmanSheet.FociOfArtifice);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => a.Audits >= 1 || a.StopName is not null, perFrame: _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Equal(string.Empty, hands.Hands); // the wand stays in the pack
        Assert.Contains("weapon: no one-handed weapon of skill 44 is held", AuditLine(w, "hands"), StringComparison.Ordinal);
        Assert.Contains(" hands=gap stance=left ", autopilot.LastAudit, StringComparison.Ordinal);
    }

    /// <summary>The start audit's reads of the sale (its stop in town and its gear floor's gate) offer neither the weapon nor the shield his hands could not take.</summary>
    [Theory]
    [InlineData(EmptyHands.Refused)]
    [InlineData(EmptyHands.Unread)]
    [InlineData(EmptyHands.PinnedWand)]
    public void The_start_audit_sells_neither_the_weapon_nor_the_shield_his_hands_could_not_take(EmptyHands why)
    {
        var (w, hands) = Swordsman("holtburg-outskirts", atHome: true);
        hands.Give(HandItem.AcademyDirk);
        hands.Give(HandItem.RoundShield);
        var options = new AutopilotOptions();
        if (hands.StayEmpty(why, w.Trip.Vendor.State) is not 0 and var wand)
        {
            options.Policy.Bind(w.Trip.Vendor.State.Self.Guid);
            options.Policy.Pin(wand, "o1", DateTimeOffset.UnixEpoch); // the run states the pins of its own policy
        }

        hands.Give(SwordsmanSheet.FociOfArtifice);
        var autopilot = w.Autopilot(options);

        w.Run(autopilot, a => a.Audits >= 1 || a.StopName is not null || w.Lines.Any(l => l.StartsWith("town sale: ", StringComparison.Ordinal)), perFrame: _ => hands.Pump());

        Assert.DoesNotContain("Dirk", hands.Hands, StringComparison.Ordinal);
        Assert.Empty(StartupAudit.SaleOffers(w.Trip.Vendor.State, w.Ground));
        Assert.Contains("the verdict sells nothing", TownSale.Read(w.Trip.Vendor.State, w.Ground, "test").NoSale, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("town sale: ", StringComparison.Ordinal) && l.Contains(": sells ", StringComparison.Ordinal));
    }

    /// <summary>He wants one caster (<see cref="CharacterRole.CastersWanted"/>), kept in the pack: a mage at this level and purse is sent to buy a second (<c>AutopilotDressLineTests</c>).</summary>
    [Theory]
    [InlineData(1, 10_000, "right", null)]
    [InlineData(0, 10_000, "right", "gear floor: 0 caster(s) held, 1 wanted: 1 x Wand at Archmage Cindrue for 270")]
    [InlineData(0, 100, "right caster=gap", null)]
    public void One_wand_in_the_pack_is_the_number_he_wants(int wands, int coins, string hands, string? floorShort)
    {
        var (w, server) = Swordsman(Den, atHome: true, coins);
        server.Wear(HandItem.TrainingDirk);
        server.Wear(HandItem.RoundShield);
        server.Give(SwordsmanSheet.FociOfArtifice);
        for (var i = 0; i < wands; i++)
        {
            server.Give(HandItem.TrainingWand);
        }

        var state = w.Trip.Vendor.State;
        var floor = StartupAudit.ReadFloor(state, w.Ground);
        Assert.Equal(floorShort, floor.Short);
        Assert.Equal(coins < 270 && wands == 0, floor.Stop is not null);
        Assert.Equal(wands == 0 ? 1 : 0, GearFloor.Plan(w.Ground, GearFloor.StateOf(state, long.MaxValue), GearFloor.FloorLevel(LadderLoader.For(state.Policy.Role))).Lines.Count(l => l.Kind == GearFloorKind.Caster));

        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.Audits >= 1 || w.Factory.Made.Any(s => s.Kind == StationKinds.Logistics), perFrame: _ => server.Pump());

        Assert.Equal(floorShort is not null, w.Lines.Any(l => l.StartsWith("autopilot audit floor: ", StringComparison.Ordinal)));
        if (floorShort is null)
        {
            Assert.Contains($" hands={hands} ", autopilot.LastAudit, StringComparison.Ordinal);
        }
    }

    /// <summary>With his own buffs turned off in his settings the pass is passed over at home behind the buff bot's stop, and what follows a pass follows.</summary>
    [Theory]
    [InlineData(null, 1)]
    [InlineData("buffs: buff-bot: lines-missing: 40 of 42 lines landed after 2 tell(s): Armor Self, Mana Renewal Self", AutopilotSettings.DefaultTriesBeforeMovingOn)]
    public void With_his_own_buffs_off_the_bots_round_stands_alone_and_he_goes_out(string? botFailure, int stops)
    {
        var (w, hands) = Swordsman(Outskirts, atHome: true, ownBuffs: false);
        DirkAndShieldInHand(hands);
        var rounds = 0;
        w.Factory.Script = spec => spec.Kind != StationKinds.BuffBot ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                rounds++;
                if (botFailure is not null)
                {
                    return ScenarioStatus.Failed;
                }

                LandHisRound(w);
                return ScenarioStatus.Succeeded;
            },
            () => "word=sword")
        { Failure = botFailure };
        var autopilot = w.Autopilot(new AutopilotOptions { CharacterPolicy = Policies.Swordsman(ownBuffs: false), Job = AutopilotJob.LevelUp, SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30, LadderQuests = false });
        var said = new List<PlainNow>();

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ =>
        {
            hands.Pump();
            said.Add(autopilot.Plain);
        });

        Assert.Null(autopilot.StopName);
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Equal(stops, rounds);
        Assert.DoesNotContain(w.Lines, l => Regex.IsMatch(l, "her own (whole )?(pass|spells)")); // no line promises a pass he has not
        Assert.Contains(w.Lines, l => l.StartsWith("buff bot: ", StringComparison.Ordinal) && l.Contains(Policies.Swordsman(ownBuffs: false).NoOwnBuffs!, StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains($"home: the buff bot first: 0 of {CharacterRole.Fighter.BuffBotRound.Lines.Count} lines of 'sword' are up", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot chat: ", StringComparison.Ordinal) && l.EndsWith("; the buff bot first, then the way to Holtburg's outskirts.", StringComparison.Ordinal));
        Assert.DoesNotContain(said, p => p.Doing == "Casting her buffs.");
        Assert.Contains(said, p => p.Doing == "Going on without casting buffs."); // true after a round that failed as well
        Assert.All(said.Where(p => p.Doing == "Going on without casting buffs."), p => Assert.Equal("Casting this character's own buffs is turned off.", p.Why));
        Assert.All(said.SelectMany(p => new[] { p.Doing, p.Why, p.Story ?? string.Empty }).Distinct(), text => Assert.Null(AutopilotPlain.Jargon(text)));
        PassedOver(w, hands);
    }

    /// <summary>In the ground with nothing up the pass before the first fight is passed over by the same rule.</summary>
    [Fact]
    public void In_the_ground_with_no_buff_up_and_his_own_off_he_fights_without_a_pass()
    {
        var (w, hands) = Swordsman(Den, atHome: false, ownBuffs: false);
        DirkAndShieldInHand(hands);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        Assert.Contains(w.Lines, l => l.Contains("-> buff (cycle 1): ", StringComparison.Ordinal));
        PassedOver(w, hands);
    }

    /// <summary>The /lifestone command binds his hands for its whole motion: with blows coming that his health does not last he fights on, and he leaves once they stop.</summary>
    [Fact]
    public void A_retreat_waits_until_his_health_lasts_the_way_home()
    {
        var (w, hands) = Swordsman(Temple, atHome: false);
        DirkAndShieldInHand(hands);
        var state = w.Trip.Vendor.State;
        byte sequence = 0;
        void Health(uint points) => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++sequence, 2, points));
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotTransition>();
        autopilot.StateChanged = arrows.Add;
        var (frames, hits) = (0, 0);
        w.Run(
            autopilot,
            _ => arrows.Any(a => a.To == AutopilotState.Travel && a.Why.StartsWith("retreat: ", StringComparison.Ordinal)),
            6000,
            a =>
            {
                hands.Pump();
                if (a.State != AutopilotState.Fight || !state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max))
                {
                    return;
                }

                Health(Math.Max(1, max * 40 / 100));
                if (++frames % 10 == 1 && hits < 40)
                {
                    hits++;
                    w.Trip.Vendor.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker Guard", 4, 0.1, 6, 4, false, 0));
                }
            });

        Assert.Single(w.Lines, l => l.StartsWith("retreat: the way out cannot be made now: /lifestone binds the hands for ", StringComparison.Ordinal));
        Assert.Equal(40, hits); // the blows were over before he left
    }

    /// <summary>His way home is the command, and the station that sends it asks first whether his health lasts it. A Lifestone Recall that he has learned since, with no stone linked to it, does not lead him past that question.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void His_way_home_is_the_station_that_asks_whatever_his_book_holds(bool knowsRecall)
    {
        var (w, hands) = Swordsman(Temple, atHome: false);
        DirkAndShieldInHand(hands);
        var prime = w.Prime;
        w.Prime = c =>
        {
            prime!(c);
            c.Facts.Bound = true;
            c.Facts.LifestoneTied = false;
        };
        var book = w.Trip.Vendor.State.Self.Spellbook;
        book.IsKnown = true;
        if (knowsRecall)
        {
            book.Learn(RecallHome.LifestoneRecallSpell);
        }

        var autopilot = w.Autopilot(new AutopilotOptions { Level = 10 });
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 6000, _ => hands.Pump());
        w.Level(10);
        w.Run(autopilot, a => a.State == AutopilotState.Travel, 6000, _ => hands.Pump());

        Assert.Equal(AutopilotState.Travel, autopilot.State);
        Assert.Equal(AutopilotScenario.RecallHomeSpec.Name, w.Factory.Made[^1].Name);
        Assert.DoesNotContain(w.Lines, l => l.Contains("lifestone-recall: check before", StringComparison.Ordinal));
    }

    /// <summary>His hunt stops at the ground's health line for a heal in place only when his own rest before a pull begins under that line: else the rest comes first, in the fight itself.</summary>
    [Theory]
    [InlineData(50, false)]
    [InlineData(30, false)]
    [InlineData(29, true)]
    public void The_health_line_stops_his_hunt_only_when_his_rest_would_not_come_first(int restsUnder, bool stops)
    {
        var (w, hands) = Hurt(restsUnder);
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight, perFrame: _ => hands.Pump());
        var until = w.Now + (2 * AutopilotScenario.UpkeepCheckSeconds);
        w.Run(autopilot, a => a.State != AutopilotState.Fight || w.Now >= until, perFrame: _ => hands.Pump());

        Assert.Equal(stops ? AutopilotState.Upkeep : AutopilotState.Fight, autopilot.State);
        Assert.Equal(stops, w.Lines.Any(l => l.Contains("health 1 of 5 is under the 30% floor", StringComparison.Ordinal)));
    }

    /// <summary>
    /// He is hit while he heals in place, and he fights back, under the retreat line of 50 % too: his way home takes too long to be the answer to a hit. Over that line the fight ends at the lull and he heals on only when nothing can
    /// reach him: beside a creature that has missed him for ten seconds he goes on hunting.
    /// </summary>
    [Theory]
    [InlineData(3, true)]
    [InlineData(3, false)]
    [InlineData(2, true)]
    public void A_hit_in_a_heal_in_place_is_fought_back_and_the_fight_goes_on_while_something_can_reach_him(uint health, bool near)
    {
        var (w, hands) = Hurt(restsUnder: 29);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var arrows = new List<AutopilotState>();
        w.Run(autopilot, a => a.State == AutopilotState.Upkeep, perFrame: _ => hands.Pump());
        autopilot.StateChanged = a => arrows.Add(a.To);
        w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(2, 2, health)); // the heal is under way
        HostileStands(w, 2);
        CreatureHits(w);
        var until = w.Now + 2;
        w.Run(autopilot, _ => w.Now >= until, perFrame: _ => hands.Pump());
        Assert.Equal([AutopilotState.Fight], arrows);
        if (health == 2)
        {
            return; // under the line the retreat rule decides how the fight ends
        }

        if (!near)
        {
            CreatureGone(w);
        }

        until = w.Now + HostileWatch.AttackQuietSeconds + 5;
        w.Run(autopilot, _ => arrows.Count > 1 || w.Now >= until, perFrame: _ => hands.Pump());
        Assert.Equal(near ? [AutopilotState.Fight] : [AutopilotState.Fight, AutopilotState.Upkeep], arrows);
        Assert.Equal(near, w.Lines.Any(l => l.Contains("the upkeep waits, and the fight-back goes on as the hunt", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A walk asks what the hunt asks. Under blows his health does not last, the leave rule keeps him on the walk and the leg's own retreat is told why; the mage's way home is a spell, and a leg reads nothing of it here.
    /// </summary>
    [Fact]
    public void A_walk_waits_until_his_health_lasts_the_way_home()
    {
        var (w, hands) = Swordsman(Temple, atHome: false);
        JourneyContext? context = null;
        var prime = w.Prime;
        w.Prime = c =>
        {
            prime?.Invoke(c);
            context = c;
        };
        DirkAndShieldInHand(hands);
        var state = w.Trip.Vendor.State;
        byte sequence = 0;
        var (frames, hits, asked) = (0, 0, false);
        string? leaves = "unasked", tooShort = null, hers = "unasked";
        w.Run(
            w.Autopilot(new AutopilotOptions()),
            _ => asked,
            6000,
            a =>
            {
                hands.Pump();
                if (asked || a.State != AutopilotState.Fight || !state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max))
                {
                    return;
                }

                w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++sequence, 2, Math.Max(1, max * 40 / 100)));
                if (++frames % 10 == 1)
                {
                    hits++;
                    w.Trip.Vendor.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker Guard", 4, 0.1, 6, 4, false, 0));
                }

                if (hits == 30)
                {
                    tooShort = context!.Facts.WayHomeShort!(w.Trip.View);
                    leaves = context.Facts.WalkLeave!(w.Trip.View, 50, "the walk's line");
                    var policy = state.Policy;
                    state.Policy = Policies.Climber();
                    hers = context.Facts.WayHomeShort(w.Trip.View);
                    state.Policy = policy;
                    asked = true;
                }
            });

        Assert.True(asked);
        Assert.StartsWith("/lifestone binds the hands for 15.1 s", tooShort, StringComparison.Ordinal);
        Assert.Equal((null, null), (leaves, hers));
        Assert.Single(w.Lines, l => l.StartsWith("retreat: the way out cannot be made now: /lifestone binds the hands for ", StringComparison.Ordinal));
    }

    [Fact]
    public void What_he_heals_and_drinks_with_is_named_once_as_not_counted()
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, _ => w.Factory.Made.Count(m => m.Kind == StationKinds.DenFight) > 1, 6000, _ => hands.Pump()); // the counters are read as a fight ends

        Assert.Single(w.Lines, l => l.Contains("TODO(fighter-supplies): the swordsman's healing kits, health drinks and stamina drinks", StringComparison.Ordinal));
    }

    /// <summary>Under the emergency line with no drink to take, the vitals guard starts no cast, asks no magic mode and holds no state.</summary>
    [Fact]
    public void The_vitals_guard_never_holds_a_state_for_a_cast_he_does_not_make()
    {
        var rig = new FightManaTests.Rig(mana: 400, stamina: 200, knowsDrain: true);
        AutopilotF30Tests.Settle(rig);
        rig.R.H.State.Policy = Policies.Swordsman();
        rig.R.CombatModeIs(CombatModes.Melee);
        rig.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max);
        rig.Caster.SetHealth(max * 30 / 100);
        rig.R.Tick();
        using var watch = new HostileWatch(rig.View, rig.Fight.GroundProfile, 20);
        var guard = new AutopilotVitalsGuard(rig.Caster.Table, rig.Fight.GroundProfile, new AutopilotOptions(), 0.9, watch, rig.Log);
        for (var i = 0; i < 40; i++)
        {
            rig.R.Tick(0.1);
            rig.Caster.Pump();
            Assert.False(guard.Step(rig.View, rig.Now, "travel")); // not even while an action of the state is in flight
        }

        Assert.Equal((0, false), (guard.Casts, guard.Holding));
        Assert.DoesNotContain(rig.R.H.Net.Sends, s => s.Kind == FakeSendKind.ChangeCombatMode);
        Assert.Single(rig.Log.Lines, l => l.Contains("guard: travel: health ", StringComparison.Ordinal) && l.Contains("the swordsman casts no heal in the field", StringComparison.Ordinal));
    }

    /// <summary>The panel and the chat call every character she. That is said by its name, once a run, when the server says the character is a man, whichever way he plays.</summary>
    /// <param name="gender">The server's gender (ACE's Gender.cs: 1 a man, 2 a woman), or null while it has not said.</param>
    /// <param name="mage">The war mage's role in place of his.</param>
    /// <param name="warnings">How often the run says it.</param>
    [Theory]
    [InlineData(1, false, 1)]
    [InlineData(1, true, 1)]
    [InlineData(2, false, 0)]
    [InlineData(null, false, 0)]
    public void That_the_sentences_call_a_man_she_is_warned_of_once_a_run(int? gender, bool mage, int warnings)
    {
        var (w, hands) = Swordsman(Den, atHome: false);
        DirkAndShieldInHand(hands);
        if (mage)
        {
            w.Trip.Vendor.State.Policy = Policies.Climber();
        }

        if (gender is { } said)
        {
            w.Trip.Vendor.State.Self.Qualities.Ints[StatHeaderRules.GenderProperty] = said;
        }

        w.Run(w.Autopilot(new AutopilotOptions()), _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => hands.Pump());

        Assert.Equal(warnings, w.Lines.Count(l => l.StartsWith("TODO(hud-pronouns): ", StringComparison.Ordinal)));
    }

    private static void PassedOver(ApWorld w, HandsServer hands)
    {
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.Buff);
        Assert.Single(w.Lines, l => l.StartsWith(AutopilotScenario.OwnPassPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain(w.Trip.Vendor.R.H.Net.Sends, s => s.Kind == FakeSendKind.ChangeCombatMode && s.Amount == CombatModes.Magic);
        Assert.Equal("Training Dirk + Round Shield", hands.Hands);
    }

    /// <summary>He starts in the ground with 1 of 5 health and nothing near, and rests before a pull under <paramref name="restsUnder"/> % of it.</summary>
    private (ApWorld World, HandsServer Hands) Hurt(int restsUnder)
    {
        var (w, hands) = Swordsman(Temple, atHome: false);
        w.Trip.Vendor.State.Policy = Policies.Of("plays_as = fighter", "own_buffs = off", $"pull_rest_health_percent = {restsUnder}");
        DirkAndShieldInHand(hands);
        w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(1, 2, 1));
        return (w, hands);
    }

    /// <summary>Every line of the round he asks of the bot is up on him.</summary>
    private static void LandHisRound(ApWorld w)
    {
        var round = BuffBotWire.ForRecipient(CharacterRole.Fighter.BuffBotRound, w.Trip.Vendor.State.Self.Name);
        for (var i = 0; i < round.Lines.Count; i++)
        {
            var (line, category) = (round.Lines[i], (ushort)(1000 + i));
            w.Trip.Vendor.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)line.SpellId, 1, category, 0, 300, 0.0, 3600, p, 0f, 0f, 0.0, 0x9001, 1, 0f, 0)));
        }
    }

    private static void DirkAndShieldInHand(HandsServer hands)
    {
        hands.Wear(HandItem.TrainingDirk);
        hands.Wear(HandItem.RoundShield);
        hands.Give(HandItem.TrainingWand);
        hands.Give(SwordsmanSheet.FociOfArtifice);
    }

    private static string AuditLine(ApWorld w, string check) => Assert.Single(w.Lines, l => l.StartsWith($"autopilot audit {check}: ", StringComparison.Ordinal));

    /// <summary>The ground's scripted world with the swordsman in it (<see cref="SwordsmanSheet"/>, his own settings file, an empty pack), his bind and portal tie proven, and ACE's side of his hands.</summary>
    private (ApWorld World, HandsServer Hands) Swordsman(string key, bool atHome, int coins = 0, bool ownBuffs = true)
    {
        var w = new ApWorld(key, output, atHome: atHome)
        {
            Prime = c =>
            {
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(key, PortalTie.Tied);
            },
        };
        w.Trip.Vendor.State.Policy = Policies.Swordsman(ownBuffs);
        w.Trip.Vendor.H.Describe(SwordsmanSheet.Description(level: 5, coins: coins));
        return (w, new HandsServer(w.Trip.Vendor.R));
    }
}
