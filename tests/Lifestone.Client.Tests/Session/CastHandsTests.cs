using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Avatars;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Motion;
using Lifestone.Data.Tests;
using Lifestone.Net.Types;
using Lifestone.ServerTools;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// A program's cast waits for the caster's hands (docs/session.md section 214): while the caster's own sequence still plays a
/// gesture, a return to Ready or a stance change, a cast of the automation or of the buff bot's brain stays queued in the
/// Magic lane, bounded; a person's cast goes at once, as retail's. The mirror itself is proved against the retail client frame by frame by the oracle's cast scenes
/// (docs/retail-oracle.md).
/// </summary>
public sealed class CastHandsTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint FlameBolt = 102;

    private static readonly ushort MagicWord = MotionCommandTable.ToWire(MotionCommands.Magic);
    private static readonly ushort WindupWord = MotionCommandTable.ToWire(MotionCommands.MagicPowerUp01);
    private static readonly ushort ReadyWord = MotionCommandTable.ToWire(MotionCommands.Ready);
    private static readonly ushort GestureWord = MotionCommandTable.ToWire(MotionCommands.MagicSelfHeart);

    private WorldActionRig Rig()
    {
        var r = new WorldActionRig();
        r.CombatModeIs(CombatModes.Magic);
        r.Spells(WorldActionRig.Spell(FlameBolt, SpellType.Projectile, SpellFlags.Projectile));
        var motions = new DatAnimationSource(fixture.Dats);
        r.Api.MotionTableLookup = motions.GetMotionTable;
        r.Api.Animations = motions;
        r.H.R.Reducer.OnCreateObject(
            r.H.R.Context,
            ReducerHarness.Create(WorldActionRig.Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Gravity, motionTable: OfflineWalker.HumanMotionTableId),
            isUpdate: true);
        r.Tick();
        Assert.Equal(0.0, r.Api.HandsBusySeconds()); // no cast waits while her table decodes
        Assert.True(r.Api.HandsLoading!.Wait(TimeSpan.FromSeconds(30)), "her motion table decoded within 30 s");
        r.Tick();
        Assert.Equal(0.0, r.Api.HandsBusySeconds());
        return r;
    }

    // ACE's motions in the Magic stance as her own F74C: Ready is the change to the stance (Creature.HandleSwitchToMagicCombatMode → ExecuteMotionPersist),
    // a wind-up is a cast's gesture (EnqueueMotionMagic, at CastGesturePlanner.CastSpeed).
    private static void Magic(WorldActionRig r, ushort forward, float? speed = null) =>
        r.H.R.Bus.Publish(new ObjectMotionChanged(
            WorldActionRig.Player, true, false, new ServerMotionState { MovementType = MovementType.Interpreted, Stance = MagicWord, Style = MagicWord, Forward = forward, ForwardSpeed = speed }));

    [RequiresDatsFact]
    public void After_the_change_to_magic_an_automation_or_buff_bot_cast_waits_for_the_hands_and_a_persons_goes_at_once()
    {
        foreach (var (source, waits) in new[] { (ActionSource.Automation, true), (BotBrainScenario.CastSource, true), (ActionSource.Ui, false) })
        {
            var r = Rig();
            Magic(r, ReadyWord);
            r.Tick();
            var left = r.Api.HandsBusySeconds();
            Assert.True(left > 0.1, $"the change to the Magic stance plays a link ({left} s left)");

            var cast = r.Api.Cast(FlameBolt, source);
            r.Tick();
            Assert.Equal(waits ? ActionStatus.Queued : ActionStatus.Sent, cast.Status);
            if (!waits)
            {
                continue;
            }

            Assert.True(r.H.R.Log.AnyLineContains("for her hands to come back to Ready"));
            r.Tick(left - 0.05);
            Assert.Equal(ActionStatus.Queued, cast.Status);
            r.Tick(0.1);
            Assert.Equal(0.0, r.Api.HandsBusySeconds());
            Assert.Equal(ActionStatus.Sent, cast.Status);
        }
    }

    [RequiresDatsFact]
    public void A_wait_that_new_motions_keep_extending_ends_at_its_bound_with_a_warning()
    {
        var r = Rig();
        Magic(r, ReadyWord);
        r.Tick();
        var left = r.Api.HandsBusySeconds();
        var cast = r.Api.Cast(FlameBolt, ActionSource.Automation);
        r.Tick();
        Assert.Equal(ActionStatus.Queued, cast.Status);

        // The bound is the links' length when the wait began plus the busy-chain margin; a wind-up queued behind the stance change keeps her busy past it.
        r.Tick(left - 0.05);
        Magic(r, WindupWord, CastGesturePlanner.CastSpeed);
        r.Tick(0.1);
        Assert.True(r.Api.HandsBusySeconds() > 0.0);
        Assert.Equal(ActionStatus.Queued, cast.Status);
        r.Tick(ActionPolicy.BusyChainMarginSeconds);
        Assert.True(r.Api.HandsBusySeconds() > 0.0);
        Assert.Equal(ActionStatus.Sent, cast.Status);
        Assert.True(r.H.R.Log.AnyLineContains("past the wait's bound"));
    }

    [RequiresDatsFact]
    public void A_cast_asked_before_her_last_casts_ready_waits_for_it_and_then_for_its_return()
    {
        var r = Rig();
        Magic(r, ReadyWord);
        r.Tick(2.0);
        Assert.Equal(0.0, r.Api.HandsBusySeconds());

        // A cast's gesture whose raise has played, its end not yet sent: a fizzle's WeenieError ends the cast for the client before ACE's Ready (FinishCast).
        Magic(r, GestureWord, CastGesturePlanner.CastSpeed);
        r.Tick(2.0);
        Assert.Equal(0.0, r.Api.HandsBusySeconds());
        Assert.True(r.Api.HandsAwaitReady());

        var cast = r.Api.Cast(FlameBolt, ActionSource.Automation);
        r.Tick();
        Assert.Equal(ActionStatus.Queued, cast.Status);
        Assert.True(r.H.R.Log.AnyLineContains("waits for her last cast's return to Ready"));

        // The Ready comes after the wait's first bound would have passed for links alone; the wait now holds the return's links.
        r.Tick(0.5);
        Magic(r, ReadyWord);
        r.Tick();
        var left = r.Api.HandsBusySeconds();
        Assert.True(left > 0.5, $"the gesture's return plays ({left} s left)");
        Assert.Equal(ActionStatus.Queued, cast.Status);
        Assert.True(r.H.R.Log.AnyLineContains("her last cast's Ready came"));
        r.Tick(left - 0.05);
        Assert.Equal(ActionStatus.Queued, cast.Status);
        r.Tick(0.1);
        Assert.Equal(ActionStatus.Sent, cast.Status);
        Assert.False(r.H.R.Log.AnyLineContains("the cast goes"));
    }

    [RequiresDatsFact]
    public void A_ready_that_never_comes_ends_the_wait_at_aces_recoil_with_a_warning()
    {
        var r = Rig();
        Magic(r, ReadyWord);
        r.Tick(2.0);
        Magic(r, GestureWord, CastGesturePlanner.CastSpeed);
        r.Tick(2.0);
        var cast = r.Api.Cast(FlameBolt, ActionSource.Automation);
        r.Tick();
        Assert.Equal(ActionStatus.Queued, cast.Status);
        r.Tick(CastGesturePlanner.RecoilSeconds);
        Assert.Equal(ActionStatus.Queued, cast.Status);
        r.Tick(ActionPolicy.BusyChainMarginSeconds + 0.05);
        Assert.Equal(ActionStatus.Sent, cast.Status);
        Assert.True(r.H.R.Log.AnyLineContains("has not come, past the wait's bound"));
    }

    /// <summary>
    /// With a drawn body (<see cref="IActionApi.UseHands"/>) the wait reads its links, and a disagreement with the mirror at the cast's first check is logged,
    /// report-only. The body here is a second sequence on her table given a change to the Magic stance the mirror never saw.
    /// </summary>
    [RequiresDatsFact]
    public void With_a_drawn_body_the_wait_reads_its_links_and_reports_a_disagreement_with_the_mirror()
    {
        var r = Rig();
        var animations = new DatAnimationSource(fixture.Dats);
        var body = new SelfMotionMirror(animations.GetMotionTable(OfflineWalker.HumanMotionTableId)!, animations, r.Api.Clock.Now);
        Assert.True(body.Apply(WireMovement.Interpreted(MagicWord, new WireInterpretedMotion(MagicWord, ReadyWord, null, null, null, null, null)), [], autonomous: false));
        r.Api.UseHands(() => body.Parts.Sequence);
        var left = r.Api.HandsBusySeconds();
        Assert.True(left > 0.1, $"her body plays the stance's link ({left} s left)");
        Assert.Equal(0.0, r.Api.HandsMirrorSeconds());

        var cast = r.Api.Cast(FlameBolt, ActionSource.Automation);
        r.Tick();
        Assert.Equal(ActionStatus.Queued, cast.Status);
        Assert.True(r.H.R.Log.AnyLineContains("hands report-only: her drawn body has"));
        for (var t = 0.0; t < left + 0.05; t += 1.0 / 60.0)
        {
            r.Tick(1.0 / 60.0);
            body.AdvanceTo(r.Api.Clock.Now);
        }

        r.Tick();
        Assert.Equal(0.0, r.Api.HandsBusySeconds());
        Assert.Equal(ActionStatus.Sent, cast.Status);
    }

    /// <summary>The chains of the table test: the buff bot's round of every line, the live run's self chain, and each spell she casts at level 13 four times.</summary>
    public static TheoryData<string, uint[], bool> Chains()
    {
        var rows = new TheoryData<string, uint[], bool>
        {
            { "the buff bot's round", BuffBotWire.All.Lines.Select(l => l.SpellId).ToArray(), false },

            // one-window.log 22:14:30.612 to 22:14:41.846: Heal Self III twice, Stamina to Mana Self II, Revitalize Self II twice, Flame Bolt III.
            { "the live self chain", [1158, 1158, 1677, 1178, 1178, 82], true },
        };

        // Heal Self III, Stamina to Mana Self II, Revitalize Self II, Flame Bolt III, Flame Volley III, Drain Health Other I, Drain Stamina Other I (one-window.log).
        foreach (var id in new uint[] { 1158, 1677, 1178, 82, 143, 1237, 1249 })
        {
            rows.Add("spell " + id + " four times", [id, id, id, id], false);
        }

        return rows;
    }

    /// <summary>
    /// A chain on the human motion table (0x09000001, hers and the buff bot's: their biotas' MotionTable in the shard), laid out as ACE sends it
    /// (<see cref="CastGesturePlanner"/>, 60 frames a second, as the oracle's cast scenes): each next cast goes the frame ACE frees the caster,
    /// <see cref="CastGesturePlanner.RecoilSeconds"/> after the effect, and with the wait also once the mirrored sequence has no link left and her last cast's
    /// Ready has come. With the wait every cast starts from rest; without it a drifting chain sends each cast with more links left than the one before. The
    /// chain's length both ways is written to the test's output.
    /// </summary>
    [RequiresDatsTheory]
    [MemberData(nameof(Chains))]
    public void With_the_wait_every_cast_of_a_chain_starts_from_rest(string chain, uint[] spellIds, bool drifts)
    {
        var animations = new DatAnimationSource(fixture.Dats);
        var table = animations.GetMotionTable(OfflineWalker.HumanMotionTableId)!;
        var spells = SpellTableData.Load(fixture.Dats);
        var components = SpellComponentTableData.Load(fixture.Dats);
        var plans = spellIds.Select(id => CastGesturePlanner.Plan(spells.Spells[id], components, table, animations)).ToArray();

        var (without, busyAtSend) = Round(plans, table, animations, waitForHands: false);
        var (with, busyAtSendWaiting) = Round(plans, table, animations, waitForHands: true);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{chain}, {plans.Length} casts: {without:F3} s without the wait ({without / plans.Length:F3} s a cast), {with:F3} s with it ({with / plans.Length:F3} s a cast), {with - without:F3} s more"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"without the wait, {busyAtSend.Count(b => b > 0.0)} of {plans.Length} casts were sent with links left: {string.Join(", ", busyAtSend.Select(b => b.ToString("F3", CultureInfo.InvariantCulture)))} s"));
        Assert.All(busyAtSendWaiting, b => Assert.Equal(0.0, b));
        Assert.True(with >= without);
        if (drifts)
        {
            for (var i = 2; i < busyAtSend.Count; i++)
            {
                Assert.True(busyAtSend[i] > busyAtSend[i - 1], $"without the wait cast {i + 1} goes with more links left than cast {i}");
            }
        }
    }

    // One round at 60 frames a second, from Ready settled in the Magic stance: the round's seconds from the first cast's send to the frame ACE frees him after
    // the last, and the links his sequence had left at each send.
    private static (double Seconds, List<double> BusyAtSend) Round(CastPlan[] plans, MotionTableData table, IAnimationSource animations, bool waitForHands)
    {
        const double Fps = 60.0;
        var magic = MotionCommandTable.ToWire(MotionCommands.Magic);
        WireMovement Move(uint forward, float speed, float turnSpeed) => WireMovement.Interpreted(
            magic, new WireInterpretedMotion(magic, MotionCommandTable.ToWire(forward), null, null, speed == 1f ? null : speed, null, turnSpeed == 1f ? null : turnSpeed));
        var hands = new SelfMotionMirror(table, animations, 0.0);
        hands.Apply(Move(MotionCommands.Ready, 1f, 1f), [], autonomous: false);
        hands.Settle();

        var messages = new List<(int Frame, uint Forward, float Speed, float Turn)>();
        var busyAtSend = new List<double>();
        var next = 0;
        var freeAt = 1;
        var lastFree = 0;
        for (var frame = 1; frame < 100_000; frame++)
        {
            var now = frame / Fps;
            foreach (var m in messages.Where(m => m.Frame == frame))
            {
                Assert.True(hands.Apply(Move(m.Forward, m.Speed, m.Turn), [], autonomous: false));
            }

            hands.AdvanceTo(now);
            if (next == plans.Length)
            {
                if (frame >= lastFree)
                {
                    return ((lastFree - 1) / Fps, busyAtSend);
                }

                continue;
            }

            if (frame + 1 >= freeAt && (!waitForHands || (hands.LinksLeftSeconds <= 0.0 && !hands.AwaitsReady)))
            {
                var at = frame + 1;
                busyAtSend.Add(hands.LinksLeftSeconds);
                foreach (var step in plans[next].Steps)
                {
                    var f = at + (int)Math.Round(step.StartTime * Fps);
                    if (step.Kind is CastStepKind.Windup or CastStepKind.CastGesture)
                    {
                        messages.Add((f, step.Motion, step.Speed, Lifestone.Client.Session.StandIn.StandInWorld.CastTurnSpeed));
                    }
                    else if (step.Kind == CastStepKind.ReturnToReady)
                    {
                        messages.Add((f, MotionCommands.Ready, 1f, 1f));
                    }
                }

                freeAt = at + (int)Math.Round(plans[next].EndTime * Fps);
                lastFree = freeAt;
                next++;
            }
        }

        throw new InvalidOperationException("the round did not end within 100000 frames");
    }

    [Fact]
    public void Without_motion_data_an_automation_cast_goes_at_once_and_the_gap_is_logged_once()
    {
        var r = new WorldActionRig();
        r.CombatModeIs(CombatModes.Magic);
        r.Spells(WorldActionRig.Spell(FlameBolt, SpellType.Projectile, SpellFlags.Projectile));
        var cast = r.Api.Cast(FlameBolt, ActionSource.Automation);
        r.Tick();
        Assert.Equal(ActionStatus.Sent, cast.Status);
        Assert.Equal(0.0, r.Api.HandsBusySeconds());
        Assert.Single(r.H.R.Log.Lines, l => l.Contains("TODO(m6-cast-hands-no-dats)", StringComparison.Ordinal));
    }

    [RequiresDatsFact]
    public void The_mirror_ignores_her_autonomous_echoes_and_settles_a_started_link()
    {
        var animations = new DatAnimationSource(fixture.Dats);
        var mirror = new SelfMotionMirror(animations.GetMotionTable(OfflineWalker.HumanMotionTableId)!, animations, 0.0);
        var stance = WireMovement.Interpreted(MagicWord, new WireInterpretedMotion(MagicWord, ReadyWord, null, null, null, null, null));

        Assert.False(mirror.Apply(stance, [], autonomous: true));
        Assert.Equal(0.0, mirror.LinksLeftSeconds);

        Assert.True(mirror.Apply(stance, [], autonomous: false));
        Assert.True(mirror.LinksLeftSeconds > 0.0);
        mirror.Settle();
        Assert.Equal(0.0, mirror.LinksLeftSeconds);
    }
}
