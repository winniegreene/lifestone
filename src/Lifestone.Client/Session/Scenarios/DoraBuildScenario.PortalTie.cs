using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Her Primary Portal Tie before a hop (docs/session.md section 219, "Her portal tie").</summary>
public sealed partial class DoraBuildScenario
{
    private bool _ptieDone;
    private DoraPortalTiePlan _ptiePlan;
    private bool _ptiePlaced;
    private bool _ptieTransit;
    private double? _ptieTransitSince;
    private double? _ptieArrivedAt;
    private bool _ptieMagic;
    private bool _ptiePeace;
    private string _ptieAct = string.Empty;
    private CastAttempt? _ptie;
    private CastEnd? _ptieEnd;
    private long _ptieMark = -1;
    private int _ptieCasts;
    private ToolHandle<VitalsResult>? _ptieFill;
    private int _ptieFills;
    private double _ptieFilledAt;
    private double _ptieEndedAt;
    private string? _ptieLogged;
    private string _ptied = "no";

    private void ResetPortalTie()
    {
        (_ptieDone, _ptiePlan, _ptiePlaced, _ptieTransit, _ptieTransitSince, _ptieArrivedAt, _ptieMagic, _ptiePeace) = (false, default, false, false, null, null, false, false);
        (_ptie, _ptieEnd, _ptieMark, _ptieCasts, _ptieFill, _ptieFills, _ptieLogged, _ptied) = (null, null, -1, 0, null, 0, null, "no");
    }

    /// <summary>The decision before the start check (<see cref="DoraBuild.PortalTieOf"/>): the stage <c>portal-tie</c>, a skip logged by its reason (<c>ptied=skipped</c>), or a refusal by name.</summary>
    private ScenarioStatus StartPortalTie(IGameSessionView session)
    {
        var state = session.State;
        if (_hop is not null && !state.Policy.Role.CastsInTheField)
        {
            _ptieDone = true;
            _ptied = "skipped";
            _log.Warn(DoraBuild.LogCategory, $"portal tie: skipped: {state.Policy.Role.Title} casts none");
            return ScenarioStatus.Running;
        }

        var book = state.Self.Spellbook;
        _ptiePlan = DoraBuild.PortalTieOf(_hop, _hop?.Portal is { } p && book.Knows(p.TieSpell), _hop?.Portal is { } r && book.Knows(r.RecallSpell), state.Self.Qualities.Level);
        if (_ptiePlan.Refused)
        {
            return Fail("portal tie: " + _ptiePlan.Why);
        }

        if (_ptiePlan.Portal is null)
        {
            _ptieDone = true;
            _ptied = "skipped";
            _log.Info(DoraBuild.LogCategory, "portal tie: skipped: " + _ptiePlan.Why);
            return ScenarioStatus.Running;
        }

        _log.Info(DoraBuild.LogCategory, "portal tie: " + _ptiePlan.Why);
        return Go(session, "portal-tie");
    }

    /// <summary>
    /// Her Primary Portal Tie, check, act, check (<see cref="DoraBuild.PortalTieNext"/>): the mod's place at the portal's tie point, its transit waited out as the bind's, the magic mode, the tie cast at the portal through the cast
    /// policy as her Lifestone Tie is, and ACE's line that it linked; then the peace mode and the grant steps once more, which put back the component the cast burned. A tie that does not link fails the build by name.
    /// </summary>
    private ScenarioStatus PortalTie(IGameSessionView session, double now)
    {
        var state = session.State;
        var portal = _ptiePlan.Portal!;
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("portal tie: " + _ptieAct, outcome);
            }

