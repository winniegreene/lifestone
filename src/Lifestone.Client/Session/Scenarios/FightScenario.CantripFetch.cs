using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (<c>m6-cantrip-over-line</c>, <c>m6-cantrip-fetch</c>; run 10, <c>cache/m6/sprint/run10/step3-levelup.log</c>, 2026-11-21 UTC): a great-cantrip piece is never left for want of room while the room can be had. At 07:36:00 the
/// 'Shoes' 0x8000CB89 (Major Focus, burden 90) and at 07:49:57 the 'Gorget' 0x8000D181 (Major Item Enchantment Aptitude, burden 150) were left on their corpses: the Armory trial held the load line at its base, 100% = 21,750, while what she
/// may not drop already weighed 22,462 and 21,880 (the burden 22,477 and 21,885 less the sell loot she carried, 15 and 5: the plans' own lines), so no drop could make room and none was made. Neither was seen again.
/// </summary>
/// <remarks>
/// <para><b>Over the line</b> (<see cref="MageLootRules.Plan"/>'s <c>cantripOverLine</c>): where no drop can meet the line, the piece is taken over it up to the body's own limit (<see cref="CantripOverLine.For"/>).</para>
/// <para><b>The fetch.</b> Where the piece is still left (no free slot and nothing to drop for one, the body's limit, a ground with jumps whose cap is not read, a drop refused), the corpse is remembered: put back in the retry queue with the
/// piece. Check before: the retry (the fight has no target in reach and nothing is in the way) and the walk back go only when the plan's own rule, asked over the piece alone with what she carries now, keeps it; the room is read again
/// only when her burden, her free slots or the line changed (a drop, a pick-up, a trip, the line's rise). Act: the corpse is walked to and opened as any retry, and its plan takes the piece. Check after: the piece is in her pack, named;
/// left again, it is remembered again. The window is the retry's (<see cref="FightOptions.LootRetryWindowSeconds"/> from the kill; ACE rots the corpse at 300 s, WorldObject_Decay.cs:18 @95ef426d); at the fight's end a remembered corpse
/// is handed to the next fight on the session, which takes it over when it is still in view and inside its window, and gives it up by name otherwise.</para>
/// </remarks>
public sealed partial class FightScenario
{
    /// <summary>M6 sprint (<c>m6-cantrip-fetch</c>): the remembered corpses a fight's end handed on, per session, for the next fight's loot step.</summary>
    private static readonly ConditionalWeakTable<GameState, List<HandedCantrip>> HandedCantrips = new();

    /// <summary>A remembered corpse handed from one fight to the next (<c>m6-cantrip-fetch</c>).</summary>
    private sealed record HandedCantrip(string Name, CellFrame At, uint Guid, double KilledAt, uint Wcid, uint Corpse, CellFrame? CorpseAt, MageLootItem Piece, string Why, double LeftAt, string CorpseName);

    private sealed partial class LootStep
    {
        private bool _handedTaken;

        /// <summary>M6 sprint (<c>m6-cantrip-fetch</c>): the corpses remembered for a great-cantrip piece left for want of room.</summary>
        public int CantripsRemembered { get; private set; }

        /// <summary>M6 sprint (<c>m6-cantrip-fetch</c>): the remembered pieces fetched (checked in her pack after the fetch).</summary>
        public int CantripsFetched { get; private set; }

        /// <summary>M6 sprint (<c>m6-cantrip-fetch</c>): the remembered corpses given up (their window passed, gone, or not in view when the next fight took them over).</summary>
        public int CantripsGivenUp { get; private set; }

        /// <summary>
        /// M6 sprint (<c>m6-cantrip-over-line</c>): the limit a great cantrip may be taken under when no drop can meet the line, on this ground now (<see cref="CantripOverLine.For"/>): the hour load's top while a cycle runs with the
        /// hour load on (none else), the jump's cap read live on a ground with jumps, and strictly under 200% of the capacity her base Strength gives.
        /// </summary>
        private CantripOverLine? CantripOverLineNow(GameState state, CycleLoad cycle) => CantripOverLine.For(
            cycle.Begun && cycle.Settings.On ? cycle.TopPercent : null,
            owner._ground.Jumps.Count > 0,
            cycle.JumpCapPercent,
            LootContext.Of(state).Capacity,
            LootContext.CapacityOf(state, buffed: false));

