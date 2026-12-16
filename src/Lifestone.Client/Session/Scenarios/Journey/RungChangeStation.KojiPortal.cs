using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class RungChangeStation
{
    private sealed partial class Run
    {
        private string? _koji; // the verdict's koji=: null while the option is off
        private bool _kojiTook;

        /// <summary>
        /// Koji's portals (<see cref="KojiPortalRule"/>): after the first plan, where the rule asks, she walks to the bot, tells him the side, waits for his answer and his gateway, walks in and checks where she arrived. A refusal, no
        /// answer, no gateway or no teleport gets one more ask (<c>recovery=ask-again</c>), then the plan she has: the ground's own way in. Taken, the plan is made again from where she stands.
        /// </summary>
        private IEnumerable<ActionHandle?> KojiPortal()
        {
            var ground = Context.Dungeon;
            var here = S.State.Self.Position;
            var choice = KojiPortalRule.Decide(Context.Facts.KojiPortals, ground, direction, here is { } p ? p.CellId >> 16 : 0, stopAt, _plan!);
            if (choice.Side is not { } side)
            {
                if (Context.Facts.KojiPortals)
                {
                    _koji = choice.Word;
                    Log($"koji_portal: no ask ({choice.Word}): {choice.Why}");
                }

                yield break;
            }

            Stage = "koji-portal";
            var started = S.Clock.Now;
            _koji = "asked";
            Log($"koji_portal: check before: {choice.Why}; she stands in cell 0x{here!.Value.CellId:X8}");
            Say(AutopilotPlain.KojiPortalAsked(ground.Name, KojiPortalRule.Through(_plan!, Context.Routes)));
            string? miss = null;
            string? portal = null;
            var asks = 0;
            for (var ask = 1; ask <= KojiPortalRule.Asks && !_kojiTook; ask++)
            {
                if (ask > 1)
                {
                    if (!KojiPortalRule.AskAgain(MissName(miss!)))
                    {
                        break;
                    }

                    Log($"koji_portal: recovery=ask-again: {miss}");
                    miss = null;
                }

                asks = ask;
                foreach (var h in Catching(KojiAsk(side, ask, name => portal = name), f => miss = f))
                {
                    yield return h;
                }

                if (miss is not null)
                {
                    Log($"koji_portal: ask {ask} of {KojiPortalRule.Asks}: {miss}");
                }
            }

            if (!_kojiTook)
            {
                var name = MissName(miss ?? "koji-portal:no-answer");
                _koji = "walk:" + name["koji-portal:".Length..];
                Context.Log.Warn("journey", string.Create(CultureInfo.InvariantCulture, $"[live {StationName}] koji_portal: ground={ground.Key} side={BuffBotPortalWire.SideWord(side)} asks={asks} result={_koji} s={S.Clock.Now - started:0}: no portal; the ground's own way in from here (route {_plan!.RouteKey})"));
                Say(AutopilotPlain.KojiPortalWalks(ground.Name, name));
                yield break;
            }

            foreach (var h in Until(() => S.State.Self.Travel == SelfTravel.Present && S.State.Self.Position is not null, PresentSeconds))
            {
                yield return h;
            }

            var at = S.State.Self.Position;
            var landblock = at is { } a ? a.CellId >> 16 : 0;
            var refused = S.State.Self.Travel != SelfTravel.Present ? $"she was not present within {PresentSeconds:0} s of the teleport (travel {S.State.Self.Travel})" : KojiPortalRule.ArrivalRefusal(landblock, ground, Context.Routes);
            if (refused is not null)
            {
                _koji = "wrong-landblock";
                Context.Log.Warn("journey", $"[live {StationName}] koji_portal: {KojiPortalRule.WrongLandblock}: check after: {refused}; the way is planned from where she stands");
                Say(AutopilotPlain.KojiPortalWrongPlace(ground.Name));
            }
            else
            {
                _koji = KojiPortalRule.Taken;
                Say(AutopilotPlain.KojiPortalTaken(portal ?? ground.Name, ground.Name));
            }

            Log(string.Create(CultureInfo.InvariantCulture, $"koji_portal: ground={ground.Key} side={BuffBotPortalWire.SideWord(side)} asks={asks} result={_koji} cell=0x{at?.CellId ?? 0:X8} s={S.Clock.Now - started:0}"));
            foreach (var h in Pause(2))
            {
                yield return h;
            }
        }

        /// <summary>One ask: the bot found, walked to, told; his answer read; his gateway found and used. Every way it ends short throws its <c>koji-portal:</c> name, which <see cref="KojiPortal"/> reads.</summary>
        private IEnumerable<ActionHandle?> KojiAsk(BuffBotPortalSide side, int ask, Action<string> named)
        {
            foreach (var h in Until(() => BuffBotRule.FindBot(S.State, out _, out var real) && real, BuffBotStation.FindSeconds))
            {
                yield return h;
            }

            if (!BuffBotRule.FindBot(S.State, out var bot, out var isReal) || !isReal || !S.State.Objects.TryGet(bot, out var botObject) || botObject.Position is not { } botAt)
            {
                Miss("koji-portal:absent", $"{BuffBotWire.Name} (a player of that name on landblock 0x{BuffBotWire.Landblock:X4}) is not in view within {BuffBotStation.FindSeconds:0} s; the stand-in opens no portal");
                yield break;
            }

            var travelMark = TravelMark;
            var off = MetresBetween(S.State.Self.Position!.Value, botAt);
            Log(string.Create(CultureInfo.InvariantCulture, $"koji_portal: ask {ask}: {BuffBotWire.Name} 0x{bot:X8} stands in cell 0x{botAt.CellId:X8} ({botAt.Origin.X:0.#}, {botAt.Origin.Y:0.#}), {off:0.0} m from her"));
            if (!(off <= BuffBotWire.ReachMetres))
            {
                string? walk = null;
                foreach (var h in Catching(Go(new TravelRequest(Destination("koji", botAt.CellId, botAt.Origin), TravelPurpose.Vendor, bot, BuffBotWire.ReachMetres), "to Koji for a portal"), f => walk = f))
                {
                    yield return h;
                }

                if (walk is not null && !TeleportSince(travelMark))
                {
                    Miss("koji-portal:walk", walk);
                }
            }

            if (TeleportSince(travelMark))
            {
                _kojiTook = true; // a gateway already standing took her on her walk: the arrival decides
                Log("koji_portal: a teleport during the walk to him: a gateway of his took her on touch");
                yield break;
            }

            var said = S.State.Chat.Total;
            var tell = S.Actions.Tell(BuffBotWire.Name, BuffBotPortalWire.Ask(side), ActionSource.Automation);
            var told = S.Clock.Now;
            foreach (var h in Until(() => tell.IsCompleted, BuffBotStation.TellSeconds))
            {
                yield return h;
            }

            if (tell.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
            {
                Miss("koji-portal:tell-refused", $"'{BuffBotPortalWire.Ask(side)}' told to {BuffBotWire.Name} was not echoed by the server ({Describe(tell)})");
            }

            Log($"koji_portal: told '{BuffBotPortalWire.Ask(side)}': the server echoed it; his answer is read, at most {KojiPortalRule.AnswerSeconds:0} s (longer after a busy or away line)");
            var answer = default(KojiAnswer);
            foreach (var h in Until(
                () =>
                {
                    answer = KojiPortalRule.Read(BuffBotRule.BotSaid(S.State.Chat, said), side);
                    return answer.Kind != KojiAnswerKind.None || TeleportSince(travelMark) || S.Clock.Now - told >= KojiPortalRule.AnswerBound(answer);
                },
                KojiPortalRule.MaxAnswerSeconds))
            {
                yield return h;
            }

            if (TeleportSince(travelMark))
            {
                _kojiTook = true; // his gateway opened where she stands and took her on touch
                Log("koji_portal: a teleport before his answer was read: his gateway took her on touch");
                yield break;
            }

            switch (answer.Kind)
            {
                case KojiAnswerKind.Refused:
                    Miss("koji-portal:refused:" + KojiPortalRule.RefusalWord(answer.Refusal!.Value), $"he answered: {answer.Text}");
                    break;
                case KojiAnswerKind.None:
                    Miss("koji-portal:no-answer", string.Create(CultureInfo.InvariantCulture, $"no answer within {S.Clock.Now - told:0} s of the tell{(answer.Busy ? " (he said he was busy)" : string.Empty)}{(answer.Away ? " (he said he was away)" : string.Empty)}"));
                    break;
            }

            named(answer.Name!);
            Log(string.Create(CultureInfo.InvariantCulture, $"koji_portal: he answered {S.Clock.Now - told:0.0} s after the tell: the portal to {answer.Name} stands to his {BuffBotPortalWire.SideWord(side)} for {answer.Seconds} s"));

            var gateway = 0u;
            foreach (var h in Until(() => (gateway = FindGateway(botAt)) != 0 || TeleportSince(travelMark), KojiPortalRule.GatewaySeconds))
            {
                yield return h;
            }

            if (TeleportSince(travelMark))
            {
                _kojiTook = true;
                Log("koji_portal: a teleport while his gateway was looked for: it took her on touch");
                yield break;
            }

            if (gateway == 0 || !S.State.Objects.TryGet(gateway, out var gate) || gate.Position is not { } gateAt)
            {
                Miss("koji-portal:no-gateway", string.Create(CultureInfo.InvariantCulture, $"no object of weenie {KojiPortalRule.GatewayWcid} within {KojiPortalRule.GatewayFindMetres:0} m of him within {KojiPortalRule.GatewaySeconds:0} s of his answer"));
                yield break;
            }

            Log(string.Create(CultureInfo.InvariantCulture, $"koji_portal: his gateway 0x{gateway:X8} stands in cell 0x{gateAt.CellId:X8} ({gateAt.Origin.X:0.#}, {gateAt.Origin.Y:0.#}), {MetresBetween(botAt, gateAt):0.0} m from him"));
            string? seek = null;
            foreach (var h in Catching(Go(new TravelRequest(Destination("koji-gateway", gateAt.CellId, gateAt.Origin), TravelPurpose.Seek, gateway, DenTravelStation.PortalRangeMetres), "to Koji's gateway"), f => seek = f))
            {
                yield return h;
            }

            if (TeleportSince(travelMark))
            {
                _kojiTook = true;
                Log("koji_portal: his gateway took her on touch during the walk to it");
                yield break;
            }

            if (seek is not null)
            {
                Miss("koji-portal:walk", seek);
            }

            foreach (var h in PeaceNow())
            {
                yield return h;
            }

            var mark = ChatMark;
            var use = S.Actions.Use(gateway, ActionSource.Automation);
            Log($"koji_portal: use his gateway 0x{gateway:X8}");
            foreach (var h in Until(() => TeleportSince(travelMark) || WeenieErrorsSince(mark).Any(e => e != ITeleported), HopUseSeconds))
            {
                yield return h;
            }

            if (TeleportSince(travelMark))
            {
                _kojiTook = true;
                yield break;
            }

            var refusal = WeenieErrorsSince(mark).FirstOrDefault(e => e != ITeleported);
            if (refusal is 0x04AB or 0x04AC)
            {
                Miss("koji-portal:gate", $"the server refused the Use: {Named(refusal)} (his gateway carries the tied portal's level bounds: ACE HandleCastSpell_PortalSummon)");
            }

            Miss("koji-portal:no-teleport", string.Create(CultureInfo.InvariantCulture, $"no teleport within {HopUseSeconds:0} s of the Use ({(refusal != 0 ? Named(refusal) : Describe(use))}; the gateway's own refusal, if any, is named)"));
        }

        /// <summary>The gateway nearest the bot within <see cref="KojiPortalRule.GatewayFindMetres"/>, or 0.</summary>
        private uint FindGateway(CellFrame bot)
        {
            var best = 0u;
            var bestMetres = KojiPortalRule.GatewayFindMetres;
            foreach (var o in S.State.Objects.All)
            {
                if (o.Weenie.WeenieClassId != KojiPortalRule.GatewayWcid || o.Position is not { } at || at.CellId >> 16 != bot.CellId >> 16)
                {
                    continue;
                }

                var metres = Vector2.Distance(new Vector2(at.Origin.X, at.Origin.Y), new Vector2(bot.Origin.X, bot.Origin.Y));
                if (metres <= bestMetres)
                {
                    (best, bestMetres) = (o.Guid, metres);
                }
            }

            return best;
        }

        /// <summary>An ask's failure: thrown, never through <see cref="TravelLeg.Fail"/>, so the station's own failure name stays unset.</summary>
        private static void Miss(string name, string detail) => throw new InvalidOperationException(name + ": " + detail);

        /// <summary>The failure's name: the text up to its first <c>": "</c>.</summary>
        private static string MissName(string miss)
        {
            var at = miss.IndexOf(": ", StringComparison.Ordinal);
            return at < 0 ? miss : miss[..at];
        }
    }
}