            _wait.Reset();
        }

        if (_ptiePeace)
        {
            _ptieDone = true;
            return Go(session, "kit");
        }

        if (!_ptiePlaced)
        {
            _ptiePlaced = true;
            _ptieAct = "the place at the portal's tie point";
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"portal tie: place at the tie point of the portal of '{_hop!.Key}', cell 0x{portal.FrontCell:X8}"));
            _pending = session.Tools.Place(new TeleportDestination(_hop.Name + " portal", [], new WorldLocation(_hop.Name + " portal", new CellPosition(portal.FrontCell, portal.Front), true, 0), "the ground profile's portal tie point"), ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (state.Self.Travel != SelfTravel.Present || state.Self.Position is not { } here)
        {
            _ptieTransit = true;
            return Waiting(session, "she is not standing in the world after the place at the portal (travel " + state.Self.Travel + ")");
        }

        // The place's confirmation comes before her portal space (the bind's own wait, live 2026-11-30 14:50:42 UTC); a place that never leaves Present goes on after the settle bound, by name.
        if (!_ptieTransit)
        {
            _ptieTransitSince ??= now;
            if (now - _ptieTransitSince.Value < SettleSeconds)
            {
                return ScenarioStatus.Running;
            }

            _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"portal tie: the place showed no portal space within {SettleSeconds:0} s; the tie is cast where she stands (cell 0x{here.CellId:X8})"));
            _ptieTransit = true;
        }

        if (_ptieArrivedAt is null)
        {
            _ptieArrivedAt = now;
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"portal tie: she stands in cell 0x{here.CellId:X8}"));
        }

        if (!_ptieMagic)
        {
            _ptieMagic = true;
            _ptieAct = "the magic mode";
            _pending = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (_ptie is { } attempt && _ptieEnd == CastEnd.Running && (_ptieEnd = attempt.Step(now)) != CastEnd.Running)
        {
            _ptieEndedAt = now;
        }

        if (_ptieFill is { } fill)
        {
            if (fill.Outcome is not { } filled)
            {
                return ScenarioStatus.Running;
            }

            _ptieFill = null;
            if (filled.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("portal tie: the mod's vitals", filled);
            }

            _ptieFilledAt = now;
            _log.Info(DoraBuild.LogCategory, "portal tie: the server set her vitals: " + (fill.Result is { } r ? DoraBuild.VitalsText(r.After, r.Max) + "; before " + DoraBuild.VitalsText(r.Before, r.Max) : "no result"));
        }

        var found = FindPortal(state, portal);
        uint? mana = state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var held, out _) ? held : null;
        var need = _spells.TryGetValue(portal.TieSpell, out var info) ? GearCasts.ManaCeiling(info, state.Self.Inventory.Equipped.Count) : 0;
        var step = DoraBuild.PortalTieNext(
            portal, found, now - _ptieArrivedAt.Value, mana, need, _ptieEnd, _ptieMark >= 0 && SaidSince(state, _ptieMark, PortalTieLeg.LinkedText), _ptieCasts, _ptieFills, now - _ptieFilledAt, now - _ptieEndedAt);
        if (_ptieLogged != step.Why)
        {
            _ptieLogged = step.Why;
            _log.Info(DoraBuild.LogCategory, "portal tie: " + step.Why);
        }

        switch (step.Kind)
        {
            case DoraTieKind.Fill:
                _ptieFills++;
                _sent.Add("vitals");
                _ptieFill = session.Tools.FillVitals(ActionSource.Host);
                return ScenarioStatus.Running;
            case DoraTieKind.Cast:
                if (_ptieMark < 0)
                {
                    _ptieMark = state.Chat.Total; // the line is read from the first cast on, so a late one still counts after the recovery
                }

                _ptieCasts++;
                _ptie = new CastAttempt(session.Actions, state, _log, _spells);
                _ptieEnd = _ptie.Start(new CastRequest { Levels = [portal.TieSpell], Rules = CastRules.Travel(RecallHome.MaxFizzles), Purpose = "portal tie", Target = found }, now);
                _ptieEndedAt = now;
                return ScenarioStatus.Running;
            case DoraTieKind.Tied:
                _ptied = "yes";
                _ptiePeace = true;
                _ptieAct = "the peace mode";
                _pending = session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host);
                return ScenarioStatus.Running;
            case DoraTieKind.Unlinked:
                _ptied = "no";
                return Fail(DoraBuild.PortalTieFault(step, _hop!.Key)!);
            default:
                return ScenarioStatus.Running;
        }
    }

    /// <summary>The portal's object near her: by the profile's guid, else by its weenie (the build's first tie's own search, <see cref="PortalTieLeg"/>); 0 when neither is in sight.</summary>
    private static uint FindPortal(GameState state, GroundPortal portal)
    {
        if (portal.Guid != 0 && state.Objects.TryGet(portal.Guid, out _))
        {
            return portal.Guid;
        }

        foreach (var o in state.Objects.All)
        {
            if (o.Weenie.WeenieClassId == portal.Wcid)
            {
                return o.Guid;
            }
        }

        return 0;
    }
}