        /// <summary>
        /// M6 sprint (<c>m6-want-over-line</c>, docs/session.md section 157): the limit a quest's wanted item may be taken under when no drop can meet the line, on this ground now (<see cref="CantripOverLine.ForWant"/>): as
        /// <see cref="CantripOverLineNow"/> while the hour load runs; on an errand's hunt (no hour load), the jump's cap and strictly under 200% of the capacity her base Strength gives.
        /// </summary>
        private CantripOverLine? WantOverLineNow(GameState state, CycleLoad cycle) => CantripOverLine.ForWant(
            cycle.Begun && cycle.Settings.On ? cycle.TopPercent : null,
            owner._ground.Jumps.Count > 0,
            cycle.JumpCapPercent,
            LootContext.Of(state).Capacity,
            LootContext.CapacityOf(state, buffed: false));

        /// <summary>The room's inputs now: the burden, the main pack's free slots and the line a plan would use (read without noting it).</summary>
        private (int Burden, int Slots, int Line) RoomInputs(IGameSessionView session, double clock)
        {
            var state = session.State;
            return (LootContext.Of(state).Burden, Quartermaster.PackView.MainPackFree(state), CycleLoad.For(state).LineAt(rules.Thresholds.LoadLinePercent, owner._ground.Jumps.Count > 0, clock));
        }

        /// <summary>
        /// At the end of a corpse (its close): the check after a fetch (the remembered piece in her pack, or named missing), then the first great-cantrip piece the plan left for room (the load line or the slots) and does not hold, with why,
        /// for <see cref="Remember"/>; null when none was left.
        /// </summary>
        private (MageLootItem Piece, string Why)? FetchCheck(IGameSessionView session, double clock)
        {
            var state = session.State;
            var plan = _plan;
            if (_kill is { RoomFor: { } was })
            {
                _kill.RoomFor = null;
                var load = LootContext.Of(state);
                if (state.Self.Inventory.Find(was.Guid).Held)
                {
                    CantripsFetched++;
                    log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: check after (m6-cantrip-fetch): the remembered great cantrip '{was.Name}' 0x{was.Guid:X8} ({was.KeepAside}) is in her pack: fetched {clock - _kill.KilledAt:0} s after the kill, {clock - _kill.RoomLeftAt:0} s after it was left; burden {load.Burden} of {load.Capacity}, {Quartermaster.PackView.MainPackFree(state)} free slot(s)"));
                }
                else if (plan is null || !plan.Items.Any(i => i.Guid == was.Guid))
                {
                    log.Warn(LogCategory, $"loot: room: check after (m6-cantrip-fetch): the remembered great cantrip '{was.Name}' 0x{was.Guid:X8} is no longer in the corpse 0x{_corpse:X8}: the fetch found nothing to take");
                }
                else
                {
                    log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: check after (m6-cantrip-fetch): the remembered great cantrip '{was.Name}' 0x{was.Guid:X8} is still not in her pack after the fetch ({plan.VerdictOf(was.Guid)}{(plan.WithdrawnWhy(was.Guid) is { } off ? ": " + off : string.Empty)}): the room read before the fetch and the corpse's own plan disagree; it is remembered again"));
                }
            }

            if (plan is null)
            {
                return null;
            }

            foreach (var item in plan.Items)
            {
                if (item.GreatCantrip && !MageLootRules.IsQuestWant(item) && plan.VerdictOf(item.Guid) is MageLootVerdict.Load or MageLootVerdict.Slots && !state.Self.Inventory.Find(item.Guid).Held)
                {
                    var shortWhy = plan.Shorts.Any(s => s.Guid == item.Guid) ? plan.Shorts.First(s => s.Guid == item.Guid).Why : null;
                    return (item, shortWhy ?? plan.WithdrawnWhy(item.Guid) ?? (plan.VerdictOf(item.Guid) == MageLootVerdict.Slots ? "no free slot" : "over the load line"));
                }
            }

            return null;
        }

