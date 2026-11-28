using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 14 T (the owner, 2026-11-11: carry health tinctures, and Mana Tinctures too): the stop in another town on the way out. After each hop of a way out the ground's town stock lines are read (<see cref="TownStock"/>): where the hop
/// dropped her in the place a vendor's town is reached from by one portal and left by one (the Town Network for Dryreach), and a line of his is due, the stop is made at once: the portal into the town, the buys at the vendor (the
/// resupply's own shop step, <see cref="ResupplyOptions.TownShop"/>), the portal back; the route then goes on from where she stands. No round trip is added: a supply trip, the way back after a death and the first way out all pass the
/// same door.
/// <para>Check, act, check, each step its own line. A line held back for the purse or the load is said once a run. A failure is named once and remembered (<see cref="JourneyFacts.TownStockFailed"/>): a hop into the town that
/// fails with her still at the door costs the stop for every line of that vendor, a line the shop added nothing of costs that line, and the way out goes on without it; after its tries the stop is set aside for one buff cycle (docs/session.md section 213.4); only a failed portal back, which
/// leaves her in the town, fails the rung change by the hop's name, as any hop of a route does.</para>
/// <para>M6 item 14 (m6-goldscarab): the vendors are tried in the profile's order, each from where the stop before it left her (the Town Network: Dryreach's healer, then Uziz's archmage for the Gold and the Pyreal Scarab). A component line no
/// spell of the book burns is not bought and is said once a run (<c>reason=unused</c>, <see cref="TownStock.UnusedWhy"/>).</para>
/// One line a stop: <c>town_stock: town= vendor= wares= asked= bought= hops= ms= ok= reason=</c>.
/// </summary>
public sealed partial class RungChangeStation
{
    private sealed partial class Run
    {
        /// <summary>M6 sprint (<c>m6-drinks-ditched</c>): the drinks of <paramref name="lines"/> she holds, anywhere (the check after a stop).</summary>
        private int DrinksHeld(List<TownStockLine> lines) => lines.Where(l => DrinkDitch.IsDrink(l.Wcid)).Sum(l => GearInventory.CountOf(S.State, [], l.Wcid));

