using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// Bolts that come to nothing, counted once (docs/session.md section 120, "The one count"): a cast the server ends with no projectile taken for hers is read by her own line first, and every give-up site reads the shot
/// ledger's one count and one time. Scripted over the stand-in ACE; nothing is drawn by luck.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint Skulker = 0x80001960;
    private const string SkulkerName = "Drudge Skulker";

    /// <summary>
    /// The r6 shape (10:44:35 to 10:44:41 UTC): three casts at one creature each ended UseDone 0 with no projectile the tracker took, and her line came for each: a resist, a hit, the kill. ACE sends the damage, kill and
    /// resist lines to the caster alone (<c>SpellProjectile.DamageTarget</c>; WorldObject_Magic.cs 192 @95ef426d), so each cast is read as the bolt it was. Before, the resist was wasted cast 1, the hit a miss, and the kill
    /// wasted cast 2 and a drop of the creature it had just killed.
    /// </summary>
    [Fact]
    public void A_no_bolt_end_after_her_own_resist_hit_or_kill_is_read_as_the_bolt_it_was()
    {
        var r = new Rig(fight: new FightOptions { Kills = 2 });
        var near = r.Add(0x80001001, TuskerSlave, 0x01050303, 35);
        var far = r.Add(0x80001002, TuskerSlave, 0x01050303, 45);
        r.Script(Shot.UntakenResist, Shot.UntakenHit, Shot.UntakenHit); // the hit scorches it, the next kills it
        var fight = r.Scenario(new FakeWalk());

        Assert.Equal(ScenarioStatus.Succeeded, r.Run(fight));

        Assert.True(near.Dead && far.Dead);
        Assert.Equal([near.Guid, near.Guid, near.Guid, far.Guid, far.Guid], r.CastTargets);
        Assert.Equal((2, 1, 0), (fight.Tally.Kills, fight.Tally.Misses, fight.ShotTally.WastedCasts)); // the resist is a miss, as every resisted bolt is
        Assert.Equal(0, LinesWith(r, "shot drop:"));
        const string answered = "no-bolt end answered: the server ended the cast at 0x80001001 with no projectile taken for hers, but ";
        Assert.Equal(1, LinesWith(r, answered + "its resist of her spell came"));
        Assert.Equal(1, LinesWith(r, answered + "her damage line came"));
        Assert.Equal(1, LinesWith(r, answered + "her kill notice came"));
    }

    /// <summary>The give-up sites: the host, how its bolts came to nothing, and the line that gives the target up.</summary>
    public static TheoryData<string> GiveUpSites => new()
    {
        "fight: no bolt",
        "fight: a bolt that flew to nothing",
        "quest's own kill: no bolt",
        "quest's own kill: bolts of 0 points",
        "skirmish: no bolt, no shot check",
        "skirmish: bolts of 0 points",
    };

    /// <summary>
    /// Every site that gives a target up for bolts that come to nothing reads the shot ledger's one count (<see cref="ShotLedger.WastedBeforeDrop"/>) and drops for its one time (<see cref="ShotLedger.DropSeconds"/>); the climb's wall
    /// block and the life cast's set-aside read that time too. Before: the quest's own kill gave its bolts up to Life Magic at the wall rule's 3, and the skirmish did not count a no-bolt end at all with no shot check.
    /// </summary>
    [Theory]
    [MemberData(nameof(GiveUpSites))]
    public void Every_give_up_site_reads_the_ledgers_one_count_and_one_time(string site)
    {
        var (casts, line) = site switch
        {
            "fight: no bolt" => Fight(Shot.NoProjectile),
            "fight: a bolt that flew to nothing" => Fight(Shot.Dud),
            "quest's own kill: no bolt" => Quest(ownLoop: true, zeroPoints: false, $"shot drop: 0x{Skulker:X8} ({SkulkerName}) is left alone for "),
            "quest's own kill: bolts of 0 points" => Quest(ownLoop: true, zeroPoints: true, $"kill: {ShotLedger.WastedBeforeDrop} bolts in a row at {SkulkerName} (0x{Skulker:X8}) came to nothing"),
            "skirmish: no bolt, no shot check" => Quest(ownLoop: false, zeroPoints: false, $"fight-back: '{SkulkerName}' 0x{Skulker:X8}: {ShotLedger.WastedBeforeDrop} bolts in a row came to nothing"),
            "skirmish: bolts of 0 points" => Quest(ownLoop: false, zeroPoints: true, $"fight-back: '{SkulkerName}' 0x{Skulker:X8}: {ShotLedger.WastedBeforeDrop} bolts in a row came to nothing"),
            _ => throw new ArgumentOutOfRangeException(nameof(site), site, "no such site"),
        };

        Assert.True(casts == ShotLedger.WastedBeforeDrop, $"{site}: {casts} casts before: {line}");
        Assert.NotNull(line);
        if (line.StartsWith("shot drop:", StringComparison.Ordinal))
        {
            Assert.Contains($"is left alone for {ShotLedger.DropSeconds:0} s: {ShotLedger.WastedBeforeDrop} casts in a row wasted", line, StringComparison.Ordinal);
        }

        Assert.Equal(ShotLedger.DropSeconds, FightScenario.WallBlockSeconds);
        Assert.Equal(ShotLedger.DropSeconds, FightScenario.LifeThroughAsideSeconds);
    }

    /// <summary>The hunting fight with every cast at the first tusker ending as <paramref name="shot"/>: the casts at it and its drop line.</summary>
    private static (int Casts, string? Line) Fight(Shot shot)
    {
        var r = new Rig();
        r.Add(0x80001001, TuskerSlave, 0x01050303, 40, SkulkerName);
        r.Add(0x80001002, TuskerSlave, 0x01050303, 44);
        r.Script([.. Enumerable.Repeat(shot, ShotLedger.WastedBeforeDrop + 1)]);
        r.Run(r.Scenario(new FakeWalk()));
        return (r.CastTargets.Count(t => t == 0x80001001), r.Log.Lines.FirstOrDefault(l => l.Contains("shot drop: 0x80001001", StringComparison.Ordinal)));
    }

    /// <summary>A quest leg's defence against one Drudge Skulker 6 m off, by its own kill loop or by the skirmish: no bolt makes a projectile, and with <paramref name="zeroPoints"/> each scorches it for 0 points.</summary>
    private static (int Casts, string? Line) Quest(bool ownLoop, bool zeroPoints, string giveUp)
    {
        var rig = new QuestRig { OwnKillLoop = ownLoop };
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.After(0.5, () => rig.Attacker(Skulker, SkulkerName, 6f));
        if (zeroPoints)
        {
            rig.CastAt = (_, _) => rig.MagicLine($"You singe {SkulkerName} for 0 points with Flame Bolt I.");
        }

        var running = Task.Run(() => rig.Run(new Defence(rig.Context())).Status);
        Assert.True(running.Wait(TimeSpan.FromSeconds(60)), "the kill spun inside one frame");
        var casts = rig.Events.Count(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{Skulker:X8}", StringComparison.Ordinal));
        return (casts, rig.Lines(giveUp).FirstOrDefault());
    }

    /// <summary>A quest step that waits for an attacker and fights the attackers off.</summary>
    private sealed class Defence(JourneyContext context) : QuestStepLeg("give-up-probe", context)
    {
        protected override IEnumerable<ActionHandle?> Script()
        {
            Watch();
            foreach (var h in Until(() => LiveAttacker() != 0, 5)) { yield return h; }

            var here = S.State.Self.Position!.Value;
            foreach (var h in KillOne(0, "the attackers", here.CellId, here.Origin, new Victim())) { yield return h; }
        }
    }
}