        /// <summary>
        /// M6 sprint (<c>m6-cantrip-fetch</c>): the corpse just done still holds a great-cantrip piece left for room: it is put back in the retry queue (in the order of the kills, not handled) with the piece and the room read now, named
        /// with its window. Past the window it is given up at once, named.
        /// </summary>
        private void Remember(IGameSessionView session, double clock, uint corpse, (MageLootItem Piece, string Why) left)
        {
            var (piece, why) = left;
            var k = _kill;
            if (corpse == 0 || k is null || _retry.Contains(k))
            {
                return;
            }

            var leftFor = FightOptions.LootRetryWindowSeconds - (clock - k.KilledAt);
            if (leftFor <= 0)
            {
                CantripsGivenUp++;
                log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: the great cantrip '{piece.Name}' 0x{piece.Guid:X8} ({piece.KeepAside}) is left on the corpse 0x{corpse:X8} ({why}) past its window of {FightOptions.LootRetryWindowSeconds:0} s from the kill: it is not remembered (m6-cantrip-fetch)"));
                return;
            }

            // the room is read at the first chance (a drop refused at the corpse may leave a room the plan's own rule finds at once); a piece left again after a fetch waits for a change, so a disagreement never loops
            var again = !double.IsNaN(k.RoomLeftAt);
            _handled.Remove(corpse);
            (k.Corpse, k.RoomFor, k.RoomWhy, k.RoomLeftAt, k.RoomRead, k.RoomFits, k.CorpseName) = (corpse, piece, why, again ? k.RoomLeftAt : clock, again ? RoomInputs(session, clock) : (-1, -1, -1), false, _corpseName);
            if (session.State.Objects.TryGet(corpse, out var lying) && lying.Position is { } at)
            {
                k.CorpseAt = at;
            }

            var index = _retry.FindIndex(r => r.KilledAt > k.KilledAt);
            _retry.Insert(index < 0 ? _retry.Count : index, k);
            CantripsRemembered++;
            log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: the great cantrip '{piece.Name}' 0x{piece.Guid:X8} ({piece.KeepAside}; burden {piece.Burden}) is left on the corpse 0x{corpse:X8} ({why}): the corpse is remembered and fetched once the plan's own rule finds room for it (a drop, a trip or the load line's rise read again), while it stands: until {FightOptions.LootRetryWindowSeconds:0} s after the kill, {leftFor:0} s from now (m6-cantrip-fetch)"));
        }

        /// <summary>
        /// M6 sprint (<c>m6-cantrip-fetch</c>), the check before a fetch: true for a kill with no remembered piece; for one with a piece, true when the corpse plan's own rule (<see cref="PlanRules"/>, <see cref="MageLootRules.Plan"/> over the piece alone, with the burden, the
        /// free slots, the line, the sell loot she may drop and the over-line limit read now) keeps it. The room is read again only when the burden, the free slots or the line changed since the last read; each read is logged.
        /// </summary>
        private bool RoomNow(IGameSessionView session, double clock, LootKill k)
        {
            if (k.RoomFor is not { } piece)
            {
                return true;
            }

            var read = RoomInputs(session, clock);
            if (read == k.RoomRead)
            {
                return k.RoomFits; // nothing she carries or the line changed since the last read: its verdict stands (a fetch put off by an attacker keeps its room)
            }

            k.RoomRead = read;
            k.RoomFits = false;
            var state = session.State;
            var load = LootContext.Of(state);
            var packs = SaleDesk.For(state).Packs;
            _packRules ??= new PackRules(owner._ground, packs);
            var layout = PackLayout.Of(state, _packRules, g => CantripRoom.IsGreatPiece(state, g, owner._spells), packs.Rotation.Contains);
            var one = new List<MageLootItem> { piece };
            var plan = PlanRules(state).Plan(k.CorpseName, state.Self.Name, one, load.Burden, load.Capacity, read.Slots, layout, _packRules, 0, RoomCandidates(state, one, quiet: true), read.Line, CantripOverLineNow(state, CycleLoad.For(state)));
            var room = string.Create(CultureInfo.InvariantCulture, $"burden {load.Burden} of {load.Capacity}, {read.Slots} free slot(s), the line {read.Line}%");
            if (!plan.Kept.Contains(piece.Guid))
            {
                log.Info(LogCategory, $"loot: room: check before (m6-cantrip-fetch): the remembered great cantrip '{piece.Name}' 0x{piece.Guid:X8} on the corpse 0x{k.Corpse:X8} still finds no room ({room}: {plan.Summary()}); the corpse waits");
                return false;
            }

            k.RoomFits = true;
            var how = plan.Drops.Count > 0 ? string.Create(CultureInfo.InvariantCulture, $"after {plan.Drops.Count} drop(s) of sell loot") : plan.OverLine.Count > 0 ? "over the load line (m6-cantrip-over-line)" : "with no drop";
            log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: check before (m6-cantrip-fetch): the remembered great cantrip '{piece.Name}' 0x{piece.Guid:X8} ({piece.KeepAside}; burden {piece.Burden}) fits now ({room}), {how}: the corpse 0x{k.Corpse:X8} is fetched, {clock - k.RoomLeftAt:0} s after it was left"));
            return true;
        }