        private IEnumerable<ActionHandle?> TownStockStops()
        {
            var ground = Context.Dungeon;
            if (direction != RungDirection.Out || stopAt is not null || ground.TownStock.Count == 0 || S.State.Self.Position is not { } here)
            {
                yield break; // a way home and a corpse's leg make no stop
            }

            var routes = Context.Routes;
            if (routes.PlaceOf(RungRoute.Hex(here.CellId >> 16)) is not { } place)
            {
                yield break;
            }

            // M6 sprint (m6-drinks-ditched, the owner's rule of 2026-11-14): check before: the stamina dance read now, on her live state (DrinkDitch, the one read of the rule). While it covers her mana no drink line is bought or calls the
            // stop, said once a run a line (reason=ditched); the last visit's cut keep of a drink is not read then (run 11, 2026-11-21 14:46:20 UTC: "cut its keep 12 -> 6 ... the stop buys to 6", after the visit sold every tincture)
            var ditch = DrinkDitch.Now(S.State, Context.Spells, out var danceWhy);
            foreach (var vendor in ground.TownStock.Select(l => l.Vendor.Guid).Distinct().ToList())
            {
                var lines = ground.TownStock.Where(l => l.Vendor.Guid == vendor).ToList();
                if (TownStock.EdgesOf(lines[0], place.Key, routes) is not { } edges)
                {
                    continue; // not this town's door
                }

                var c = CultureInfo.InvariantCulture;
                var town = lines[0].Town;
                var seller = lines[0].Vendor;
                // M6 item 14 (m6-goldscarab): a second vendor's stop starts where the first one's portal back set her down: check before that she still stands at the door (a stop whose portal in failed leaves her there; one whose portal back failed has ended the rung change by name)
                if (S.State.Self.Position is not { } now || !place.Landblocks.Contains((ushort)(now.CellId >> 16)))
                {
                    Log(string.Create(c, $"town_stock: check before: the player stands in 0x{S.State.Self.Position?.CellId ?? 0:X8}, no longer in {place.Key}: no stop at {seller.Name} in {town} on this way out"));
                    yield break;
                }

                here = now;
                var room = PackRoomMemory.For(S.State);
                var scarabs = ScarabStock.Of(S.State.Self.Spellbook, Context.Spells);
                for (var i = 0; i < lines.Count; i++)
                {
                    if (ditch && DrinkDitch.IsDrink(lines[i].Wcid))
                    {
                        continue; // m6-drinks-ditched: the line is not bought at all (TownStock.NeedOf), so no keep is bought to
                    }

                    if (scarabs.Covers(lines[i].Wcid))
                    {
                        continue; // the scarab stock: the budget never cuts a scarab her book burns, and TownStock.Plan tops it up to its stock keep
                    }

                    // M6 14 pack room (m6-pack-room): the last visit's burden budget cut this line's keep; the stop buys to it (never under the line's trip line), said once a run for each cut
                    if (room.KeepOf(lines[i].Wcid) is { } cut && Math.Max(lines[i].TripUnder, cut) is var keep && keep < lines[i].Keep)
                    {
                        if (Context.Facts.TownStockSayOnce(lines[i].Wcid, string.Create(c, $"pack-budget:{keep}")))
                        {
                            Log(string.Create(c, $"town_stock: {lines[i].Name} at {seller.Name} in {town}: the pack budget of the last visit cut its keep {lines[i].Keep} -> {keep} (m6-pack-room): the stop buys to {keep}"));
                        }

                        lines[i] = lines[i] with { Keep = keep };
                    }
                }

                FeeKeep? fee = null;
                for (var i = 0; i < lines.Count; i++)
                {
                    if (lines[i].Wcid != BuffBotWire.FeeWcid)
                    {
                        continue;
                    }

                    // BuffBotFee: the keep is read at each buy, and a buy never spends into the villa's reserve
                    fee = BuffBotFee.KeepFor(ground, S.State, Context.Facts, Context.Spells);
                    Log(string.Create(c, $"town_stock: {lines[i].Name} at {seller.Name} in {town}: {fee.Why}; the trip line {lines[i].TripUnder}"));
                    if (Context.Facts.TownStockSayOnce(lines[i].Wcid, BuffBotFee.OwnBurnTodo))
                    {
                        Context.Log.Warn("journey", $"[live {StationName}] {BuffBotFee.OwnBurnTodo}: the {lines[i].Name} line's trip line {lines[i].TripUnder} is an hour of the buff bot's stops alone: her own level VII casts burn the ware too, and no rate of that burn an hour is measured apart from the fee's gives");
                    }

                    var profileKeep = ground.TownStock.First(l => l.Wcid == lines[i].Wcid && l.Vendor.Guid == vendor).Keep;
                    var keep = lines[i].Keep < profileKeep ? Math.Min(lines[i].Keep, fee.Keep) : fee.Keep; // a cut of the pack budget above stands
                    var held = GearInventory.CountOf(S.State, [], lines[i].Wcid);
                    var lot = BuffBotFee.LotOf(keep, held);
                    Log(string.Create(c, $"town_stock: {lines[i].Name}: one lot a visit: {lot} (at most {BuffBotFee.Lot}): she holds {held}, toward the keep {keep}"));
                    lines[i] = lines[i] with { Keep = Math.Max(lines[i].TripUnder, keep) }; // the rule buys one lot of it at most (TownStock.Decide)
                }

                var plan = TownStock.Plan(lines, ground, S.State, Context.Facts.TownStockGivenUp, Context.Spells, ditch ? danceWhy : null, l => l.Wcid == BuffBotWire.FeeWcid && fee is { } f ? f.Budget : long.MaxValue); // M6 item 14 (m6-goldscarab): the spell table reads whether a component line is burned by a spell of the book; m6-drinks-ditched: a drink is not needed while the dance covers her mana
                var into = RungPortal.Of(edges.Into, routes);
                var back = RungPortal.Of(edges.Back, routes);
                var gate = into.Refusal(_level) ?? back.Refusal(_level);
                var orders = gate is null ? plan.Where(v => v.Kind == TownStockKind.Due).Select(v => new TownStockOrder(v.Line, v.Count)).ToList() : [];
                foreach (var v in plan)
                {
                    var token = v.Kind is TownStockKind.HeldBack or TownStockKind.Failed or TownStockKind.NotNeeded ? v.Token : v.Kind == TownStockKind.Due && gate is not null ? gate : null;
                    if (token is not null && Context.Facts.TownStockSayOnce(v.Line.Wcid, token))
                    {
                        Log(string.Create(c, $"town_stock: no {v.Line.Name} at {seller.Name} in {town} (reason={token}): {(v.Kind == TownStockKind.Due ? $"level {_level} does not pass the portals of the stop" : v.Why)}; said once a run, the way out goes on"));
                    }
                }

                if (orders.Count == 0)
                {
                    continue;
                }

                // M6 item 14 (m6-purse; live 2026-11-12: a main pack with 0 of 102 slots free): check before, the pack. The shop step refuses every ware with no free slot of the main pack (ResupplyRun.BuyLine: "the main pack is full"),
                // so the stop would pass two portals, buy nothing and count as a failed stop. Named once a run, no try counted; the next way out with room makes the stop.
                if (Quartermaster.PackView.MainPackFree(S.State) <= 0)
                {
                    if (Context.Facts.TownStockSayOnce(orders[0].Line.Wcid, "pack-full"))
                    {
                        Log(string.Create(c, $"town_stock: no {string.Join(", ", orders.Select(o => o.Line.Name))} at {seller.Name} in {town} (reason=pack-full): the main pack has no free slot and a ware bought needs one: no stop; said once a run, the way out goes on and the next way out with room makes the stop"));
                    }

                    continue;
                }

                // Check before: the first chunk of the first order fits her packs (BuyChunks: the coin pays one, or a note's payout of 25,000 a coin stack and the ware's stack fit; ACE refuses a sale that does not, Player_Commerce.cs
                // 176-191 @95ef426d). Named once a run, no try counted: the stop would pass two portals and buy nothing.
                var freeAll = Quartermaster.PackView.AllPacksLessFociFree(S.State) ?? Quartermaster.PackView.MainPackFree(S.State);
                var firstChunk = Quartermaster.BuyChunks.Next(1, _ => orders[0].Line.Price, Quartermaster.PurseView.CoinUnreadAsZero(S.State), [.. PurseNotes.Read(S.State).Notes.Select(n => (long)n.Note.Value)], freeAll, 1);
                if (firstChunk.Count == 0)
                {
                    if (Context.Facts.TownStockSayOnce(orders[0].Line.Wcid, "pack-full:payout"))
                    {
                        Log(string.Create(c, $"town_stock: no {string.Join(", ", orders.Select(o => o.Line.Name))} at {seller.Name} in {town} (reason={firstChunk.Token}): {firstChunk.Why}: no stop; said once a run, the next way out with room makes the stop"));
                    }

                    continue;
                }

                var started = S.Clock.Now;
                var stage = Stage;
                Stage = "town-stock:" + town;
                var wares = string.Join('+', orders.Select(o => o.Line.Wcid.ToString(c)));
                var asked = string.Join('+', orders.Select(o => o.Count.ToString(c)));
                Log(string.Create(c, $"town_stock: check before: in {place.Key} (cell 0x{here.CellId:X8}): {string.Join("; ", plan.Where(v => v.Kind == TownStockKind.Due).Select(v => v.Why))}; {plan.Where(v => v.Kind == TownStockKind.Due).Sum(v => v.Cost)} pyreals in all; hops {into.Key},{back.Key}"));
                var bought = new int[orders.Count];
                string? failed = null;
                Context.Facts.TownStockStopBegins(); // M6 14: a failed stop is tried again on the next way out, JourneyFacts.TownStockTries stops a ware
                var hop = new PortalHopLeg(Context, into, string.Create(c, $"the stop at {seller.Name} in {town}, hop 1 of 2"));
                while (hop.Step(S, S.Clock.Now) == ScenarioStatus.Running)
                {
                    yield return null;
                }

                if (hop.Failure is not null)
                {
                    failed = "hop:" + (hop.FailureName ?? into.Key) + ": " + hop.Failure;
                    foreach (var line in lines)
                    {
                        Context.Facts.TownStockFailed(line.Wcid, failed, line.Name);
                    }

                    if (S.State.Self.Position is not { } still || !place.Landblocks.Contains((ushort)(still.CellId >> 16)))
                    {
                        Fail(hop.FailureName ?? into.Key + ":failed", string.Create(c, $"the stop's portal into {town} failed and the player is no longer in {place.Key}: {hop.Failure}"));
                    }
                }
                else
                {
                    _hops++;
                    var before = orders.Select(o => GearInventory.CountOf(S.State, [], o.Line.Wcid)).ToList();
                    var drinksBefore = DrinksHeld(lines);
                    var shop = new ResupplyStation(new ResupplyOptions(TownShop: orders)).Start(Context);
                    while (shop.Step(S, S.Clock.Now) == ScenarioStatus.Running)
                    {
                        yield return null;
                    }

                    for (var i = 0; i < orders.Count; i++)
                    {
                        bought[i] = Math.Max(0, GearInventory.CountOf(S.State, [], orders[i].Line.Wcid) - before[i]);
                        room.BoughtAfterVisit(orders[i].Line.Wcid, bought[i]); // M6 14 pack room: the next visit's measure counts it as held from the departure, not as used
                        if (bought[i] == 0)
                        {
                            failed ??= "shop: " + shop.VerdictFields();
                            Context.Facts.TownStockFailed(orders[i].Line.Wcid, "shop: " + shop.VerdictFields(), orders[i].Line.Name);
                        }
                    }

                    if (ditch && DrinksHeld(lines) is var drinksAfter && drinksAfter > drinksBefore)
                    {
                        // m6-drinks-ditched: check after: the pack, read after the shop: no drink of this vendor came in while the dance covers her mana
                        Context.Log.Warn("journey", string.Create(c, $"[live {StationName}] town_stock: check after: {drinksAfter - drinksBefore} drink(s) of {seller.Name} came into the pack ({drinksBefore} -> {drinksAfter}) while the stamina dance covers her mana: the rule was not honoured ({DrinkDitch.Tag})"));
                    }

                    var home = new PortalHopLeg(Context, back, string.Create(c, $"the stop at {seller.Name} in {town}, hop 2 of 2"));
                    while (home.Step(S, S.Clock.Now) == ScenarioStatus.Running)
                    {
                        yield return null;
                    }

                    if (home.Failure is not null)
                    {
                        foreach (var line in lines)
                        {
                            Context.Facts.TownStockFailed(line.Wcid, "hop:" + (home.FailureName ?? back.Key) + ": " + home.Failure, line.Name);
                        }

                        Log(string.Create(c, $"town_stock: town={town} vendor={seller.Wcid} wares={wares} asked={asked} bought={string.Join('+', bought)} hops={into.Key},{back.Key} ms={(S.Clock.Now - started) * 1000:0} ok=no reason=hop:{home.FailureName ?? back.Key}"));
                        Fail(home.FailureName ?? back.Key + ":failed", string.Create(c, $"the stop's portal back from {town} failed: {home.Failure}"));
                    }

                    _hops++;
                }

                Stage = stage;
                var verdict = string.Create(c, $"town_stock: town={town} vendor={seller.Wcid} wares={wares} asked={asked} bought={string.Join('+', bought)} hops={into.Key},{back.Key} ms={(S.Clock.Now - started) * 1000:0} ok={(failed is null ? "yes" : "no")} reason={(failed is null ? "bought" : failed.Split(':')[0])}");
                if (failed is null)
                {
                    Log(verdict);
                }
                else
                {
                    Context.Log.Warn("journey", $"[live {StationName}] {verdict}: {failed}; the way out goes on without it; {(lines.All(l => Context.Facts.TownStockGivenUp(l.Wcid) is not null) ? "it is set aside for one buff cycle" : "it is tried again on the next way out")} (at most {JourneyFacts.TownStockTries} failed stops a ware a run)");
                }
            }
        }
    }
}
