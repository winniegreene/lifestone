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
/// The swordsman on one scripted server: <see cref="HandsServer"/> answers for his weapon, his shield, his wand and what he wears by ACE's rules, <see cref="ScriptedCaster"/> for his casts, and every other appraisal reads an item with
/// no spell on it. His pass is the session's (<see cref="BuffPasses"/>), as every caller makes it. The mana comes back faster than he spends it, unless a test sets <see cref="ScriptedCaster.ManaRegenPerSecond"/>.
/// </summary>
internal sealed class SwordsmanPassRig
{
    public const string Impen = "Impenetrability";

    /// <summary>The mana a second a player gets back. SELECT type, value FROM weenie_properties_float WHERE object_Id = 1: a heartbeat of 5 s (type 1) and a mana rate of 1 (type 5).</summary>
    public const double ManaBack = 1.0 / 5;

    /// <summary>The seconds between two of the server's answers and the client's frames.</summary>
    private const double Frame = 0.1;

    /// <summary>A full pool at every frame: more than any maximum in one.</summary>
    private const double ManaForEverything = 1e5;

    private readonly IReadOnlyList<HandItem> _worn;
    private int _seen;

    /// <param name="qualities">His sheet; null: the scripted caster's, whose skills land every line.</param>
    /// <param name="spells">The spell table's rows of his lines; null: the scripted caster's.</param>
    /// <param name="known">The spells his book holds; null: every level of his lines.</param>
    /// <param name="worn">What he wears; null: his plate over his clothes (<see cref="SwordsmanSheet.Worn"/>).</param>
    /// <param name="shield">The shield on his arm; null: his starter pack's (<see cref="SwordsmanSheet.Shield"/>).</param>
    /// <param name="others">The jewelry worn beside it.</param>
    /// <param name="held">False: the hands and the packs are empty, for a test that fills them.</param>
    public SwordsmanPassRig(PlayerQualities? qualities = null, IReadOnlyDictionary<uint, SpellInfo>? spells = null, IReadOnlyList<uint>? known = null, IReadOnlyList<HandItem>? worn = null, HandItem? shield = null, int others = 0, bool held = true)
    {
        var lines = CharacterRole.Fighter.Buffs.Lines;
        known ??= [.. lines.SelectMany(l => l.Spells).Select(s => s.Id)];
        R = new WorldActionRig();
        R.H.State.Policy = Policies.Swordsman();
        Caster = qualities is null ? new ScriptedCaster(R, 426, 275, lines: [.. lines], known: [.. known]) : new ScriptedCaster(R, 1, 1, lines: [.. lines], known: [.. known]);
        (Caster.AnswerModes, Caster.ManaRegenPerSecond) = (false, ManaForEverything);
        foreach (var id in spells is null ? [] : Caster.Table.Keys.ToArray())
        {
            Caster.Table[id] = spells![id];
        }

        R.Spells([.. Caster.Table.Values]);
        Caster.TakenOff.AddRange(ScriptedCaster.PieceNames);
        var jewelry = new List<EquippedDesc>();
        for (var i = 0; i < others; i++)
        {
            var basis = ReducerHarness.Create(0x80000900 + (uint)i, ReducerHarness.Stamps(), null, name: "Ring " + i.ToString(CultureInfo.InvariantCulture));
            R.H.R.Reducer.OnCreateObject(R.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x8 } }, isUpdate: false);
            jewelry.Add(new EquippedDesc(basis.Guid, 0x40000, 0));
        }

        var q = qualities ?? R.H.State.Self.Qualities;
        R.H.Describe(new PlayerDescriptionMsg
        {
            Attributes = [.. q.Attributes.Values],
            Vitals = [.. q.Vitals.Values],
            Skills = q.Skills.ContainsKey(FighterTemplate.Shield) ? [.. q.Skills.Values] : [.. q.Skills.Values, new SkillDesc(FighterTemplate.Shield, 600, 1, SkillRules.SpecializedClass, 0, 10, 0, 0)], // over the armour of all eight lines on the shield, so that each adds something
            Equipped = [.. jewelry],
            Inventory = [],
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, q.Level).Add(SkillRules.JackOfAllTradesProperty, 1),
            Spells = known.ToImmutableDictionary(id => id, _ => 2f),
        });
        R.CombatModeIs(CombatModes.NonCombat);
        Hands = new HandsServer(R);
        View = new RigView(R);
        _seen = R.H.Net.Sends.Count;
        _worn = worn ?? SwordsmanSheet.Worn;
        foreach (var piece in _worn)
        {
            Pieces.Add(Hands.Wear(piece));
            Caster.MorePieces.Add(piece.Name);
        }

        if (held)
        {
            Dirk = Hands.Wear(HandItem.AcademyDirk);
            Shield = Hands.Wear(shield ?? SwordsmanSheet.Shield);
            Wand = Hands.Give(HandItem.TrainingWand);
            Caster.ItemTargets[Shield] = (shield ?? SwordsmanSheet.Shield).Name;
        }

        Hands.Ops.Clear();
    }

    public WorldActionRig R { get; }

    public ScriptedCaster Caster { get; }

    public HandsServer Hands { get; }

    public IGameSessionView View { get; }

    public BuffOptions Options { get; init; } = new();

    /// <summary>What he wears, by guid, in the order it was given.</summary>
    public List<uint> Pieces { get; } = [];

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

    /// <summary>What he wears and the shield are examined, as after the start audit.</summary>
    public void Examine()
    {
        uint[] all = [.. Pieces, Shield];
        foreach (var piece in all)
        {
            View.Actions.Identify(piece);
        }

        Assert.True(While(_ => !all.All(piece => State.Appraisals.TryGet(piece, out var a) && !a.IsNotFound), 60), "a piece is not examined");
    }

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

    /// <summary>
    /// What he wears casts its own spells on him, as the server does when a piece is put on (<c>TryActivateSpells</c>, Player_Inventory.cs 324-370 @95ef426d), without an end (<c>BuildEntry</c>, EnchantmentManager.cs 231-236). His plate's
    /// are level II of his six attributes. Its Impenetrability is on the piece, where the appraisal shows it.
    /// </summary>
    public void LandWornSpells()
    {
        foreach (var (guid, piece) in Pieces.Zip(_worn))
        {
            foreach (var id in piece.Spells.Where(id => LineOf(id) is { Role: not ProfileRole.ItemBuffArmor }))
            {
                var (mod, info) = (BuffStatMods.BySpell[id], Caster.Table[id]);
                R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)id, 1, (ushort)info.Category, 0, info.Power, 0.0, -1, guid, 0f, 0f, 0.0, mod.Type, mod.Key, (float)mod.Value, 0)));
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
