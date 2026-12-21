using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using DatReaderWriter.Enums;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>M5 7 P7j (D143, D141): why a spell of the ground's learn list was not bought or not learned on a trip.</summary>
public enum LearnReason
{
    /// <summary>Nothing stands in the way.</summary>
    None,

    /// <summary>The spellbook holds the spell: the scroll is never bought again.</summary>
    Known,

    /// <summary>No PlayerDescription has filled the spellbook yet: nothing is bought on an assumption.</summary>
    SpellbookUnread,

    /// <summary>The spell's school is not trained (ACE: "You are not trained in ...!").</summary>
    Untrained,

    /// <summary>The school's current skill is under the spell's power less ACE's margin of 50 (ACE: "You are not skilled enough in ... to learn this spell.").</summary>
    SkillShort,

    /// <summary>The scroll is not in the pack when it is to be read (not bought: the coin, the pack or the vendor said no).</summary>
    NoScroll,

    /// <summary>The use was refused (a UseDone with an error, or no answer).</summary>
    UseRefused,

    /// <summary>The use was confirmed but the spellbook did not gain the spell within the wait.</summary>
    NotLearned,

    /// <summary>A refusal earlier in the session: not tried again until the session ends (no loop).</summary>
    RefusedBefore,

    /// <summary>M6 4 t4a: the trip by the Town Network to the town that sells it failed by name (a hop, the walk to the scrivener, the buy): not tried again this session (no loop).</summary>
    TownTrip,
}

/// <summary>
/// M5 7 P7j (D143, the owner: learned by play): the resupply's learn step. For each spell of the ground's learn list (<see cref="HuntingGround.Learn"/>) the spellbook lacks, the trip buys one scroll at the profile's vendor on its walk
/// (before: the spellbook is read, the spell is not in it, the school meets ACE's requirement; the buy's own checks then hold the coin and a free slot) and reads it after the walk (before: the scroll is in the pack and the skill still
/// meets the requirement; act: Use; after: the spellbook holds the spell from the server's MagicUpdateSpell, and ACE's "You learn the ... spell." line). A spell the spellbook holds is never bought again; a refusal is logged with its
/// <see cref="LearnReason"/> and remembered in <see cref="SaleMemory.LearnRefused"/>, so no trip of the session tries it again (no loop).
/// </summary>
/// <remarks>
/// ACE (@95ef426d): <c>Scroll.ActOnUse</c> (Scroll.cs 45-127) sets the player to peace, plays the reading motion, waits 1 s, then answers "You already know that spell!" (86-90), or, when <c>Player.CanReadScroll</c> (Player_Skills.cs
/// 458-471) fails, "You are not trained in X!" or "You are not skilled enough in X to learn this spell." (96-105), else consumes the scroll and calls <c>LearnSpellWithNetworking</c> (Player_Spells.cs 48-78: GameEvent 0x02C1
/// MagicUpdateSpell and "You learn the X spell."), then "The scroll is destroyed." (112). The UseDone follows the whole motion (Player_Use.cs 223-238), with no error either way: the chat line and the spellbook are the proof.
/// </remarks>
public sealed partial class ResupplyRun
{
    /// <summary>ACE's margin under a scroll spell's power that the school's current skill must reach (<c>magicSkillCheckMargin</c>, Player_Skills.cs 456 @95ef426d).</summary>
    public const uint ScrollSkillMargin = 50;

    /// <summary>WeenieError 0x001D, ACE's "You're too busy!" (<c>Scroll.ActOnUse</c>, Scroll.cs 58-62 @95ef426d).</summary>
    private const uint YoureTooBusy = WeenieErrorText.YoureTooBusy;

    /// <summary>The longest wait for the spellbook to gain the spell after the use (ACE's reading motion, the 1 s read and the ready motion take about 4 s).</summary>
    public const double LearnSeconds = 15;

    /// <summary>
    /// M6 sprint (owner ruling 2026-11-19: a busy answer waits only the server's own time, and lag past it is re-sent at once): the pause after a "too busy" answer when the server's own busy time is spent (lag), before the next re-send
    /// (Lifestone's own; was 2 s and one re-send).
    /// </summary>
    public const double BusyPauseSeconds = 0.5;

    /// <summary>The re-sends after "too busy" answers before the read is refused (Lifestone's own: lag, not a wait).</summary>
    public const int BusyResends = 5;

    /// <summary>ACE's <c>MotionCommand.Reading</c> (0x4000001C, ACE.Entity/Enum/MotionCommand.cs:35 @95ef426d): the motion a scroll read plays.</summary>
    private const uint ReadingMotion = 0x4000001C;

    /// <summary>ACE's fixed read time inside the chain (<c>Scroll.ActOnUse</c>: <c>readTime = 1.0f</c>, Scroll.cs 80-81 @95ef426d).</summary>
    private const double ScrollReadTime = 1.0;

    private double _readBusyUntil = double.NegativeInfinity;
    private double? _readBusySeconds;
    private bool _readBusyTold;

    /// <summary>
    /// How long ACE holds the player busy after a read reaches it (<c>Scroll.ActOnUse</c>, Scroll.cs 64-124 @95ef426d, at peace): the Reading motion's length, the 1 s read, the Ready motion's length, then Reading's length again before
    /// <c>IsBusy = false</c>; each length is ACE's <c>MotionTable.GetAnimationLength</c> over the player's motion table in NonCombat (<see cref="CastGesturePlanner.AceAnimationLength(Lifestone.Data.Animation.MotionTableData, IAnimationSource, uint, uint)"/>).
    /// Null when the dats or her motion table are not at hand: the reads then go back to back and a "too busy" answer is re-sent (the lag rule).
    /// </summary>
    private double? ReadBusySeconds()
    {
        if (_readBusySeconds is { } known)
        {
            return known;
        }

        if (Context.Dats is not { } dats || !S.State.Objects.TryGet(S.State.Self.Guid, out var self) || self.Physics.MotionTableId is not (> 0 and var tableId))
        {
            return null;
        }

        var source = new DatAnimationSource(dats);
        if (source.GetMotionTable(tableId) is not { } table)
        {
            return null;
        }

        var reading = CastGesturePlanner.AceAnimationLength(table, source, MotionCommands.NonCombat, ReadingMotion);
        var ready = CastGesturePlanner.AceAnimationLength(table, source, MotionCommands.NonCombat, MotionCommands.Ready);
        _readBusySeconds = reading + ScrollReadTime + ready + reading;
        if (!_readBusyTold)
        {
            _readBusyTold = true;
            Log(Text($"learn: ACE holds a read busy {_readBusySeconds:0.00} s (Reading {reading:0.00} s, the read {ScrollReadTime:0.#} s, Ready {ready:0.00} s, Reading again; motion table 0x{tableId:X8}): the next read waits that long after the last one's send (m6-read-server-time)"));
        }

        return _readBusySeconds;
    }

    private readonly List<LearnLine> _toRead = [];

    /// <summary>M6 4 t4a: the plan's lines sold only off home, each with its trip by the Town Network and the catalog's price (read on that trip, not on the home walk).</summary>
    private readonly List<(LearnLine Learn, TownTripPlan Plan, int Price)> _townLearns = [];

    /// <summary>M6 sprint (<c>m6-gate-learn-floor</c>): the spells of this trip's plan lines a gate due at her level wants learned (<see cref="LearnNeed.Gate"/>): their scrolls are paid from the whole purse.</summary>
    private readonly HashSet<uint> _gateLearns = [];

    /// <summary>The gate scrolls bought though ACE will not let her read them yet (<see cref="LearnReason.SkillShort"/>): carried unread, never in <see cref="_toRead"/>.</summary>
    private readonly HashSet<uint> _carryGate = [];

    /// <summary>The spells learned on this trip.</summary>
    public int Learned { get; private set; }

    /// <summary>The scrolls bought for the learn list on this trip.</summary>
    public int ScrollsBought { get; private set; }

    /// <summary>The learn list's refusals on this trip, one per spell, as "spell:reason".</summary>
    public List<string> LearnRefusals { get; } = [];

    /// <summary>The learn step's line for the trip's end (the lead's grep: <c>resupply: learn:</c>).</summary>
    public string LearnFields => string.Create(CultureInfo.InvariantCulture, $"learned={Learned} scrolls_bought={ScrollsBought} learn_refused={(LearnRefusals.Count == 0 ? "none" : string.Join('+', LearnRefusals))}");

