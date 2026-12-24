using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The swordsman on one scripted server: <see cref="HandsServer"/> answers for his weapon, his shield and his wand by ACE's rules, <see cref="ScriptedCaster"/> for his casts, and every other appraisal reads an item with no spell on
/// it. His pass is the session's (<see cref="BuffPasses"/>), as every caller makes it.
/// </summary>
internal sealed class SwordsmanPassRig
{
    public const string Impen = "Impenetrability";

    /// <summary>The mana a second a player gets back. SELECT type, value FROM weenie_properties_float WHERE object_Id = 1: a heartbeat of 5 s (type 1) and a mana rate of 1 (type 5).</summary>
    public const double ManaBack = 1.0 / 5;

    /// <summary>The seconds between two of the server's answers and the client's frames.</summary>
    private const double Frame = 0.1;

    private int _seen;

    /// <param name="qualities">His sheet; null: the scripted caster's, whose skills land every line.</param>
    /// <param name="spells">The spell table's rows of his lines; null: the scripted caster's.</param>
    /// <param name="known">The spells his book holds; null: every level of his lines.</param>
    /// <param name="armour">The worn pieces an armour line lands on.</param>
    /// <param name="others">The jewelry worn beside them.</param>
    /// <param name="held">False: the hands and the packs are empty, for a test that fills them.</param>
    public SwordsmanPassRig(PlayerQualities? qualities = null, IReadOnlyDictionary<uint, SpellInfo>? spells = null, IReadOnlyList<uint>? known = null, int armour = 5, int others = 0, bool held = true)
    {
        var lines = CharacterRole.Fighter.Buffs.Lines;
        known ??= [.. lines.SelectMany(l => l.Spells).Select(s => s.Id)];
        R = new WorldActionRig();
        R.H.State.Policy = Policies.Swordsman();
        Caster = qualities is null ? new ScriptedCaster(R, 426, 275, lines: [.. lines], known: [.. known]) : new ScriptedCaster(R, 1, 1, lines: [.. lines], known: [.. known]);
        Caster.AnswerModes = false;
        foreach (var id in spells is null ? [] : Caster.Table.Keys.ToArray())
        {
            Caster.Table[id] = spells![id];
        }

        R.Spells([.. Caster.Table.Values]);
        Caster.TakenOff.AddRange(ScriptedCaster.PieceNames.Skip(armour));
        var worn = Caster.PieceGuids.Take(armour).Select(g => new EquippedDesc(g, 0x200, 0)).ToList();
        for (var i = Caster.PieceGuids.Count; i < armour + others; i++)
        {
            var (guid, clothing) = (0x80000900 + (uint)i, i < armour);
            var name = (clothing ? "Piece " : "Ring ") + i.ToString(CultureInfo.InvariantCulture);
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
            R.H.R.Reducer.OnCreateObject(R.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = clothing ? 0x2u : 0x8u } }, isUpdate: false);
            worn.Add(new EquippedDesc(guid, 0x40000, 0));
            if (clothing)
            {
                Caster.MorePieces.Add(name);
            }
        }

        var q = qualities ?? R.H.State.Self.Qualities;
        R.H.Describe(new PlayerDescriptionMsg
        {
            Attributes = [.. q.Attributes.Values],
            Vitals = [.. q.Vitals.Values],
            Skills = [.. q.Skills.Values],
            Equipped = [.. worn],
            Inventory = [],
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, q.Level).Add(SkillRules.JackOfAllTradesProperty, 1),
            Spells = known.ToImmutableDictionary(id => id, _ => 2f),
        });
        R.CombatModeIs(CombatModes.NonCombat);
        Hands = new HandsServer(R);
        View = new RigView(R);
        _seen = R.H.Net.Sends.Count;
        if (held)
        {
            Dirk = Hands.Wear(HandItem.AcademyDirk);
            Shield = Hands.Wear(HandItem.RoundShield);
            Wand = Hands.Give(HandItem.TrainingWand);
            Caster.ItemTargets[Shield] = HandItem.RoundShield.Name;
        }

        Hands.Ops.Clear();
    }

    public WorldActionRig R { get; }

    public ScriptedCaster Caster { get; }

    public HandsServer Hands { get; }

    public IGameSessionView View { get; }

    public BuffOptions Options { get; init; } = new();

    public uint Dirk { get; }

    public uint Shield { get; }

    public uint Wand { get; }

    public GameState State => R.H.State;

    public double Now => R.H.R.Clock.Now;

    /// <summary>What his hands were asked to do, without the appraisals.</summary>
    public List<string> Moves => [.. Hands.Ops.Where(o => !o.StartsWith("read:", StringComparison.Ordinal))];

    /// <summary>The lines cast at his own gear and at himself, one name a cast.</summary>
    public List<string> CastLines => [.. Caster.Answered.Where(a => !a.Fizzled).Select(a => LineOf(a.Spell)).OfType<ProfileLine>().Where(l => l.IsBuff).Select(l => l.Name)];

    /// <summary>The lines cast at the shield.</summary>
    public List<string> ShieldLines => [.. Caster.OnItems.Where(c => c.Item == Shield).Select(c => LineOf(c.Spell)!.Name)];

    public BuffCycle Pass() => BuffPasses.Pass(View, Caster.Table, Options, R.H.Log);

    public static ProfileLine? LineOf(uint spell) => CharacterRole.Fighter.Buffs.Lines.FirstOrDefault(l => l.Spells.Any(s => s.Id == spell));

    /// <summary>One frame of the server, then one of the client.</summary>
    public void Tick(double seconds = Frame)
    {
        R.Tick(seconds);
        Hands.Pump();
        Caster.Pump();
        Appraise();
        R.Tick();
    }

    /// <summary>Steps <paramref name="step"/> once a frame while it answers true; false when it did not end within <paramref name="seconds"/>.</summary>
    public bool While(Func<double, bool> step, double seconds = 1200, Action? each = null)
    {
        for (var end = Now + seconds; Now < end;)
        {
            Tick();
            each?.Invoke();
            if (!step(Now))
            {
                return true;
            }
        }

        return false;
    }

    public BuffStatus Run(BuffCycle pass, double seconds = 1200, Action? each = null)
    {
        Assert.True(pass.Start(Now), pass.Result?.Failure);
        Assert.True(While(now => pass.Step(now) == BuffStatus.Running, seconds, each), "the pass did not end: " + pass.Stage);
        return pass.Status;
    }

    /// <summary>The bot's round stands on him for <paramref name="seconds"/>: each line of <paramref name="round"/> that is one of his own too, with the stat mod of his own line's level VII.</summary>
    public void LandRound(BuffBotProfile round, double seconds = 3600)
    {
        foreach (var bot in round.Lines)
        {
            if (CharacterRole.Fighter.Buffs.LineNamed(bot.Line) is { Spells.Count: >= 7 } own)
            {
                var mod = BuffStatMods.BySpell.TryGetValue(own.Spells[6].Id, out var known) ? known : new BuffStatMod(own.Spells[6].Id, 0x9001, 1, 0.0);
                var info = Caster.Table[own.Spells[6].Id];
                R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)bot.SpellId, 1, (ushort)info.Category, 0, info.Power, 0.0, seconds, 0x50000777, 0f, 0f, 0.0, mod.Type, mod.Key, (float)mod.Value, 0)));
            }
        }

        R.Tick();
    }

    private void Appraise()
    {
        var sends = R.H.Net.Sends;
        for (; _seen < sends.Count; _seen++)
        {
            var send = sends[_seen];
            if (send.Kind == FakeSendKind.Identify && !Hands.Owns(send.Guid))
            {
                R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, send.Guid, new AceAppraisal { Success = true }));
            }
        }
    }

    private sealed class RigView(WorldActionRig rig) : IGameSessionView
    {
        public GameState State => rig.H.State;

        public IEventBus Events => rig.H.R.Bus;

        public IActionApi Actions => rig.Api;

        public PlayerTools Tools => rig.Api.Tools;

        public SessionClock Clock => rig.H.R.Clock;

        public ActionLog ActionLog => rig.H.ActionLog;

        public LinkStats Link => default;
    }
}