        /// <summary>M6 sprint (<c>m6-cantrip-fetch</c>): at the fight's end, a remembered corpse still in the retry queue is handed to the next fight on the session; true when it was.</summary>
        private bool HandOn(IGameSessionView session, double clock, LootKill k, string when)
        {
            if (k.RoomFor is not { } piece)
            {
                return false;
            }

            var handed = HandedCantrips.GetValue(session.State, static _ => []);
            handed.Add(new HandedCantrip(k.Name, k.At, k.Guid, k.KilledAt, k.Wcid, k.Corpse, k.CorpseAt, piece, k.RoomWhy, k.RoomLeftAt, k.CorpseName));
            log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: the corpse 0x{k.Corpse:X8} remembered for its great cantrip '{piece.Name}' 0x{piece.Guid:X8} is handed to the next fight {when}: it is fetched there while it stands, until {FightOptions.LootRetryWindowSeconds:0} s after the kill ({Math.Max(0, FightOptions.LootRetryWindowSeconds - (clock - k.KilledAt)):0} s from now) (m6-cantrip-fetch)"));
            return true;
        }

        /// <summary>
        /// M6 sprint (<c>m6-cantrip-fetch</c>): once, at this fight's first sweep, the corpses the last fight handed on are taken over. Check before: inside the window from the kill, the corpse in view with a place and not handled here;
        /// each taken over is queued with its piece and read for room at once; any other is given up by name.
        /// </summary>
        private void TakeHandedOver(IGameSessionView session, double clock)
        {
            if (_handedTaken)
            {
                return;
            }

            _handedTaken = true;
            if (!HandedCantrips.TryGetValue(session.State, out var handed) || handed.Count == 0)
            {
                return;
            }

            foreach (var h in handed)
            {
                string? why = null;
                if (clock - h.KilledAt >= FightOptions.LootRetryWindowSeconds)
                {
                    why = string.Create(CultureInfo.InvariantCulture, $"its window of {FightOptions.LootRetryWindowSeconds:0} s from the kill passed {clock - h.KilledAt - FightOptions.LootRetryWindowSeconds:0} s before this fight began");
                }
                else if (!session.State.Objects.TryGet(h.Corpse, out var corpse) || corpse.Position is null)
                {
                    why = "it is not in view as this fight begins";
                }
                else if (_handled.Contains(h.Corpse) || Bound(h.Corpse, null))
                {
                    why = "this fight already holds it";
                }

                if (why is not null)
                {
                    CantripsGivenUp++;
                    log.Warn(LogCategory, $"loot: room: the corpse 0x{h.Corpse:X8} handed on for its great cantrip '{h.Piece.Name}' 0x{h.Piece.Guid:X8} is given up: {why} (m6-cantrip-fetch)");
                    continue;
                }

                var k = new LootKill(h.Name, h.At, h.Guid, h.KilledAt, h.Wcid) { Corpse = h.Corpse, CorpseAt = h.CorpseAt, RoomFor = h.Piece, RoomWhy = h.Why, RoomLeftAt = h.LeftAt, CorpseName = h.CorpseName, Counted = true };
                var index = _retry.FindIndex(r => r.KilledAt > k.KilledAt);
                _retry.Insert(index < 0 ? _retry.Count : index, k);
                log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: room: the corpse 0x{h.Corpse:X8} remembered for its great cantrip '{h.Piece.Name}' 0x{h.Piece.Guid:X8} is taken over from the last fight ({clock - h.KilledAt:0} s after the kill); it is fetched once room is found (m6-cantrip-fetch)"));
            }

            handed.Clear();
        }
    }
}