    /// <summary>
    /// ACE's <c>Player.CanReadScroll</c> (Player_Skills.cs 458-471 @95ef426d) over the read model: a spell of power under 50 or from 300 is read by anyone; else the school is trained and its current skill (with the buffs, as ACE's
    /// <c>Current</c>) is at least the power less <see cref="ScrollSkillMargin"/>. <paramref name="why"/> names the numbers.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="school">The spell's school.</param>
    /// <param name="power">The spell's power.</param>
    /// <param name="why">The numbers, or the reason the skill could not be read.</param>
    public static LearnReason CanRead(PlayerQualities q, MagicSchool school, uint power, out string why)
    {
        ArgumentNullException.ThrowIfNull(q);
        if (power < 50 || power >= 300)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"power {power} needs no skill (ACE: under 50 or from 300)");
            return LearnReason.None;
        }

        if (!GearCasts.TryCurrentSkill(q, GearCasts.SkillOf(school), out var skill, out var noSkill))
        {
            why = noSkill;
            return LearnReason.Untrained;
        }

        return CanRead(skill, school, power, out why);
    }

    /// <summary>
    /// M6 14 T: the same rule on a skill the caller names: the learn plan asks it of the standing skill (<see cref="ScrivenerLearnPlan.Standing"/>), so what is due does not turn on the enchantments on her at the moment of the plan's read; the
    /// read itself still asks ACE's own question of the skill she has then (<see cref="CanRead(PlayerQualities, MagicSchool, uint, out string)"/>).
    /// </summary>
    /// <param name="skill">The trained skill's value.</param>
    /// <param name="school">The spell's school.</param>
    /// <param name="power">The spell's power.</param>
    /// <param name="why">The numbers.</param>
    public static LearnReason CanRead(uint skill, MagicSchool school, uint power, out string why)
    {
        if (power < 50 || power >= 300)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"power {power} needs no skill (ACE: under 50 or from 300)");
            return LearnReason.None;
        }

        var need = power - ScrollSkillMargin;
        why = string.Create(CultureInfo.InvariantCulture, $"{school} skill {skill}, power {power} needs {need}");
        return skill >= need ? LearnReason.None : LearnReason.SkillShort;
    }

    /// <summary>
    /// The learn list's scrolls to buy on this trip (each a one-ware buy at its vendor), every decision logged; the spells to read after the walk are kept. M6 item 1 c (D41, D40): the ground's own <c>learn</c> lines first, then the spell
    /// plan's (<see cref="ScrivenerLearnPlan"/>: the rung's bolt line and the fight's debuff lines, the target level by the plan's chance on the current skill, only the level the book lacks); a target no scrivener of the home town sells goes
    /// by the Town Network (M6 4 t4a): <see cref="TownNetworkTrip.Choose"/> picks the town, and the trip after the home walk (<see cref="TownLearnTrip"/>) hops there, buys, reads and comes home;
    /// no town admitted is a loud stop logged once a session with the towns and the spell.
    /// </summary>
    /// <summary>
    /// <c>m6-learn-plan-once</c> (docs/session.md section 149): whether this visit makes the learn plan, asked of the logistics trip's one plan (<see cref="ResupplyOptions.Trip"/>) and logged. A visit with no trip's plan
    /// (a resupply started alone) plans as it always did.
    /// </summary>
    private bool LearnPlanDue(HuntingGround ground)
    {
        if (_options.Trip is not { } once)
        {
            return true;
        }

        var verdict = once.Ask(ground.Key);
        Log(verdict.Line);
        return verdict.Plan;
    }

    private List<ResupplyBuy> PlanLearns(HuntingGround ground)
    {
        var buys = new List<ResupplyBuy>();
        _toRead.Clear();
        _townLearns.Clear();
        _scrollKits.Clear();
        _kitLearns.Clear();
        _everySpellIds.Clear();
        _everySpellKeep = null;
        _gateLearns.Clear();
        _carryGate.Clear();
        PlanFoci(ground, buys); // M6 7 AU: first in the list, so the plan's order puts it right after what the Burrow's gate names
        foreach (var learn in ground.Learn)
        {
            PlanLearn(ground, learn, buys);
        }

        foreach (var learn in PlanLines(ground))
        {
            if (!ground.Learn.Any(l => l.SpellId == learn.SpellId))
            {
                PlanLearn(ground, learn, buys);
            }
        }

        PlanSchool(ground, buys); // the school order in hand (ResupplyStation.School.cs): before the every-spell step, which then defers to its spells as the trip's own
        PlanEverySpell(ground, buys); // M6 14 (the owner, 2026-11-16): every spell she can cast, beyond the plan, on the trip she makes anyway
        PlanHeldScrolls(ground);
        return buys;
    }

    /// <summary>
    /// M6 7 AU (the owner: acquire the foci of the other schools): a lost starter focus first, then the Foci of Enchantment, then of Artifice, one a trip by name (<see cref="FociPlan.Next"/>: the school trained, not held, sold at home; the Burrow gate does not wait it). Check before: the purse (coin and
    /// note faces, <see cref="FloorPurse"/>) pays the price and the load stays under the burden line with its burden; a short purse or a full load buys nothing, and the school's spells wait: no full-formula component is bought (the owner, 2026-12-10). The buy is
    /// <see cref="BuyLine"/>, which changes a note at the scrivener when the coin is short; its check after is the focus in the pack, logged.
    /// </summary>
    private void PlanFoci(HuntingGround ground, List<ResupplyBuy> buys)
    {
        _restFocus = null;
        var q = S.State.Self.Qualities;
        if (!S.State.Self.Spellbook.IsKnown || !q.IsKnown || !S.State.Policy.StarterFoci)
        {
            return; // the climber's plan only
        }

        var need = FociPlan.Next(ground, ScrivenerCatalog.Default, q, w => GearInventory.CountOf(S.State, [], w), Memory.FociRefused, out var why); // M6 7 AX: a focus is a type-2 entry beside the side packs, which ScrollsHeld does not read
        if (need is null)
        {
            Log(Text($"foci: not due: {why}"));
            return;
        }

        var purse = FloorPurse();
        var load = Fighter.LootContext.Of(S.State);
        var burdenLine = MageLootThresholds.LoadLineOf(ground, trip: true);
        if (load.Capacity > 0 && (long)(load.Burden + need.Focus.Burden) * 100 > (long)load.Capacity * burdenLine)
        {
            Log(Text($"foci: {need.Focus.Name} waits: the load {load.Burden} and the focus' {need.Focus.Burden} are over {burdenLine}% of the capacity {load.Capacity}: the {need.Focus.School} spells wait, no full-formula component is bought"));
            return;
        }

        if (purse < need.Price)
        {
            if (_stockSaleExpected && _options.Kit is null && _options.Stop is null)
            {
                // the focus is a rest buy like the stock lines: the sale's coin pays it after the trip lines and before any keep or scroll (Allot)
                _restFocus = new ResupplyBuy(new StockLine(need.Focus.Wcid, need.Focus.Name, 1, 1, 1), need.Vendor, 0, 1) { Rest = true };
                Log(Text($"foci: {need.Focus.Name} waits for the sales: the purse {purse} does not pay {need.Price}: it is bought at {need.Vendor.Name} after the sales once the coin pays it, after the stock lines' trip lines and before any keep or scroll (TODO(town-visit-rest-buys)); until then the {need.Focus.School} spells wait, no full-formula component is bought"));
                return;
            }

            Log(Text($"foci: {need.Focus.Name} waits: the purse {purse} does not pay {need.Price}: the {need.Focus.School} spells wait, no full-formula component is bought"));
            return;
        }

        buys.Add(new ResupplyBuy(new StockLine(need.Focus.Wcid, need.Focus.Name, 1, 1, 1), need.Vendor, 0, 1));
        Log(Text($"foci: check before: {need.Why}; the purse {purse} pays {need.Price}, the load {load.Burden} + {need.Focus.Burden} is under {burdenLine}% of {load.Capacity}: buy it at {need.Vendor.Name} (0x{need.Vendor.Guid:X8}), a note is changed there when the coin is short"));
    }

    /// <summary>
    /// M6 item 1 e (D4, the VII rule; closes the learn half of <c>TODO(m6-scroll-read)</c>): a scroll the pack holds that <see cref="ScrollKeepRule"/> keeps (looted, so no learn line named it: the plan's next level of the rung's bolt or debuff line that the book lacks and ACE lets the character read, a VII always) is read after the walk like a bought one. Check: the scroll is held and the rule keeps it on the live book and skills; act and after-check:
    /// <see cref="ReadScrolls"/>. A scroll the rule does not keep is logged and left; a spell refused earlier this session is not tried again (no loop).
    /// </summary>
    private void PlanHeldScrolls(HuntingGround ground)
    {
        var q = S.State.Self.Qualities;
        var book = S.State.Self.Spellbook;
        if (!book.IsKnown || ScrivenerLearnPlan.RungOf(LadderLoader.WarMage, ground.Key, S.State) is not { } rung)
        {
            return; // PlanLines logged why
        }

        var lines = ScrollKeepRule.PlanLines(rung, Context.Spells, ScrivenerCatalog.Default, BuffBotCover.For(S.State).Covering); // M6 item 14 S3: a held scroll of a line the buff bot casts is left, by name
        foreach (var guid in PackAndSidePacks())
        {
            if (!S.State.Objects.TryGet(guid, out var scroll) || (scroll.ItemType & WritableType) == 0)
            {
                continue;
            }

            var verdict = LadderLoader.For(S.State).KeepVerdict(scroll, lines, book, q, Context.Spells); // M6 sprint: every unknown scroll she can read (the owner's rule of 2026-11-19)
            var level = verdict.Keep ? verdict.Level : null;
            var reason = verdict.Reason;
            if (level is null && CarriedScrolls.Judge(scroll, book, q, Context.Spells, out var carried, out var carriedWhy) is { } carriedRead)
            {
                if (carriedRead != LearnReason.None)
                {
                    Log(Text($"learn: held scroll {scroll.Name} (0x{scroll.Guid:X8}) is carried unread: {carriedWhy}: kept, read once a raise reaches the threshold"));
                    continue;
                }

                (level, reason) = (new ScrollLevel(0, carried!.Id, carried.Name, carried.Power), $"carried unread and ACE lets her read it now ({carriedWhy})");
            }

            if (level is null)
            {
                Log(Text($"learn: held scroll {scroll.Name} (0x{scroll.Guid:X8}, spell {scroll.Weenie.SpellId?.ToString(CultureInfo.InvariantCulture) ?? "none"}): left in the pack, {verdict.Kind}: {verdict.Reason}"));
                continue;
            }

            if (_toRead.Any(l => l.SpellId == level.SpellId))
            {
                continue; // the plan or the list named it already: one read
            }

            if (Memory.LearnRefused.TryGetValue(level.SpellId, out var before))
            {
                Log(Text($"learn: held scroll {scroll.Name} (0x{scroll.Guid:X8}): {level.Name} ({level.SpellId}) was refused earlier this session ({Token(before)}): not tried again"));
                continue;
            }

            _toRead.Add(new LearnLine(level.SpellId, level.Name, scroll.Weenie.WeenieClassId, 0));
            Log(Text($"learn: held scroll {scroll.Name} (0x{scroll.Guid:X8}, weenie {scroll.Weenie.WeenieClassId}): {reason}; no buy, read after the walk"));
        }
    }

    /// <summary>
    /// M6 1 fix (1-R2): the guids of the main pack's ordinary items, then those in every side pack (a kept scroll can be parked in a review pack by item 2's layout, and ACE reads a scroll from any pack). The main pack comes first, so
    /// a read finds the main pack's copy first.
    /// </summary>
    private IEnumerable<uint> PackAndSidePacks()
    {
        var inventory = S.State.Self.Inventory;
        foreach (var entry in inventory.Pack)
        {
            if (entry.ContainerType == 0)
            {
                yield return entry.Guid;
            }
        }

        foreach (var side in inventory.SidePacks)
        {
            foreach (var entry in inventory.ItemsIn(side.Guid))
            {
                if (entry.ContainerType == 0)
                {
                    yield return entry.Guid;
                }
            }
        }
    }

    /// <summary>The guids of the scrolls of weenie class <paramref name="wcid"/> the character holds in the main pack or any side pack (M6 1 fix, 1-R2).</summary>
    private List<uint> ScrollsHeld(uint wcid)
    {
        var list = new List<uint>();
        foreach (var guid in PackAndSidePacks())
        {
            if (S.State.Objects.TryGet(guid, out var o) && o.Weenie.WeenieClassId == wcid)
            {
                list.Add(guid);
            }
        }

        return list;
    }

    /// <summary>One learn line: the before-check, a scroll held already (read, not bought), else the buy at its vendor.</summary>
    /// <param name="ground">The trip's ground.</param>
    /// <param name="learn">The line.</param>
    /// <param name="buys">The trip's buys.</param>
    /// <param name="kit">M6 14 (the every-spell rule): false for a line no pass or fight casts (the rest of the shop): no components kit is planned beside it (two passes of each of a hundred such spells would buy scarabs no cast burns); the line is named.</param>
    private void PlanLearn(HuntingGround ground, LearnLine learn, List<ResupplyBuy> buys, bool kit = true)
    {
        var reason = LearnBefore(learn, out var why);
        var carry = reason == LearnReason.SkillShort && _carryGate.Contains(learn.SpellId); // a trained school's scroll the skill cannot read yet; an untrained school's is never carried (the owner, 2026-12-12)
        if (reason != LearnReason.None && !carry)
        {
            Log(Text($"learn: {learn.Name} ({learn.SpellId}): {Token(reason)}: {why}"));
            return;
        }

        if (!carry)
        {
            _toRead.Add(learn);
        }

        var held = ScrollsHeld(learn.ScrollWcid).Count;
        if (held > 0)
        {
            Log(Text($"learn: {learn.Name} ({learn.SpellId}): not in the spellbook, {why}; a scroll (weenie {learn.ScrollWcid}) is in the pack already: no buy, {(carry ? "carried unread" : "read after the walk")}"));
            return;
        }

        var vendor = ground.VendorOf(learn.VendorWcid);
        var ware = vendor?.Sells.FirstOrDefault(w => w.Wcid == learn.ScrollWcid);
        if (vendor is null || ware is null)
        {
            _toRead.Remove(learn);
            Log(Text($"learn: {learn.Name} ({learn.SpellId}): TODO(m5-learn-vendor): no vendor of weenie {learn.VendorWcid} in {ground.Home.Town} (the profile's or the scrivener catalog's) lists the scroll {learn.ScrollWcid}; nothing is bought"));
            return;
        }

        ScrollSupplyPlan? supply = null;
        if (kit)
        {
            Supply(ground, learn, buys, out supply); // the owner's rule of 2026-11-09 (D116): the check never stops the buy
        }
        else
        {
            Log(Text($"learn: {learn.Name} ({learn.SpellId}): no components kit beside it (the every-spell rule's rest: no pass or fight casts it; its components are the stock's when a rule does)"));
        }

        buys.Add(new ResupplyBuy(new StockLine(ware.Wcid, ware.Name, 1, 1, 1), vendor, 0, 1) { Components = supply?.Components, WholePurse = _gateLearns.Contains(learn.SpellId) || _schoolIds.Contains(learn.SpellId) }); // M6 sprint (m6-gate-learn-floor): a gate's scroll from the whole purse; so is a school order's (the order's price was checked against the purse)
        var walk = ScrivenerCatalog.Default.ScrivenerOf(vendor.Wcid)?.Places.FirstOrDefault(p => p.Guid == vendor.Guid) is { CellFromPoint: true } place
            ? Text($"; his row's cell 0x{place.RowCell:X8} has the low word 0, so the walk goes to the outdoor cell 0x{place.Cell:X8} under his point and reads him live by guid before the last metres")
            : string.Empty;
        Log(Text($"learn: {learn.Name} ({learn.SpellId}): not in the spellbook, {why}: buy its scroll (weenie {ware.Wcid}, {ware.Price} pyreals) at {vendor.Name} (0x{vendor.Guid:X8}) on the walk, {(carry ? "carry it unread" : "read it after")}{walk}"));
    }

    /// <summary>The spell plan's lines for this trip (<see cref="ScrivenerLearnPlan"/>), each decision logged; an off-home stop logged once a session (<see cref="OffHomeLogged"/>).</summary>
    private List<LearnLine> PlanLines(HuntingGround ground)
    {
        var lines = new List<LearnLine>();
        var q = S.State.Self.Qualities;
        var ladder = LadderLoader.WarMage;
        if (ScrivenerLearnPlan.RungOf(ladder, ground.Key, S.State) is not { } rung)
        {
            Log(Text($"learn: plan: no rung of the ladder '{ladder.Key}' names the ground {ground.Key}, and the ladder does not build this character: the ground's own list only"));
            return lines;
        }

        if (!S.State.Self.Spellbook.IsKnown)
        {
            Log("learn: plan: the spellbook is not read yet (no PlayerDescription): nothing is planned on an assumption");
            return lines;
        }

        var logged = OffHomeLogged.GetOrCreateValue(Memory);
        if (ScrivenerLearnPlan.IncomingElements(ground).Count == 0)
        {
            Log(Text($"learn: plan: rung {rung.Key}: TODO(m6-outskirts-damage-types): no target of {ground.Key} names its damage types: Armor Self only, no protection line"));
        }

        foreach (var element in ScrivenerLearnPlan.UncoveredElements(ground, ScrivenerCatalog.Default))
        {
            Log(Text($"learn: plan: rung {rung.Key}: the targets of {ground.Key} deal {element} damage and the scrivener catalog holds no protection line of it: none is learned for it"));
        }

        var cover = BuffBotCover.For(S.State);
        var covered = 0;
        var casters = CasterGain.Of(S.State, rung.Element is { } rungElement && SelfEquipJudge.ElementBits.TryGetValue(rungElement, out var bits) ? bits : 0); // M6 14 (m6-caster): the caster auras pay only on a caster she holds
        _planNeeds = [.. ladder.LearnNeeds(ground, rung, q, S.State.Self.Spellbook, ScrivenerCatalog.Default, cover.Covering, Context.Facts.LearnTravelLines, casters)]; // M6 14: the every-spell step defers to these
        var gateFloor = GateLevels(ground, rung, q.Level); // M6 sprint (m6-gate-learn-floor): the gates' plan levels, or their own when only those are paid
        foreach (var need in _planNeeds.Select(n => gateFloor && n is { Kind: LearnNeedKind.Due, Gate: not null, GateSpell: { } g } ? n with { Target = g.Level, Spell = g } : n))
        {
            if (need.Kind == LearnNeedKind.BotCovers)
            {
                // M6 item 14 S3: a line the buff bot casts calls no trip of the plan: named once a session (and again when the cover comes back on), then counted; M6 14 own buffs: the every-spell step buys her own level of it
                covered++;
                if (cover.FirstNote(need.Line.Name))
                {
                    Log(Text($"learn: plan: rung {rung.Key} level {q.Level}: {LearnNeedToken(need.Kind)}: {need.Why}"));
                }

                continue;
            }

            var name = need.Spell is { } sp ? Text($"{sp.Name} ({sp.SpellId})") : need.Line.Name;
            if (need.Kind == LearnNeedKind.Due && need.Spell is { } spell && spell.Sellers.FirstOrDefault(s => ground.VendorOf(s.VendorWcid) is not null) is { } seller)
            {
                Log(Text($"learn: plan: rung {rung.Key} level {q.Level}: {name}: due: {need.Why}{ScrivenerLearnPlan.GateNote(need)} (create-list row {seller.CreateListId} of {seller.VendorWcid})"));
                lines.Add(new LearnLine(spell.SpellId, spell.Name, spell.ScrollWcid, seller.VendorWcid));
                if (need.Gate is not null)
                {
                    _gateLearns.Add(spell.SpellId); // M6 sprint (m6-gate-learn-floor): the buy list pays it from the whole purse
                }
            }
            else if (need.Kind == LearnNeedKind.OffHome && need.Spell is { } far)
            {
                PlanTownLearn(ground, rung, q.Level, need, far, name, logged);
            }
            else
            {
                Log(Text($"learn: plan: rung {rung.Key} level {q.Level}: {name}: {LearnNeedToken(need.Kind)}: {need.Why}"));
            }
        }

        PlanGateScrolls(ground, ladder, q, lines);
        if (covered > 0)
        {
            Log(Text($"learn: plan: rung {rung.Key} level {q.Level}: {covered} line(s) are the buff bot's ({cover.Why}): the plan calls no trip for them; the every-spell step buys her own level of each ({EverySpellPlan.CoveredNote}); each was named once"));
        }

        // M6 sprint (m6-gate-learn-floor): the gates' scrolls are bought first, so the whole purse they are paid from is theirs before the plan's other scrolls take the trip's share
        return [.. lines.Where(l => _gateLearns.Contains(l.SpellId)), .. lines.Where(l => !_gateLearns.Contains(l.SpellId) && !_carryGate.Contains(l.SpellId)), .. lines.Where(l => _carryGate.Contains(l.SpellId))];
    }

    /// <summary>
    /// The town visit buys every scroll a gate due at her level wants outside active bot coverage and her book lacks (<see cref="ScrivenerLearnPlan.GateWant"/>), readable now or not (docs/autopilot-rules.md, "Scrolls she carries"): a line the plan has no need
    /// for at the gate's level, or whose scroll ACE will not let her read yet (<see cref="CanRead(PlayerQualities, MagicSchool, uint, out string)"/>), is added here from the whole purse. A readable one is read after the walk; an unreadable
    /// one is carried unread (<see cref="_carryGate"/>), read once a raise reaches the threshold. One sold only off home is named and left to the Town Network.
    /// </summary>
    private void PlanGateScrolls(HuntingGround ground, Ladder ladder, PlayerQualities q, List<LearnLine> lines)
    {
        var catalog = ScrivenerCatalog.Default;
        var cover = BuffBotCover.For(S.State).Covering;
        foreach (var line in catalog.Lines)
        {
            // Keep the gate supplement consistent with both the cash quote and the
            // main spell plan. Solo visits still buy these protections.
            if (cover is not null && BuffBotCover.Covers(cover, line.Name))
            {
                continue;
            }

            if (ScrivenerLearnPlan.GateWant(ladder, q.Level, catalog, line, S.State.Self.Spellbook) is not { } want || catalog.LineSpells(line.Name).FirstOrDefault(sp => sp.Level == want.Level) is not { } spell)
            {
                continue;
            }

            if (lines.Any(l => catalog.LineSpells(line.Name).Any(sp => sp.SpellId == l.SpellId && sp.Level >= want.Level)))
            {
                continue; // the plan buys this line at or over the gate's level already
            }

            if (spell.Sellers.FirstOrDefault(sl => ground.VendorOf(sl.VendorWcid) is not null) is not { } seller)
            {
                Log(Text($"learn: plan: the {want.Gate} gate wants {spell.Name} ({spell.SpellId}) and no scrivener of {ground.Home.Town} sells it: left to the Town Network trip"));
                continue;
            }

            if (!FociPlan.Trained(line.School, q))
            {
                Log(Text($"learn: plan: the {want.Gate} gate wants {spell.Name} ({spell.SpellId}), not in her book: {line.School} is not trained, so no scroll is bought; the gate waits for the school's training (the owner, 2026-12-12)"));
                continue;
            }

            var read = CanRead(q, line.School, spell.Power, out var why);
            Log(Text($"learn: plan: the {want.Gate} gate wants {spell.Name} ({spell.SpellId}), not in her book: bought at {ground.Home.Town}, {(read == LearnReason.None ? "readable now: from the whole purse, read after the walk" : $"not readable yet ({why}): after the plan's scrolls, from what the budget leaves, carried unread, read once a raise reaches the threshold")} (create-list row {seller.CreateListId} of {seller.VendorWcid})"));
            lines.Add(new LearnLine(spell.SpellId, spell.Name, spell.ScrollWcid, seller.VendorWcid));
            if (read == LearnReason.None)
            {
                _gateLearns.Add(spell.SpellId);
            }
            else
            {
                _carryGate.Add(spell.SpellId); // bought after the plan's scrolls, from what the budget leaves: nothing she can read yet comes before the lines she casts with
            }
        }
    }

    /// <summary>
    /// M6 sprint (<c>m6-gate-learn-floor</c>, docs/session.md section 194): check before: true when the trip buys the gates' own levels (<see cref="LearnNeed.GateSpell"/>) in the plan's place: the whole purse
    /// (<see cref="FloorPurse"/>) pays the gates' scrolls at their own levels and not at the plan's (as <see cref="LogisticsCounters.LearnDue"/> chose when it called the trip). Logged with the numbers when there are gate scrolls.
    /// </summary>
    private bool GateLevels(HuntingGround ground, LadderRung rung, int level)
    {
        var gates = _planNeeds.Where(n => n is { Kind: LearnNeedKind.Due, Gate: not null, Spell: not null }).ToList();
        if (gates.Count == 0)
        {
            return false;
        }

        var purse = FloorPurse();
        var plan = gates.Sum(n => (long)(ground.PriceOf(n.Spell!.ScrollWcid) ?? 0));
        var floor = gates.Sum(n => (long)(ground.PriceOf((n.GateSpell ?? n.Spell!).ScrollWcid) ?? 0));
        var own = plan > purse && floor <= purse && gates.Any(n => n.GateSpell is not null);
        Log(Text($"learn: plan: rung {rung.Key} level {level}: the gates' scrolls ({string.Join(", ", gates.Select(n => n.Spell!.Name + " for the " + n.Gate + " gate"))}): the plan's levels cost {plan}, the gates' own {floor}, the whole purse {purse}: {(own ? "the gates' own levels are bought" : plan <= purse ? "the plan's levels are bought" : "the purse pays neither; each waits for its own price")}, first and from the whole purse (m6-gate-learn-floor)"));
        return own;
    }

    /// <summary>
    /// M6 7 X: a scroll the trip's budget cannot pay (<see cref="ResupplyPlanner.BuyList(HuntingGround, LogisticsCounters, long, IReadOnlyList{ResupplyBuy}, List{ResupplyBuy}, IReadOnlyList{ResupplyBuy}, uint?, ScarabStock?)"/>) waits: it is not read, and its learn trigger is held until the
    /// coin pays it within the budget or the level rises, so the counters do not call the same trip again at once (a trip that bought another scroll holds nothing by itself, M6 1 d). Logged with the numbers.
    /// </summary>
    private void WaitLearn(HuntingGround ground, ResupplyBuy scroll, LogisticsCounters counters)
    {
        var learn = _toRead.FirstOrDefault(l => l.ScrollWcid == scroll.Line.Wcid);
        if (learn is null)
        {
            return;
        }

        _toRead.Remove(learn);
        var price = scroll.Vendor.Sells.FirstOrDefault(w => w.Wcid == scroll.Line.Wcid)?.Price ?? 0;
        if (_everySpellIds.Remove(learn.SpellId))
        {
            // M6 14 (the every-spell rule): its scroll calls no trip and holds no coin back from the leather set; the next trip's plan asks again
            Log(Text($"every_spell: {learn.Name} ({learn.SpellId}): waits: its scroll costs {price} and this trip's budget ({ground.Supplies.Purse.TripSpendPercent}% of the purse {FloorPurse()}, after the stock and the scrolls before it) cannot pay it; the next trip's plan asks again"));
            return;
        }

        if (_schoolIds.Remove(learn.SpellId))
        {
            // the school order: its scroll is paid from the whole purse, so this is what the stock lines' stop lines left of it; the order's own check after names what is not learned
            Log(Text($"school_learn: {learn.Name} ({learn.SpellId}): waits: its scroll costs {price} and the purse {FloorPurse()} after the stock lines' stop lines cannot pay it; the order's check after names it"));
            return;
        }

        _waitingScrollCoin += price; // M6 item 14: a scroll put off comes before the leather set (LeatherSwap)
        var percent = ground.Supplies.Purse.TripSpendPercent;
        var q = S.State.Self.Qualities;
        var pay = (int)Math.Min(int.MaxValue - 1, PurseView.CounterCanPayUnreadAsZero(S.State, TownTripPurse.ScrivenersTakeNotes)); // M6 16 E5a2: what the scrivener's counter can pay with (the coin and the faces of the notes held): the hold is released on it, as the counters read it
        var coin = Math.Max((int)Math.Ceiling(price * 100.0 / percent), pay + 1); // more than this trip's purse: the same purse would only release it for the same trip
        var held = counters.HoldLearn(learn.SpellId, coin, q.Level);
        Log(Text($"learn: {learn.Name} ({learn.SpellId}): waits: its scroll costs {price} and this trip's budget ({percent}% of the purse {FloorPurse()}, after the stop lines and the scrolls before it) cannot pay it; {(held ? $"its trigger is held until the coin reaches {coin} or the level passes {q.Level}" : "its trigger was held already")}"));
        if (held && pay != PurseView.CoinUnreadAsZero(S.State))
        {
            Log(Text($"learn: {learn.Name} ({learn.SpellId}): the trade notes held ({pay - PurseView.CoinUnreadAsZero(S.State)}) count with the coin toward the {coin}: the hold is released by what the scrivener's counter can pay with, {pay} now"));
        }
    }

    /// <summary>
    /// M6 4 t4a (D40): one line sold only off home. Before: the book is read and lacks the spell, no refusal this session, ACE lets the character read it (<see cref="LearnBefore"/>); a scroll already held is read at home (no trip). Then the
    /// town by <see cref="TownNetworkTrip.Choose"/> among the catalog's places of the spell's sellers (the choice and every refusal on one line); none admitted is the loud stop, logged once a session.
    /// </summary>
    private void PlanTownLearn(HuntingGround ground, LadderRung rung, int level, LearnNeed need, ScrivenerSpell far, string name, HashSet<uint> logged)
    {
        var catalog = ScrivenerCatalog.Default;
        var learn = new LearnLine(far.SpellId, far.Name, far.ScrollWcid, far.Sellers.FirstOrDefault()?.VendorWcid ?? 0);
        var reason = LearnBefore(learn, out var why);
        if (reason != LearnReason.None)
        {
            Log(Text($"learn: plan: rung {rung.Key} level {level}: {name}: off-home: {Token(reason)}: {why}"));
            return;
        }

        if (ScrollsHeld(far.ScrollWcid).Count > 0)
        {
            _toRead.Add(learn);
            Log(Text($"learn: plan: rung {rung.Key} level {level}: {name}: off-home ({need.Why}); a scroll (weenie {far.ScrollWcid}) is in the pack already: no trip, read after the walk"));
            return;
        }

        var candidates = TownScrollChoice.Candidates(catalog, far.Sellers.Select(s => s.VendorWcid)); // the towns as the plan names them (ScrivenerCatalog.TownsSelling)
        var choice = TownNetworkTrip.Choose(candidates, TownNetworkTrip.InputOf(S.State, Context.Routes, ground.Home.LifestoneCell, RecallRead().Castable, fromBody: false), Context.Routes, LeverDoors.Default);
        if (choice.Chosen is not { } plan)
        {
            if (logged.Add(far.SpellId))
            {
                Log(Text($"learn: plan: {choice.Stop}: {name} is sold only at {string.Join(", ", need.Towns)}, not at the home {ground.Home.Town}, and no trip by the Town Network is admitted: {choice.Why}; the learn stops here and the fight casts what the book holds ({need.Why}); logged once a session"));
            }

            return;
        }

        var price = catalog.ScrivenerOf(plan.Candidate.Wcid)!.PriceOf(far.ScrollValue);
        learn = learn with { VendorWcid = plan.Candidate.Wcid };
        _toRead.Add(learn);
        _townLearns.Add((learn, plan, price));
        Log(Text($"learn: plan: rung {rung.Key} level {level}: {name}: off-home ({need.Why}): by the Town Network to {plan.Candidate.Town} (travel={TownNetworkTrip.TravelWord}), {price} pyreals at {plan.Candidate.Name} (0x{plan.Candidate.Vendor.Guid:X8}); {choice.Why}"));
    }

    /// <summary>
    /// M6, the recall's components: whether Lifestone Recall can be the trip's way home now (<see cref="RecallReadiness"/>). A journey whose facts hold no formula account (no autopilot set it) takes this station's
    /// (<see cref="ResupplyOptions.AccountName"/>, the same login name), so the rung change the way home starts (<see cref="RungChangeStation"/>, which reads the facts) judges the pack on the same formula and never plans the recall this read refused.
    /// </summary>
    private RecallReadiness.Read RecallRead()
    {
        Context.Facts.FormulaAccount ??= _options.AccountName;
        return RecallReadiness.Of(S.State, Context.Facts, Context.Spells);
    }

    /// <summary>
    /// M6 4 t4a (D40, D43): the trip by the Town Network for the lines sold only off home, after the home walk and its reads. One town a trip (the first town of the plan's order that the purse and the pack admit, M6 item 14; a line of another town
    /// waits for the next trip, logged). Check, act, check (M5 D141) at each step, a failure named and remembered for the session (<see cref="LearnReason.TownTrip"/>, no loop):
    /// <list type="number">
    /// <item>before: the purse covers the scrolls at the catalog's price and the pack has the room (M6 item 14, m6-purse: <see cref="TownTripPurse"/>: the coin and the faces of the trade notes a buy would change at the scrivener's counter; the
    /// scrolls the purse pays, cheapest first, the rest waiting by name; a town the purse pays nothing of is passed for the plan's next town; a full pack is named before the trip leaves); the body stands in the first portal's place (else the
    /// walk to the home lifestone's point, the travel file's start, and the check again);</item>
    /// <item>the hops (<see cref="PortalHopLeg"/>: walk to the front, Use, arrive in the portal's destination landblock), each its own line;</item>
    /// <item>at each scrivener: met in reach (the resupply's walk: the goal-tile horizon since M6 4 W1, the NPC bodies since W2), his shop open, the scroll bought (<see cref="BuyLine"/>: the scroll counts in <c>scrolls_bought=</c>);</item>
    /// <item>the reads (<see cref="ReadOne"/>: <c>learned=</c>), then home: Lifestone Recall when the book holds it (the journey's travel seam, <see cref="TravelPurpose.Home"/>), else the rung change's <c>direction=home</c> by portals; after: present in
    /// the home's landblock (the recall) or the travel file's start (the portals), off the lifestone.</item>
    /// </list>
    /// One line: <c>learn_trip: town= vendors= spells= hops= travel=town-network bought= learned= home= ok= reason=</c>.
    /// </summary>
    private IEnumerable<ActionHandle?> TownLearnTrip(HuntingGround ground)
    {
        if (_townLearns.Count == 0)
        {
            yield break;
        }

        if (Context.Facts.CoinToNotes)
        {
            // M6 item 14 (the den run's trip, the owner's order of 2026-11-13): no town trip for scrolls: the coin goes into notes for the run, and a scroll bought now would change a note back into loose coin
            Log(Text($"learn: town trip: none on this trip (the order turns the coin into notes: m6-coin-to-notes): {string.Join(", ", _townLearns.Select(t => t.Learn.Name))} wait for the next ordinary trip (nothing is remembered as refused)"));
            yield break;
        }

        // M6 item 14 (m6-purse): the check before, a town at a time in the plan's order: the purse is the coin and the trade notes a buy changes at the counter, and the pack must take the scroll and the note's payout (TownTripPurse).
        // One town a trip; a town the purse or the pack refuses is named with its own learn_trip line and the plan's next town is tried, so a dear town first does not starve a cheap one.
        var coins = Coins();
        var notes = HeldNotes(ground).Select(h => new TownTripPurse.Note(h.Note.Name, h.Note.Value, S.State.Objects.TryGet(h.Guid, out var stack) ? GearInventory.StackOf(S.State, stack) : 1)).ToList();
        var freeMain = PackView.MainPackFree(S.State);
        var freeAll = freeMain + PackLayout.SidePacks(S.State).Sum(p => Math.Max(0, p.Capacity - p.Count));
        List<(LearnLine Learn, TownTripPlan Plan, int Price)>? chosen = null;
        TownTripPlan? chosenPlan = null;
        var towns = _townLearns.GroupBy(t => t.Plan.Candidate.Town).Select(g => g.ToList()).ToList();
        for (var n = 0; n < towns.Count; n++)
        {
            var lines = towns[n];
            var first = lines[0].Plan;
            var to = first.Candidate.Town;
            if (chosen is not null)
            {
                foreach (var later in lines)
                {
                    Log(Text($"learn: town trip: {later.Learn.Name} ({later.Learn.SpellId}) is bought in {to}: it waits for the next trip (one town a trip)"));
                }

                continue;
            }

            var verdict = TownTripPurse.Judge(coins, notes, TownTripPurse.ScrivenersTakeNotes, freeMain, freeAll, [.. lines.Select(t => new TownTripPurse.Line(t.Learn.Name, t.Price))]);
            Log(Text($"learn: town trip: check before: to {to} for {string.Join(", ", lines.Select(t => t.Learn.Name))} at {string.Join(", ", lines.Select(t => t.Plan.Candidate.Name).Distinct())}; hops {first.HopKeys}; home by {first.Home}; {verdict.Why}"));
            foreach (var i in verdict.Goes ? verdict.Waits : Enumerable.Range(0, lines.Count))
            {
                LearnRefusals.Add(Text($"{lines[i].Learn.SpellId}:{(verdict.Goes ? "purse-short" : verdict.Reason)}"));
            }

            if (verdict.Goes)
            {
                foreach (var i in verdict.Waits)
                {
                    Log(Text($"learn: town trip: {lines[i].Learn.Name} ({lines[i].Learn.SpellId}) waits: the purse pays {verdict.Pays} of {to}'s {verdict.Cost} and its scroll costs {lines[i].Price}; the next trip the purse pays buys it (nothing is remembered as refused)"));
                }

                chosen = [.. verdict.Buys.Select(i => lines[i])];
                chosenPlan = chosen[0].Plan; // the town's hops and way home are one for all its scriveners (TownNetworkTrip.Choose plans by the place)
                continue;
            }

            Log(Text($"learn_trip: town={BuyTripRule.Word(to)} vendors={string.Join('+', lines.Select(t => t.Plan.Candidate.Wcid).Distinct())} spells={string.Join('+', lines.Select(t => t.Learn.SpellId.ToString(CultureInfo.InvariantCulture)))} hops={first.HopKeys} travel={TownNetworkTrip.TravelWord} bought=0 learned=0 home={first.Home} ok=no reason={verdict.Reason}"));
            Log(Text($"learn: town trip: recovery: no trip to {to} ({verdict.Reason}); {(n + 1 < towns.Count ? "the plan's next town is tried" : "the plan names no other town, she fights on with what the book holds")}, and the next trip checks {to} again"));
        }

        if (chosen is not { } trip || chosenPlan is not { } plan)
        {
            yield break;
        }

        if (Context.Facts.VisitScrolls && trip.Count == _townLearns.Count)
        {
            AddVisitScrolls(ground, trip, coins, notes, freeMain, freeAll);
        }

        var town = plan.Candidate.Town;
        if (_options.Trip?.TownAgain(town) is { } again)
        {
            Log(again);
        }

        var boughtBefore = ScrollsBought;
        var learnedBefore = Learned;
        var reason = "none";
        var ok = false;
        var spells = string.Join('+', trip.Select(t => t.Learn.SpellId.ToString(CultureInfo.InvariantCulture)));
        Stage = "town-trip:" + town;
        try
        {
            if (plan.Hops.Count > 0 && plan.Hops[0].FromLandblocks.Count > 0 && (S.State.Self.Position is not { } at || !plan.Hops[0].FromLandblocks.Contains((ushort)(at.CellId >> 16))))
            {
                Log(Text($"walking: purpose=town-trip (to {ground.Home.Town}'s lifestone point, in the place of {plan.Hops[0].Name}, the first portal of the trip to {town})"));
                foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone-point", ground.Home.LifestoneCell, ground.Home.LifestonePoint), TravelPurpose.Bind), "the trip's start", optional: true)) { yield return h; }

                if (LastTravelFailure is { } walk || S.State.Self.Position is not { } there || !plan.Hops[0].FromLandblocks.Contains((ushort)(there.CellId >> 16)))
                {
                    reason = "start";
                    TownTripRefused(trip, Text($"the walk to the trip's start ended at {Where()}, not in {plan.Hops[0].Name}'s place: {LastTravelFailure ?? "the check after"}"));
                    yield break;
                }
            }

            for (var n = 0; n < plan.Hops.Count; n++)
            {
                var portal = plan.Hops[n];
                var hop = new PortalHopLeg(Context, portal, Text($"the learn trip to {town}, hop {n + 1} of {plan.Hops.Count}"));
                while (hop.Step(S, S.Clock.Now) == ScenarioStatus.Running)
                {
                    yield return null;
                }

                var seen = hop.Outcome;
                Log(Text($"learn_trip_hop: n={n + 1} edge={portal.Key} to={RungRoute.Hex(S.State.Self.Position?.CellId >> 16 ?? 0)} walk_m={seen.WalkMetres:0} taken={(seen.Taken ? "yes" : "no")} recoveries={seen.Recoveries} ok={(hop.Failure is null ? "yes" : "no")}"));
                if (hop.Failure is not null)
                {
                    reason = "hop:" + (hop.FailureName ?? portal.Key);
                    TownTripRefused(trip, Text($"the hop {portal.Key} failed: {hop.Failure}"));
                    foreach (var h in TownTripHome(ground, plan)) { yield return h; }

                    yield break;
                }
            }

            Log(Text($"learn: town trip: check after the hops: in {town} ({Where()}), the drop 0x{plan.DropCell:X8}"));
            var notesBefore = NotesSold;
            foreach (var vendorGuid in trip.Select(t => t.Plan.Candidate.Vendor.Guid).Distinct())
            {
                var lines = trip.Where(t => t.Plan.Candidate.Vendor.Guid == vendorGuid).ToList();
                var c = lines[0].Plan.Candidate;
                var vendor = ScrivenerCatalog.Default.VendorsIn(town).FirstOrDefault(v => v.Guid == vendorGuid)
                    ?? new GroundVendor(c.Name, c.Wcid, c.Vendor.Guid, c.Vendor.Cell, c.Vendor.Point, c.Vendor.StopCell ?? c.Vendor.Cell, c.Vendor.StopPoint, 0, []);
                Stage = "town-trip:vendor:" + vendor.Name;
                Log(Text($"walking: purpose=vendor:{vendor.Name} (the learn trip in {town}: {string.Join(", ", lines.Select(l => l.Learn.Name))})"));
                uint guid = 0;
                foreach (var h in Meet(vendor, g => guid = g)) { yield return h; }

                if (guid == 0)
                {
                    reason = "vendor-unreached";
                    var noStop = vendor.StopCell == vendor.Cell && vendor.StopPoint is null ? "; his catalog place has no stop before his counter (TODO(m6-town-scrivener-stops))" : string.Empty;
                    TownTripRefused(lines, Text($"{vendor.Name} 0x{vendor.Guid:X8} was not met in reach: {_unreachable ?? "not seen within " + NpcSeconds.ToString("0", CultureInfo.InvariantCulture) + " s"}{noStop}"));
                    continue;
                }

                var open = new VendorOpenResult();
                foreach (var h in VendorCounter.Open(S, guid, open)) { yield return h; }

                if (!open.Opened)
                {
                    reason = "vendor-closed";
                    TownTripRefused(lines, Text($"{vendor.Name}'s shop did not open: {open.Answer}"));
                    continue;
                }

                Vendors++;
                foreach (var line in lines)
                {
                    var ware = new StockLine(line.Learn.ScrollWcid, line.Learn.Name, 1, 1, 1);
                    foreach (var h in BuyLine(ground, vendor, guid, new ResupplyBuy(ware, vendor, 0, 1))) { yield return h; }
                }
            }

            // M6 item 14 (m6-purse): the check after the buys: the scrolls held against the scrolls planned, the coin and the notes changed; a scroll not bought was named by its buy (the purse, the pack or ACE's answer) and its read says the next trip tries again
            Log(Text($"learn: town trip: check after the buys: {ScrollsBought - boughtBefore} of {trip.Count} scroll(s) bought in {town}, {NotesSold - notesBefore} note(s) changed at the counter, the coin {coins} -> {Coins()}"));
            foreach (var t in trip)
            {
                if (!Memory.LearnRefused.ContainsKey(t.Learn.SpellId))
                {
                    foreach (var h in ReadOne(t.Learn)) { yield return h; }
                }
            }

            var before = reason;
            reason = "home";
            foreach (var h in TownTripHome(ground, plan)) { yield return h; }

            ok = true;
            reason = before == "none" ? (Learned - learnedBefore == trip.Count ? "learned" : "partial") : before;
        }
        finally
        {
            Log(Text($"learn_trip: town={BuyTripRule.Word(town)} vendors={string.Join('+', trip.Select(t => t.Plan.Candidate.Wcid).Distinct())} spells={spells} hops={plan.HopKeys} travel={TownNetworkTrip.TravelWord} bought={ScrollsBought - boughtBefore} learned={Learned - learnedBefore} home={plan.Home} ok={(ok ? "yes" : "no")} reason={reason}"));
        }
    }

    /// <summary>The trip's lines refused by name and remembered for the session (no loop).</summary>
    private void TownTripRefused(IEnumerable<(LearnLine Learn, TownTripPlan Plan, int Price)> lines, string why)
    {
        foreach (var t in lines)
        {
            RefuseLearn(t.Learn, LearnReason.TownTrip, Text($"the trip to {t.Plan.Candidate.Town}: {why}"));
        }
    }

    /// <summary>
    /// The trip's way home: Lifestone Recall when it can be cast (<see cref="RecallRead"/>: in the book, not refused this run, the pack not short for one cast; the travel seam's <see cref="TravelPurpose.Home"/>), else the rung change's
    /// <c>direction=home</c> by portals (the travel file's ways home); a recall ACE refuses for a component the check could not judge is recovered once by the portals. After: present in the home's landblock (or the travel file's start),
    /// then off the lifestone. Any other failure fails the run by name (the character is away from home).
    /// </summary>
    private IEnumerable<ActionHandle?> TownTripHome(HuntingGround ground, TownTripPlan plan)
    {
        Stage = "town-trip:home";
        // M6, the recall's components (live 2026-11-18 20:29:54 UTC: the scroll read on this trip, the cast refused 0x0400 in Dryreach and the station failed): check before the act: the book, the run's refusal and the pack's components.
        var read = RecallRead();
        var recall = read.Castable;
        Log(Text($"learn: town trip: the way home: check before: {read.Fields} -> way={(recall ? "recall" : "portals")}{(read.WhyNot is { } whyNot ? " (" + whyNot + ")" : string.Empty)}"));
        var homeLandblock = ground.Home.LifestoneCell >> 16;
        if (recall)
        {
            Log(Text($"walking: purpose=home (the learn trip to {plan.Candidate.Town}: Lifestone Recall to {ground.Home.Town})"));
            foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone", ground.Home.LifestoneCell, ground.Home.LifestonePoint), TravelPurpose.Home), "home", optional: true)) { yield return h; }

            if (LastTravelFailure is { } failed)
            {
                read = RecallRead();
                if (read.Castable)
                {
                    Fail(Text($"learn: town trip: the way home from {plan.Candidate.Town} by Lifestone Recall: {failed}"));
                    throw new InvalidOperationException(Failure);
                }

                // The named recovery: ACE refused the cast for a component the check could not judge, or because no lifestone is tied (the travel seam set the fact: recall-unavailable:components, or the tie known false, 0x049E); the way
                // home is the portals, as for a book without the spell.
                Log(Text($"learn: town trip: recovery: Lifestone Recall was refused {(read.Untied ? "with no lifestone tied" : "for a component")} ({failed}): the way home by portals instead"));
                recall = false;
            }
        }

        if (!recall)
        {
            homeLandblock = Context.Routes.StartLifestone.Cell >> 16;
            Log(Text($"walking: purpose=home (the learn trip to {plan.Candidate.Town}: {(read.Known ? read.WhyNot ?? "Lifestone Recall was refused" : "the book lacks Lifestone Recall")}; the rung change direction=home by portals to {Context.Routes.StartPlace})"));
            var run = new RungChangeStation(RungDirection.Home).Start(Context);
            while (run.Step(S, S.Clock.Now) == ScenarioStatus.Running)
            {
                yield return null;
            }

            Log(Text($"learn: town trip: the way home by portals: {run.VerdictFields()}"));
            if (!run.Ok)
            {
                Fail(Text($"learn: town trip: the way home from {plan.Candidate.Town} by portals failed: {run.VerdictFields()}"));
                throw new InvalidOperationException(Failure);
            }
        }

        if (S.State.Self.Position is not { } home || home.CellId >> 16 != homeLandblock)
        {
            Fail(Text($"learn: town trip: after the way home the player stands at {Where()}, not in the home landblock 0x{homeLandblock:X4}"));
            throw new InvalidOperationException(Failure);
        }

        Log(Text($"learn: town trip: check after the way home: at {Where()}"));
        if (S.State.Objects.NearestWithFlags(WorldObjectTable.LifestoneFlag, in home, RecallHomeStation.OnLifestoneMetres, out var lifestone))
        {
            Log(Text($"learn: town trip: stands in lifestone {lifestone:X8}: stepping off it to the lifestone point (m5-logistics-step-off)"));
            foreach (var h in TravelTo(new TravelRequest(Destination("home-lifestone-point", ground.Home.LifestoneCell, ground.Home.LifestonePoint), TravelPurpose.Bind), "off the lifestone", optional: true)) { yield return h; }
        }
    }

    private string Where() => S.State.Self.Position is { } p ? Text($"cell 0x{p.CellId:X8} ({p.Origin.X:0.#}, {p.Origin.Y:0.#})") : "an unknown place";

    /// <summary>The off-home stops already logged, per session's memory (logged once a session, D40).</summary>
    private static readonly ConditionalWeakTable<SaleMemory, HashSet<uint>> OffHomeLogged = new();

    /// <summary>True when the trip has a learn step on <paramref name="ground"/>: the ground's own list, a home town with catalog scriveners (the plan's lines; M6 1 c), or a ground some rung plays (the scrolls the pack holds; M6 1 e).</summary>
    /// <param name="ground">The trip's ground.</param>
    internal static bool LearnsOn(HuntingGround ground) => ground.Learn.Count > 0 || ground.Scriveners.Count > 0 || LadderLoader.WarMage.Rungs.Any(r => string.Equals(ScrivenerLearnPlan.PlayedGround(r), ground.Key, StringComparison.Ordinal)); // M6 1 e: a ground a rung plays reads the scrolls its pack holds

    /// <summary>True when the ware <paramref name="wcid"/> is a scroll this trip buys to read (the ground's list or the plan's).</summary>
    /// <param name="ground">The trip's ground.</param>
    /// <param name="wcid">The ware's weenie class id.</param>
    internal bool IsLearnScroll(HuntingGround ground, uint wcid) => ground.Learn.Any(l => l.ScrollWcid == wcid) || _toRead.Any(l => l.ScrollWcid == wcid);

    /// <summary>The plan's kind as the log's token (kebab case).</summary>
    internal static string LearnNeedToken(LearnNeedKind kind) => kind switch
    {
        LearnNeedKind.Due => "due",
        LearnNeedKind.Known => "known",
        LearnNeedKind.Untrained => "untrained",
        LearnNeedKind.NoLevel => "no-level",
        LearnNeedKind.SkillShort => "skill-short",
        LearnNeedKind.OffHome => "off-home",
        LearnNeedKind.Saving => "saving",
        LearnNeedKind.BotCovers => "bot-covers",
        LearnNeedKind.Later => "later",
        LearnNeedKind.NoGain => "no-gain",
        _ => "other",
    };

    /// <summary>The before-check of a learn: the spellbook is read and lacks the spell, no refusal earlier in the session, and the school meets ACE's requirement.</summary>
    private LearnReason LearnBefore(LearnLine learn, out string why)
    {
        var book = S.State.Self.Spellbook;
        if (!book.IsKnown)
        {
            why = "the spellbook is not read yet (no PlayerDescription): nothing is bought on an assumption";
            return LearnReason.SpellbookUnread;
        }

        if (book.Knows(learn.SpellId))
        {
            why = "the spellbook holds it: the scroll is never bought again";
            return LearnReason.Known;
        }

        if (Memory.LearnRefused.TryGetValue(learn.SpellId, out var before))
        {
            why = "refused earlier this session (" + Token(before) + "): not tried again";
            return LearnReason.RefusedBefore;
        }

        if (!SpellOf(learn.SpellId, out var school, out var power))
        {
            why = "TODO(m5-learn-spell-data): neither the SpellTable given to the trip, the profile nor the scrivener catalog holds the spell's school and power";
            return LearnReason.UseRefused;
        }

        if (!FociPlan.Trained(school, S.State.Self.Qualities))
        {
            why = Text($"{school} is not trained: no scroll of an untrained school is bought, picked up or kept, and a gate that wants one waits for the school's training (the owner, 2026-12-12)");
            return LearnReason.Untrained;
        }

        return CanRead(S.State.Self.Qualities, school, power, out why);
    }

    /// <summary>The spell's school and power: the SpellTable the trip was given, else the profile's line (pinned against the dat by <c>BsdProfileSpellsTests</c>).</summary>
    private bool SpellOf(uint id, out MagicSchool school, out uint power)
    {
        if (Context.Spells.TryGetValue(id, out var info))
        {
            (school, power) = (info.School, info.Power);
            return true;
        }

        foreach (var line in ArenaProfile.Lines)
        {
            foreach (var spell in line.Spells)
            {
                if (spell.Id == id)
                {
                    (school, power) = (line.School, spell.Power);
                    return true;
                }
            }
        }

        if (ScrivenerCatalog.Default.Spell(id) is { } scroll && ScrivenerCatalog.Default.Line(scroll.Line) is { } scrollLine)
        {
            (school, power) = (scrollLine.School, scroll.Power); // M6 1 c: the catalog's (pinned against the dat by ScrivenerCatalogTests)
            return true;
        }

        if (FightDebuffs.Spells.FirstOrDefault(d => d.Id == id) is { Id: not 0 } debuff)
        {
            (school, power) = (debuff.School == DebuffSchool.LifeMagic ? MagicSchool.LifeMagic : MagicSchool.CreatureEnchantment, debuff.Power); // M6 1 e: a VII debuff scroll the loot kept (FightDebuffs, pinned to the SpellTable by FightDebuffsDatTests)
            return true;
        }

        (school, power) = (default, 0);
        return false;
    }

    /// <summary>
    /// Reads each scroll the plan kept, after the walk: before (held, the skill), the use, after (the spellbook holds the spell; the chat line). A refusal is remembered for the session. The lines sold only off home are read on their trip by
    /// the Town Network, which runs last (<see cref="TownLearnTrip"/>, M6 4 t4a).
    /// </summary>
    private IEnumerable<ActionHandle?> ReadScrolls()
    {
        foreach (var learn in _toRead)
        {
            if (_townLearns.Any(t => t.Learn.SpellId == learn.SpellId))
            {
                continue; // read on its trip
            }

            foreach (var h in ReadOne(learn)) { yield return h; }
        }

        // M6 redoubt (live 2026-11-18 22:29:09 UTC): the tie comes before the trip by the Town Network, so its way home, and every way home after it, may be the recall the walk at home just taught her; it ran only after the trip,
        // whose own recall home was then refused 0x049E.
        foreach (var h in TieAfterLearn()) { yield return h; }
    }

    /// <summary>The learn trip to another town and the tie after it, run once the visit's notes are bought (<see cref="ConvertCoin"/> keeps back the coin the trip pays).</summary>
    private IEnumerable<ActionHandle?> LearnTripAfterNotes()
    {
        foreach (var h in TownLearnTrip(Context.Dungeon)) { yield return h; }

        foreach (var h in TieAfterLearn()) { yield return h; }
    }

    /// <summary>M6 redoubt: true when <paramref name="cell"/> lies in Holtburg's landblock or one of the eight round it (the walk at home's reach: the scriveners' rooms are in 0xA9B3).</summary>
    /// <param name="cell">A cell id.</param>
    internal static bool BesideHoltburg(uint cell)
    {
        var (x, y) = ((int)(cell >> 24), (int)((cell >> 16) & 0xFF));
        var (hx, hy) = ((int)(Fighter.RecallHome.HoltburgLandblock >> 8), (int)(Fighter.RecallHome.HoltburgLandblock & 0xFF));
        return Math.Abs(x - hx) <= 1 && Math.Abs(y - hy) <= 1;
    }

    /// <summary>
    /// M6 7 AS (spec 2, D43: Lifestone Recall and Tie arrive with Item Enchantment at 16): once the book holds both Lifestone Recall and Lifestone Tie and nothing this session proved the tie (<see cref="JourneyFacts.LifestoneTied"/>), she ties to Holtburg's lifestone by
    /// the journey's own bind station (<see cref="BindStation"/>: walk, Use, then Lifestone Tie 2644 with its fizzle retries by name, "linked with the life stone" read after). Check before: both spells in the book, the tie not proven, the body in Holtburg's landblock (the
    /// station's lifestone is Holtburg's). Check after: <see cref="JourneyFacts.LifestoneTied"/>. A failure is logged by name, never retried here: the recall's 0x049E refusal binds again (M5 7 F14) and the next trip reaches this step again. A Recall whose Item skill is under
    /// the plan's bar is never bought (<see cref="LearnNeedKind.SkillShort"/> or <see cref="LearnNeedKind.NoLevel"/>, logged by the plan), so the book lacks it and every way home stays on foot or by portals.
    /// </summary>
    private IEnumerable<ActionHandle?> TieAfterLearn()
    {
        var book = S.State.Self.Spellbook;
        if (!book.IsKnown)
        {
            yield break;
        }

        var recall = book.Knows(Fighter.RecallHome.LifestoneRecallSpell);
        var tie = book.Knows(BindStation.LifestoneTieSpell);
        if (!recall || Context.Facts.LifestoneTied == true)
        {
            yield break;
        }

        if (!tie)
        {
            Log(Text($"learn: tie: Lifestone Recall is in the book and Lifestone Tie {BindStation.LifestoneTieSpell} is not: the tie waits for its scroll (the plan buys it next)"));
            yield break;
        }

        // M6 redoubt: at home is Holtburg's landblock or one beside it, not the one landblock alone: the scriveners' rooms stand in the next landblock south (0xA9B3), where the walk at home ends and the scrolls are read, and the bind
        // station walks to the stone from there as the vendor walks do. A town of the Town Network or a dungeon is many landblocks off and still waits.
        if (S.State.Self.Position is not { } here || !BesideHoltburg(here.CellId))
        {
            Log(Text($"learn: tie: both spells are in the book, the tie is not proven and the body stands at {Where()}, not in Holtburg's landblock 0x{Fighter.RecallHome.HoltburgLandblock:X4} or one beside it: the tie waits for a trip at home (the recall's 0x049E refusal binds, F14)"));
            yield break;
        }

        Stage = "learn:tie";
        Log(Text($"learn: tie: Lifestone Recall and Lifestone Tie are in the book, the tie is not proven this session: binding and tying at Holtburg's lifestone (check after: the link line)"));
        var run = VisitPreface.StartBind(Context);
        while (run.Step(S, S.Clock.Now) == ScenarioStatus.Running)
        {
            yield return null;
        }

        var tied = Context.Facts.LifestoneTied == true;
        Log(Text($"learn: tie: the bind station ended {run.VerdictFields()} ok={(run.Ok ? "yes" : "no")}; check after: lifestone_tied={(tied ? "yes" : "no")}{(tied ? string.Empty : "; named stop TODO(m6-tie-after-learn): not retried here, the next trip tries again and a recall refused with 0x049E binds (F14)")}"));
    }

    /// <summary>One scroll read (see <see cref="ReadScrolls"/>).</summary>
    private IEnumerable<ActionHandle?> ReadOne(LearnLine learn)
    {
        {
            Stage = "learn:" + learn.Name;
            var reason = LearnBefore(learn, out var why);
            if (reason == LearnReason.Known)
            {
                Log(Text($"learn: {learn.Name} ({learn.SpellId}) is in the spellbook already: no read"));
                yield break;
            }

            if (reason != LearnReason.None)
            {
                RefuseLearn(learn, reason, why);
                yield break;
            }

            CheckScrollKit(learn); // the owner's rule of 2026-11-08: the check after the buy
            var scroll = ScrollsHeld(learn.ScrollWcid).FirstOrDefault();
            if (scroll == 0)
            {
                Log(Text($"learn: {learn.Name} ({learn.SpellId}): no scroll (weenie {learn.ScrollWcid}) is in the pack after the walk (the buy said why above): the next trip tries again"));
                LearnRefusals.Add(Text($"{learn.SpellId}:{Token(LearnReason.NoScroll)}"));
                yield break;
            }

            var mark = S.State.Chat.Total;
            Log(Text($"learn: reading the scroll 0x{scroll:X8} of {learn.Name} ({learn.SpellId}): {why}"));
            string? answer = null;
            for (var attempt = 1; ; attempt++)
            {
                var serverWait = _readBusyUntil - S.Clock.Now;
                if (serverWait > 0)
                {
                    foreach (var h in Until(() => false, serverWait)) { yield return h; } // the last read's busy chain on the server (m6-read-server-time)
                }

                var use = S.Actions.Use(scroll, ActionSource.Automation);
                _readBusyUntil = S.Clock.Now + (ReadBusySeconds() ?? 0);
                yield return use;
                if (use.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
                {
                    RefuseLearn(learn, LearnReason.UseRefused, "the use of the scroll ended " + Describe(use));
                    yield break;
                }

                foreach (var h in Until(() => S.State.Self.Spellbook.Knows(learn.SpellId) || (answer = ScrollAnswer(mark)) is { } a && !a.StartsWith("You learn", StringComparison.Ordinal) || TooBusy(mark), LearnSeconds)) { yield return h; }

                // M6 7 T: the previous scroll's use animation can still run when this use arrives: ACE answers "You're too busy!" (0x001D) and reads nothing. M6 sprint (the owner): the server's own busy time is waited before each
                // read (above); a "too busy" past it is lag, re-sent after a short pause, up to BusyResends times, then the refusal as before.
                if (S.State.Self.Spellbook.Knows(learn.SpellId) || answer is not null || !TooBusy(mark) || attempt > BusyResends)
                {
                    break;
                }

                _readBusyUntil = double.NegativeInfinity; // this use was refused: no chain of its own runs on the server
                Log(Text($"learn: ACE answered \"You're too busy!\" to the use of {learn.Name} ({learn.SpellId}): the previous read is still finishing (lag past the server's time); the scroll is used again in {BusyPauseSeconds:0.#} s (re-send {attempt} of {BusyResends})"));
                foreach (var h in Until(() => false, BusyPauseSeconds)) { yield return h; }

                mark = S.State.Chat.Total;
            }

            answer ??= ScrollAnswer(mark);
            if (S.State.Self.Spellbook.Knows(learn.SpellId))
            {
                S.Actions.PlaceOnBar(learn.SpellId, "on its learning (m6-learn-to-bar)"); // M6 sprint (run 5, 18:22:32 UTC): a level learned on a trip and on no bar read the gate's recast shut; it goes on her bar now, as a player puts it there
                Learned++;
                Log(Text($"learn: learned {learn.Name} ({learn.SpellId}): the spellbook holds it (the server's update); ACE said: {answer ?? "(no line yet)"}; scrolls of it left in the pack {ScrollsHeld(learn.ScrollWcid).Count}"));
                EverySpellRead(learn, LearnReason.None, string.Empty);
                SchoolRead(learn, LearnReason.None, string.Empty);
                yield break;
            }

            var refused = answer switch
            {
                { } t when t.Contains("not skilled enough", StringComparison.Ordinal) => LearnReason.SkillShort,
                { } t when t.Contains("not trained", StringComparison.Ordinal) => LearnReason.Untrained,
                { } t when t.Contains("already know", StringComparison.Ordinal) => LearnReason.Known,
                _ => LearnReason.NotLearned,
            };
            RefuseLearn(learn, refused, Text($"the spellbook does not hold it after the use (waited up to {LearnSeconds:0} s); ACE said: {answer ?? "nothing"}"));
        }
    }

    /// <summary>
    /// Whether ACE answered "You're too busy!" in the chat since <paramref name="mark"/>. M6 7 AA: the line is a WeenieError: it holds the code and an empty text (the chat looks the words up), so T's read of the words never matched live: in r3 every second scroll of a run of reads
    /// (Armor Self II, Magic Yield Other I) waited out its 15 s and was refused for the session with the scroll in the pack, and the trip at level 10 logged "refused-before".
    /// </summary>
    private bool TooBusy(long mark)
    {
        var chat = S.State.Chat;
        var fresh = (int)Math.Min(chat.Count, chat.Total - mark);
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            if (chat[i] is { Kind: ChatKind.WeenieError, ChatType: YoureTooBusy })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>ACE's answer to a scroll's use in the chat since <paramref name="mark"/>: the learn line or a refusal line, else null.</summary>
    private string? ScrollAnswer(long mark)
    {
        var chat = S.State.Chat;
        var fresh = (int)Math.Min(chat.Count, chat.Total - mark);
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            var text = chat[i].Text;
            if (text.StartsWith("You learn the ", StringComparison.Ordinal) || text.Contains("to learn this spell", StringComparison.Ordinal) || text.StartsWith("You are not trained in", StringComparison.Ordinal) || text.StartsWith("You already know that spell", StringComparison.Ordinal))
            {
                return text.TrimEnd();
            }
        }

        return null;
    }

    private void RefuseLearn(LearnLine learn, LearnReason reason, string why)
    {
        Memory.LearnRefused[learn.SpellId] = reason;
        LearnRefusals.Add(Text($"{learn.SpellId}:{Token(reason)}"));
        Refuse("learn", Text($"{learn.Name} ({learn.SpellId}): {Token(reason)}: {why}; not tried again this session (no loop)"));
        EverySpellRead(learn, reason, why); // M6 14: a read the every-spell rule planned and ACE refused: kept, named loud, never bought again
        SchoolRead(learn, reason, why);
    }

    /// <summary>The reason as the log's token (kebab case).</summary>
    internal static string Token(LearnReason reason) => reason switch
    {
        LearnReason.None => "none",
        LearnReason.Known => "known",
        LearnReason.SpellbookUnread => "spellbook-unread",
        LearnReason.Untrained => "untrained",
        LearnReason.SkillShort => "skill-short",
        LearnReason.NoScroll => "no-scroll",
        LearnReason.UseRefused => "use-refused",
        LearnReason.NotLearned => "not-learned",
        LearnReason.RefusedBefore => "refused-before",
        LearnReason.TownTrip => "town-trip",
        _ => "other",
    };
}
