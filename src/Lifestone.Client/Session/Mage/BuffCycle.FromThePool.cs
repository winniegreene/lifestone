using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The pass of a character that casts nothing in the field (docs/hazzard.md, "His own buffs"). His weapon is put away for it, so it begins only when it has something to do, casts what the mana at hand pays for, the most useful line
/// first, and ends. It turns no stamina into mana, drinks nothing and waits for nothing.
/// </summary>
public sealed partial class BuffCycle
{
    /// <summary>A line that is due: the level a pass casts now, its price, what it takes off a blow (<see cref="BlowFactor"/>), whether it stands past the margin at a lower level, and whether it stood this session and has run out.</summary>
    private readonly record struct DueLine(WantedLine Line, int Index, uint Price, double Worth, bool Stands, bool RunOut, bool Active)
    {
        public bool Blow => Worth > double.Epsilon;

        // The lines whose mana is kept for them, and for which a pass begins
        public bool First => Blow || Serves(Line);

        // Of these, what has run out; a line of a blow that he lacks; one that serves his swings or his rests; what still stands and is renewed; the rest
        public int Rank => RunOut && First ? 0 : Active ? 3 : Blow ? 1 : Serves(Line) ? 2 : 4;
    }

    // The lines that change no blow and pay all the same: his strikes land by the one, and the other cuts his rests short
    private static bool Serves(WantedLine w) => BuffProfiles.SwordsmanFirst.Contains(w.Name);

    /// <summary>The seconds an answer of <see cref="NextPoolPassIn"/> stands: it weighs every line, and the panel asks each frame. Lifestone's own.</summary>
    private const double NextReadSeconds = 1;

    private readonly List<DueLine> _dueLines = [];
    private readonly List<(double Until, uint Price)> _later = []; // the lines that come due before a spent pool is full again
    private readonly HashSet<int> _passTried = [];
    private readonly HashSet<string> _unreadNoted = [];
    private readonly HashSet<string> _passUncast = []; // the lines of this pass the server answered without enchanting anything
    private readonly Dictionary<int, string> _notDueWhy = []; // why a line is not cast, as the log last said it
    private bool _passAsked;
    private (double At, double? In) _nextRead = (double.NegativeInfinity, null);

    /// <summary>The DamageType bits the creatures of his ground deal, wherever he stands (<see cref="ArmourBanes.FieldMask"/>); null or 0: not known, and every type counts alike.</summary>
    public uint? GroundDamageTypes { get; set; }

    /// <summary>The Melee Defense of each kind he hunts on his ground (<see cref="GroundRules.MeleeDefences"/>); null or none: not known, and the mastery of his weapon goes after every line of a blow.</summary>
    public IReadOnlyList<uint>? GroundDefences { get; set; }

    /// <summary>True when lines were due at the last read of such a pass (<see cref="PassCastsNow(double, List{string})"/>). With none to cast and no <see cref="HandsLack"/>, the mana does not pay for them.</summary>
    public bool LinesDue => _dueLines.Count > 0;

    /// <summary>The names of the lines <see cref="LinesDue"/> tells of, the most useful first.</summary>
    public IEnumerable<string> DueNames => _dueLines.Select(d => d.Line.Name);

    /// <summary>Those of the <see cref="RebuffDue"/> lines that stand past the margin and are due for the higher level he casts now.</summary>
    public IEnumerable<string> StrongerNames => _dueLines.Where(d => d.Stands && KeptUp(d.Line)).Select(d => d.Line.Name);

    private bool FromThePool => !_state.Policy.Role.CastsInTheField;

