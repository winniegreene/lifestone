using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 14 the Zefir (the owner's ruling, 2026-11-16: a target her bolts cannot hurt is harmed with Life Magic; live ladder42 20:17:14-20:18:30 UTC, the Crater Pathway 0x01A7: 25 Ilservian's Flames at a Kilif Zefir 0x80006D61 8.7 m away, each projectile
/// created 1.8 m from her and deleted 5.1 s later 3.2 to 3.4 m from her, no damage or resist line, until the fight-back's 180 s timeout recalled her). ACE destroys a spell projectile 5.0 s after it impacts
/// (<c>SpellProjectile.ProjectileImpact</c>, SpellProjectile.cs:209-243 @95ef426d, called by <c>OnCollideEnvironment</c>, :250-261), so each bolt struck the world about 1.5 m out: the creature stood behind a wall from her.
/// The travel fight-back counts the bolts at one target that resolve with no line (no damage, drain or resist line within the wait) on the shared ledger (<see cref="ShotLedger.CountWasted(uint, string, string)"/>); at <see cref="ShotLedger.WastedBeforeDrop"/> in a row,
/// the count that drops a target in the other fights, its bolts are given up and Harm Other takes it (<see cref="LifeStrike.Choose"/>, no projectile, no line asked), one line with the reason; her settings file's tries before she moves on (<see cref="Contracts.OwnerFigures.TriesBeforeMovingOn"/>)
/// life casts in a row that come to nothing, or no Harm Other to cast, leave it (the walk goes on; the safety lines still read its hits). A line resets both counts.
/// <para>M6 16 E1e: the target's maximum health and Magic Defense are the bestiary's, read through the host's named read (<see cref="LegKindRead"/>): where the bestiary holds no maximum health for the kind, or does not hold
/// the kind, the life cast still takes a large target (<see cref="FightScenario.LifeThroughUnknownHealth"/>) and a Magic Defense of 0, and one warning a kind a leg says so. Before, both were taken without a word.</para>
/// <para>M6 16 Q5 (<c>TODO(engine-health-flip)</c>): the target's health is the session's one picture's (<see cref="HealthPicture"/>: the server's last word, or its maximum, less what her lines dealt it since, plus what it
/// regenerated), rounded up as before; where the picture holds no maximum for it, the old read (the server's last share of the bestiary's maximum, else that maximum or the large target). Before, none of her damage was counted.
/// It reaches every host of the skirmish: the travel leg, the quest steps and the harm-heal station.</para>
/// </summary>
internal sealed partial class Skirmish
{
    private readonly Dictionary<uint, int> _lifeMissRun = [];
    private string _lifeWhy = string.Empty;

    /// <summary>The attackers whose bolts came to nothing on this leg (the tests read it).</summary>
    internal IReadOnlyCollection<uint> BoltBlocked => _lineShots.GivenUpBolts;

    /// <summary>The Harm Other to cast at <paramref name="guid"/>, or null with <see cref="_lifeWhy"/> naming why none.</summary>
    private LifeStrikePick? LifeStrikeAt(FightScenario? combat, uint guid, uint wcid, double metres)
    {
        if (!Context.Facts.CombatOptions.LifeThrough)
        {
            _lifeWhy = "Life Magic fallback is disabled";
            return null;
        }

        var q = S.State.Self.Qualities;
        if (!GearCasts.TryCurrentSkill(q, MageTemplate.LifeMagic, out var life, out var why))
        {
            _lifeWhy = why;
            return null;
        }

        var initPlusRanks = q.TryGetSkill(MageTemplate.LifeMagic, out var skill) ? skill.Init + skill.Ranks : 0u;
        var seen = S.State.Objects.TryGet(guid, out var o);
        var kind = host.Kinds.Of(wcid, seen && !string.IsNullOrEmpty(o!.Name) ? o.Name! : "a creature");
        var max = kind.MaxHealth ?? (int)FightScenario.LifeThroughUnknownHealth; // the old fallback, named once a kind a leg (LegKindRead)
        var read = ThreatBoard.For(S).Health.Read(guid, S.Clock.Now); // M6 16 Q5: the one picture
        var health = read.Known ? (uint)Math.Ceiling(read.Health) : seen && o!.Health is { } share ? (uint)Math.Ceiling(share * max) : (uint)max;
        var book = S.State.Self.Spellbook;
        var floor = WarBoltPick.ComponentFloor(LevelFloor.HeldForAccount(S.State, DatReaderWriter.Enums.MagicSchool.LifeMagic, Account), Account);
        var chance = WarBoltPick.FightChance(S.State);
        var harm = LifeStrike.Choose(Context.Spells, book.Knows, _boltsRefused, life, initPlusRanks, chance, in kind, metres, Math.Max(1u, health), out _lifeWhy, floor);
        // A line walk only previews Harm. Leave the current cast and recovery decision intact.
        if (combat is null || !q.TryGetVitalLevels(MageTemplate.MaxHealth, out var hp, out var full) || ManaNow() is not { } mana)
        {
            return harm;
        }

        combat.ReadRecovery(S, guid, harm?.Spell, default, _boltsRefused);
        var situation = new DrainSituation(hp, full, mana, life, initPlusRanks, health,
            (uint)Math.Max(0, kind.MagicDefence ?? 0), metres, DrainResist.Of(wcid));
        var row = harm is not null && combat.CanPay(mana) ? HarmOtherRows.RowOf(harm.Spell.Id) : null;
        var choice = combat.ChooseLife(guid, in situation, row, harm?.LandChance ?? 0, combat.WholeCost, out var drain);
        if (choice.Spell == LifeThroughSpell.Drain)
        {
            var info = combat.AttackDrain.Levels[drain.Index].Info;
            return new LifeStrikePick(info, drain.Chance, choice.DrainTakes, $"{info.Name}: {choice.Why}");
        }

        return harm; // If mana is short, the shared order can fund this spell.
    }

    /// <summary>A cast at <paramref name="guid"/> resolved with no line (<paramref name="resolved"/> false) or with one: the counts, the switch to Life Magic and the leaving, each one line.</summary>
    /// <param name="guid">The target.</param>
    /// <param name="name">Its name.</param>
    /// <param name="spell">The spell cast.</param>
    /// <param name="lifeCast">True for a life cast (Harm Other), false for a bolt.</param>
    /// <param name="resolved">True when a damage, drain or resist line came.</param>
    /// <param name="flew">The cast was confirmed (a bolt's projectile created, a life spell sent and answered): a cast the server ended otherwise (a refusal, no projectile) is the cast policy's and the refusal rules', not a wall's.</param>
    /// <param name="launch">The caster and target positions when the projectile appeared.</param>
    /// <param name="zeroHit">The projectile reached the creature but dealt no damage.</param>
    private void NoteNoLine(uint guid, string name, string spell, bool lifeCast, bool resolved, bool flew, ShotPlace? launch = null, bool zeroHit = false)
    {
        var c = CultureInfo.InvariantCulture;
        if (resolved)
        {
            _lineShots.NoteDamage(guid);
            _lifeMissRun.Remove(guid);
            return;
        }

        if (!lifeCast)
        {
            // a bolt the server ended with no projectile was booked at its end (ServerStoppedBolt); one refused otherwise is the cast policy's and the refusal rules'
            if (flew && (zeroHit
                ? _lineShots.CountWasted(guid, name, "the bolt did zero damage", reached: true)
                : _lineShots.CountUnanswered(guid, name, "the bolt came to nothing", launch, ShotPosition(guid), FightScenario.ShotDropMovedMetres)))
            {
                GiveUpBolts(guid, name, zeroHit ? "zero damage" : "no damage or resist line from this position");
            }

            return;
        }

        var misses = _lifeMissRun[guid] = _lifeMissRun.GetValueOrDefault(guid) + 1;
        Log(string.Create(c, $"fight-back: {spell} at '{name}' 0x{guid:X8} came to nothing ({misses} in a row, {LifeTries} leave it)"));
    }

    private ShotPlace? ShotPosition(uint guid) =>
        host.WhereSheStands() is { } here && S.State.Objects.TryGet(guid, out var o) && S.Live.At(o) is { } at ? new ShotPlace(here, at) : null;

    /// <summary>Switch to Life Magic after the shot budget is spent. Unanswered shots can be retried when the range changes.</summary>
    private void GiveUpBolts(uint guid, string name, string why)
    {
        if (_lineShots.GiveUpBolts(guid))
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"fight-back: '{name}' 0x{guid:X8}: {ShotLedger.WastedBeforeDrop} bolts in a row came to nothing ({why}): its bolts are given up and Life Magic takes it, Harm Other needing no line (M6 14 the Zefir, the owner's rule: m6-life-through on the road)"));
        }
    }

    /// <summary>Her settings file's tries before she moves on (<see cref="Contracts.OwnerFigures.TriesBeforeMovingOn"/>): the life casts in a row that leave a target.</summary>
    private int LifeTries => S.State.OwnerFigures.TriesBeforeMovingOn;

    /// <summary>True when the life casts at <paramref name="guid"/> have come to nothing <see cref="LifeTries"/> times in a row.</summary>
    private bool LifeSpent(uint guid) => _lifeMissRun.GetValueOrDefault(guid) >= LifeTries;
}