    /// <summary>
    /// The one question before such a pass, whoever would begin it: his hands can hold a caster, a line is due, and the mana is full or pays for every due line of a blow and those of <see cref="BuffProfiles.SwordsmanFirst"/>; for every due line
    /// where none of these is due. So the lines a pass could not pay for wait until the mana is back, and the weapon is not put away again while it fills. One of these that has run out waits for its own price alone: he fights without it until it is cast. <see cref="_dueLines"/> holds the due lines after it.
    /// </summary>
    private bool PassPays(double now, double margin, out uint mana)
    {
        ReadDueLines(now, margin);
        if (!_state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out mana, out var max) || HandsLack() is not null || _dueLines.Count == 0)
        {
            return false;
        }

        var have = mana;
        var asked = _dueLines.Where(d => d.First).Sum(d => (long)d.Price);
        return have >= Math.Min(max, asked > 0 ? asked : _dueLines.Sum(d => (long)d.Price)) || _dueLines.Exists(d => d.RunOut && d.First && d.Price <= have);
    }

    /// <summary>
    /// The lines a pass has to cast now, the most useful first: wanted, not held back by a failed pass, a level of it can be cast, a piece it lands on carries less than that level or loses it within the margin, and it takes something off a
    /// blow of his ground's creatures. Of the lines of a blow and the two of <see cref="BuffProfiles.SwordsmanFirst"/>, what has run out goes first and what still stands goes last, and between them the two follow those of a blow. The other
    /// lines that change no blow, and those on a piece not examined, come after all of them in the profile's order, whether they stood before or not.
    /// </summary>
    private void ReadDueLines(double now, double margin)
    {
        _dueLines.Clear();
        CollectExpected();
        if (!_state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max))
        {
            return;
        }

        BlowFactor? blow = null;
        foreach (var w in _order)
        {
            if (!HasPieces(w) || !Wants(w) || _ledger.LeftAtLimit(w.Name, now))
            {
                continue;
            }

            var active = ActiveState(w, now, out var level, out var left) && left > 0;
            if (active)
            {
                _ledger.Stood.Add(w.Name);
            }

            var index = Choose(w, out var why);
            if (index < 0 || w.Infos[index] is not { } info)
            {
                NoteNotDue(w, index < 0 ? why : w.Line.Spells[index].Name + " is not in the SpellTable");
                continue;
            }

            var stands = active && left > margin;
            if (stands && level >= index)
            {
                NoteNotDue(w, null);
                continue;
            }

            var worth = Worth(blow ??= Blow(now, margin), w, index, info, now + margin) ?? double.Epsilon;
            if (worth > 0)
            {
                NoteNotDue(w, null);
                _dueLines.Add(new DueLine(w, index, PriceOf(w, index, max, out _), worth, stands, RunOut: !active && KeptUp(w) && _ledger.Stood.Contains(w.Name), active));
            }
            else
            {
                NoteNotDue(w, string.Create(CultureInfo.InvariantCulture, $"{info.Name} takes nothing off a blow of the ground's damage types 0x{GroundDamageTypes ?? 0:X}"));
            }
        }

        _dueLines.Sort(static (a, b) => a.Rank.CompareTo(b.Rank) is not 0 and var first ? first : b.Worth.CompareTo(a.Worth) is not 0 and var by ? by : a.Line.Index.CompareTo(b.Line.Index));
    }

    /// <summary>Logs why a line is not cast, when the reason is another than the log last gave; null when there is none.</summary>
    private void NoteNotDue(WantedLine w, string? why)
    {
        if (why is null)
        {
            _notDueWhy.Remove(w.Index);
        }
        else if (_notDueWhy.GetValueOrDefault(w.Index) != why)
        {
            _notDueWhy[w.Index] = why;
            _log.Info(LogCategory, $"buff: pass: {w.Name}: {why}: not due");
        }
    }

    private double? Worth(BlowFactor blow, WantedLine w, int index, SpellInfo info, double until) =>
        w.Armour ? blow.OnPieces(info.Id, w.OnShield)
        : GearBuffs.RowOf(w.Line, w.Line.Spells[index], info, _state.Self.Guid) is not { } row ? null
        : w.Name == FighterProfile.Brawler.WeaponMastery.Name ? OnAKill(blow, row, until)
        : blow.OnHim(row);

    /// <summary>
    /// What the mastery of his weapon takes off what a kill costs him: with fewer strikes that miss, a kill takes less time, and fewer blows fall in it. The mean over the creatures of his ground; null where they or his weapon are not
    /// known. Never 0: where every strike lands the line still comes due, after those of a blow.
    /// </summary>
    private double? OnAKill(BlowFactor blow, EnchantmentDesc row, double until)
    {
        var on = GearBuffs.Active(_state.Self.Qualities, until);
        return GroundDefences is { Count: > 0 } defences && SwingSheetLive.AttackOf(_state, on) is { } without && SwingSheetLive.AttackOf(_state, [.. on, row]) is { } with
            ? Math.Max(double.Epsilon, blow.Kept * defences.Average(d => 1 - (SwingMath.HitChance(without, d) / SwingMath.HitChance(with, d))))
            : null;
    }

    /// <summary>What a blow of his ground's creatures keeps of its damage as he stands now (<see cref="BlowFactor.Kept"/>).</summary>
    public double BlowKept(double now)
    {
        CollectExpected();
        return Blow(now, 0).Kept;
    }

    /// <summary>A blow as it meets what stands on him, his pieces and his shield past the margin.</summary>
    private BlowFactor Blow(double now, double margin)
    {
        var blow = new BlowFactor(_state, _shield, GroundDamageTypes ?? 0, GearBuffs.Active(_state.Self.Qualities, now + margin), (piece, key, value) => OnPiece(piece, key, value, now + margin));
        foreach (var name in blow.Unread)
        {
            if (_unreadNoted.Add(name))
            {
                _log.Warn(LogCategory, $"buff: pass: {name} is not examined: a blow is weighed without it");
            }
        }

        return blow;
    }

    /// <summary>
    /// What the spells on a piece add to <paramref name="key"/> past <paramref name="until"/>, with <paramref name="value"/> cast on it. Of one family the server counts the strongest, cast or the piece's own
    /// (<c>GetEnchantmentsTopLayer</c>, PropertiesEnchantmentRegistryExtensions.cs 141-163 @95ef426d), and it adds the families up (<c>GetAdditiveMod</c>, EnchantmentManager.cs 814-848): a cantrip counts beside a line.
    /// </summary>
    private double OnPiece(uint piece, uint key, double value, double until)
    {
        var family = 0u;
        foreach (var w in _order)
        {
            if (w.OnShield || !ArmourSpellRows.ById.TryGetValue(w.Ids[0], out var row) || row.Key != key)
            {
                continue;
            }

            family = row.Category;
            if (_ledger.TryGet(piece, w.Line.Name, out var entry) && entry.ExpiresAt > until && ArmourSpellRows.ById.TryGetValue(entry.SpellId, out var cast))
            {
                value = Math.Max(value, cast.Value);
            }
        }

        var beside = 0.0;
        foreach (var id in OwnSpells(piece))
        {
            if (ArmourSpellRows.ById.TryGetValue(id, out var own) && own.Key == key)
            {
                (value, beside) = own.Category == family ? (Math.Max(value, own.Value), beside) : (value, beside + own.Value);
            }
        }

        return value + beside;
    }

    /// <summary>
    /// The piece's own spells while they are on it. The server casts them when it is put on, without an end, while it has mana and the wearer meets what they ask (<c>TryActivateSpells</c>, Player_Inventory.cs 324-370 @95ef426d). At no
    /// mana it takes them off, and a refill brings none back until the piece is worn again (<c>HandleManaDepleted</c>, Player_Tick.cs 681-699).
    /// </summary>
    private ImmutableArray<uint> OwnSpells(uint piece) =>
        _state.Appraisals.TryGet(piece, out var a) && !a.IsNotFound && !GearScore.OutOfMana(a) && SelfEquipJudge.ActivationUnmet(a, new QualitiesSkills(_state.Self.Qualities)) is null
        && !(_state.Objects.TryGet(piece, out var o) && CasterSpellsDropped.Shared.IsDropped(piece, o.Name)) ? a.Spells : [];

    /// <summary>The highest level of an armour line that adds no more than the piece's own spell of the family, or -1.</summary>
    private int OwnLevel(WantedLine w, uint piece)
    {
        if (!FromThePool || !ArmourSpellRows.ById.TryGetValue(w.Ids[0], out var family))
        {
            return -1;
        }

        var own = 0.0;
        foreach (var id in OwnSpells(piece))
        {
            own = ArmourSpellRows.ById.TryGetValue(id, out var row) && row.Category == family.Category ? Math.Max(own, row.Value) : own;
        }

        var level = own > 0 ? w.Ids.Length - 1 : -1; // no lambda: every caller's reads of a frame come through here, and a closure would be made for each
        while (level >= 0 && !(ArmourSpellRows.ById.TryGetValue(w.Ids[level], out var row) && row.Value <= own))
        {
            level--;
        }

        return level;
    }

    /// <summary>The lines a pass begun now would cast, for <see cref="PassCastsNow(double, List{string}, double)"/>.</summary>
    private int PoolCasts(double now, List<string> into)
    {
        if (PassPays(now, _options.RebuffMarginSeconds, out var mana))
        {
            foreach (var due in _dueLines)
            {
                if (due.Price <= mana)
                {
                    mana -= due.Price;
                    into.Add(due.Line.Name);
                }
            }
        }

        return into.Count;
    }

    /// <summary>
    /// The mana no other spell of his takes now: what the lines of a blow and the two of <see cref="BuffProfiles.SwordsmanFirst"/> need that a pass has to cast, whether or not the mana pays for them yet, and what those of them that stand need as
    /// they come due, less what comes back until then. So each finds the mana it would have found without that spell. The other lines wait for what is left: all of them together ask for several times his pool.
    /// </summary>
    internal double ManaOwed(double now)
    {
        if (!FromThePool || _state.Policy.NoOwnBuffs is not null || HandsLack() is not null)
        {
            return 0;
        }

        ReadDueLines(now, _options.RebuffMarginSeconds);
        var owed = _dueLines.Where(d => d.First && KeptUp(d.Line)).Sum(d => (double)d.Price);
        return _state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max) ? owed + OwedLater(now, max) : owed;
    }

    // What he has to hold now for the lines that stand, counted back from the last that comes due before a spent pool is full again. No pass waits for more than a full pool
    private double OwedLater(double now, uint max)
    {
        var back = VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1.0, VitalsPolicy.RegenMultipliers(_state.Self.Qualities).Mana);
        _later.Clear();
        foreach (var w in _order)
        {
            if (HasPieces(w) && Wants(w) && KeptUp(w) && ActiveState(w, now, out _, out var left) && left - _options.RebuffMarginSeconds is > 0 and var until && until * back < max && !_dueLines.Exists(d => d.Line == w)
                && Choose(w, out _) is >= 0 and var index && w.Infos[index] is { } info && (Serves(w) || Worth(Blow(now, left), w, index, info, now + left) > 0))
            {
                _later.Add((until, PriceOf(w, index, max, out _)));
            }
        }

        _later.Sort(static (a, b) => b.Until.CompareTo(a.Until));
        var (owed, at) = (0.0, double.PositiveInfinity);
        foreach (var (until, price) in _later)
        {
            (owed, at) = (Math.Min(max, price + Math.Max(0, owed - (back * (at - until)))), until);
        }

        return Math.Max(0, owed - (back * at));
    }

    /// <summary>True when the pack holds what a cast of <paramref name="info"/> needs (<see cref="LevelFloor"/>).</summary>
    internal bool HasComponents(SpellInfo info) => LevelFloor.HeldForAccount(_state, info.School, _options.AccountName) is not { } held || !LevelFloor.ShortOf(held, info, out _, _options.AccountName);

    /// <summary>The due lines when a pass would begin now, for <see cref="RebuffDue"/>.</summary>
    private List<string> PoolDue(double now, double margin) => PassPays(now, margin, out _) ? [.. _dueLines.Where(d => KeptUp(d.Line)).Select(d => d.Line.Name)] : [];

    /// <summary>A line his settings keep for a pass that something else began never stops his fight.</summary>
    private bool KeptUp(WantedLine w) => !_state.OwnerFigures.StartOnly(w.Line.Name);

    /// <summary>For <see cref="NextRebuffIn"/>: 0 when a pass would begin now, else the seconds until a line comes under the margin; null when none is kept up, or while the lines that are due wait for the mana.</summary>
    private double? NextPoolPassIn(double now, double margin)
    {
        if (now >= _nextRead.At && now < _nextRead.At + NextReadSeconds)
        {
            return _nextRead.In;
        }

        double? next = null;
        if (PoolDue(now, margin).Count > 0)
        {
            next = 0;
        }
        else if (HandsLack() is null && !_dueLines.Exists(d => KeptUp(d.Line)))
        {
            foreach (var w in _order)
            {
                if (HasPieces(w) && Wants(w) && KeptUp(w) && ActiveState(w, now, out _, out var left) && !double.IsPositiveInfinity(left))
                {
                    next = Math.Min(next ?? double.PositiveInfinity, Math.Max(0, left - margin));
                }
            }
        }

        _nextRead = (now, next);
        return next;
    }

    /// <summary>Begins the most useful due line the mana pays for and this pass has not tried; the pass ends when there is none.</summary>
    private bool BeginPoolLine(double now)
    {
        var begins = PassPays(now, _margin, out var mana);
        if (!_passAsked)
        {
            _passAsked = true;
            (HandsAside.Of(_state).ManaSpent, HandsAside.Of(_state).Uncast) = (false, false);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"buff: pass: {(begins ? "begins" : "nothing to cast now")}: mana {mana}, a blow keeps {100 * BlowKept(now):0.0} % of its damage, {_dueLines.Count} lines due: {string.Join(", ", _dueLines.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Line.Infos[d.Index]!.Name}{(d.Line.OnShield ? " on the shield" : string.Empty)} for {d.Price} takes {d.Worth:0.0000} of a blow")))}"));
            if (!begins)
            {
                return HandsLack() is null || !LinesDue ? Finish(now) : CasterInHand(now, _dueLines[0].Line); // the swap ends the pass by the name of what is missing
            }
        }

        var left = 0;
        foreach (var due in _dueLines)
        {
            if (_passTried.Contains(due.Line.Index))
            {
                continue;
            }

            if (due.Price > mana)
            {
                left++;
                continue;
            }

            if (!_handsReady && !CasterInHand(now, due.Line))
            {
                return Status == BuffStatus.Running;
            }

            _passTried.Add(due.Line.Index);
            _line = due.Line.Index;
            return ToMana(due.Line, due.Index, ActiveState(due.Line, now, out _, out _));
        }

        if (left > 0)
        {
            HandsAside.Of(_state).ManaSpent = true;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"buff: pass: mana {mana} pays for none of the {left} lines left: he goes on with what stands, and the next pass begins once the mana pays for one that has run out, pays for all of them or is full"));
        }

        return Finish(now);
    }

    /// <summary>The mana step of such a pass: the cast when the mana still pays for it, else the next line (the second try after a fizzle, or a maximum that fell).</summary>
    private bool PoolManaStep(double now, WantedLine w, uint mana, uint max)
    {
        var info = w.Infos[_castIndex]!;
        var price = PriceOf(w, _castIndex, max, out _pricedPieces);
        if (mana < price)
        {
            return NextLine();
        }

        SendBuff(w, info, price, now, price);
        return false;
    }
}
