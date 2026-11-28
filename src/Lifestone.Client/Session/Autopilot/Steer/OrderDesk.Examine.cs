using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Autopilot.Steer;

// The examine sheet's arguments and its appraisal on request (docs/autopilot-steer-contract.md, "The doll and examine sheets").
public sealed partial class OrderDesk
{
    /// <summary>The examine section's arguments.</summary>
    private const string GuidArg = "guid", AppraiseArg = "appraise";

    /// <summary>Why a sheet order's <c>guid</c> and <c>appraise</c> are refused, or null when they stand: only the examine section takes them, and it needs a guid of an item she holds and the game's examination window.</summary>
    private (string Name, string Detail)? ExamineRefusal(SteerOrder order, string section, IGameSessionView session)
    {
        if (section != SteerPicture.ExamineSection)
        {
            return HasArg(order, GuidArg) || HasArg(order, AppraiseArg) ? ("bad-args", "guid and appraise are the examine section's arguments") : null;
        }

        if (!order.ArgBool(AppraiseArg, out var appraise))
        {
            return ("bad-args", "appraise is true or false, or absent");
        }

        if (order.ArgText(GuidArg) is not { } text)
        {
            return ("no-guid", "the examine sheet needs the item's guid, as 0x80001234");
        }

        if (InstructionKinds.GuidArg(text) is not { } guid)
        {
            return ("bad-args", $"'{text}' is not a guid, as 0x80001234");
        }

        var state = session.State;
        if (!state.Objects.Contains(guid))
        {
            return ("unknown-item", $"the client holds no object {SteerJson.Guid(guid)}");
        }

        if (!state.Self.Inventory.Contains(guid))
        {
            return ("not-held", $"{SteerJson.Guid(guid)} is neither worn nor carried");
        }

        if (_dollUi?.ExamineWindow() is null)
        {
            return ("no-window", "the game's examination window is not built (no in-game screen)");
        }

        return appraise == true && _appraising is not null ? ("busy", $"the appraisal for order {_appraising.Value.Order.Id} is still awaited") : null;
    }

    private static bool HasArg(SteerOrder order, string name) => order.Args.ValueKind == JsonValueKind.Object && order.Args.TryGetProperty(name, out _);

    /// <summary>The examine order's item, or null for another section.</summary>
    private static uint? ExamineGuid(SteerOrder order) => order.ArgText("section") == SteerPicture.ExamineSection ? InstructionKinds.GuidArg(order.ArgText(GuidArg)) : null;

    /// <summary>
    /// <c>appraise: true</c>: the client's own appraise action (<see cref="IActionApi.Identify"/>, the examine window's), then one wait for its answer, bounded by the action's own timeout (<see cref="ActionPolicy.IdentifySeconds"/>);
    /// <see cref="TickAppraise"/> writes the sheet when the answer is in the client's appraisals.
    /// </summary>
    private SteerReport Appraise(SteerOrder order, IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        var guid = ExamineGuid(order)!.Value;
        var before = session.State.Appraisals.Sequence;
        var handle = session.Actions.Identify(guid, ActionSource.Host);
        if (handle.IsCompleted && handle.Result is null)
        {
            return Make(order, SteerState.Failed, "appraise-refused", handle.Outcome?.Detail ?? "the appraise action was not sent", session, logic, utc);
        }

        _appraising = (order, guid, handle, before, session.Clock.Now + ActionPolicy.IdentifySeconds);
        return Make(order, SteerState.Running, "appraising", string.Create(CultureInfo.InvariantCulture, $"asked the server about {SteerJson.Guid(guid)}; waiting at most {ActionPolicy.IdentifySeconds:0.#} s"), session, logic, utc);
    }

    /// <summary>The awaited appraisal, once a frame: the answer writes the sheet; none within the wait ends the order <c>appraise-timeout</c>.</summary>
    private void TickAppraise(IGameSessionView session, AutopilotHostLogic logic, DateTimeOffset utc)
    {
        if (_appraising is not { } waiting)
        {
            return;
        }

        var (order, guid, handle, before, until) = waiting;
        SteerReport report;
        if (handle.Result is { } result)
        {
            if (result.Kind == IdentifyResultKind.NotFound)
            {
                report = Make(order, SteerState.Failed, "unknown-item", $"the server knows no object {SteerJson.Guid(guid)}", session, logic, utc);
            }
            else if (!session.TryGetAppraisal(guid, out var appraisal) || appraisal.Sequence <= before)
            {
                report = Make(order, SteerState.Failed, "no-appraisal", $"the answer for {SteerJson.Guid(guid)} is not in the client's appraisals", session, logic, utc);
            }
            else
            {
                var path = SheetPath(SteerPicture.ExamineSection);
                _probedAt[SteerPicture.ExamineSection] = session.Clock.Now;
                var sheet = BuildSheet(SteerPicture.ExamineSection, session, logic, utc, guid: guid);
                _spool.Post(new SteerWrite(SteerWriteKind.Replace, path, sheet));
                report = Make(order, SteerState.Done, "sheet:" + SteerPicture.ExamineSection, path, session, logic, utc, string.Create(CultureInfo.InvariantCulture, $"{{\"chars\":{sheet.Length},\"appraised\":true}}"));
            }
        }
        else if (handle.IsCompleted || session.Clock.Now >= until)
        {
            var kind = handle.Outcome?.Kind;
            report = kind is ActionOutcomeKind.Refused or ActionOutcomeKind.NotImplemented
                ? Make(order, SteerState.Failed, "appraise-refused", handle.Outcome?.Detail ?? "the appraise action was refused", session, logic, utc)
                : Make(order, SteerState.Failed, "appraise-timeout", string.Create(CultureInfo.InvariantCulture, $"no appraisal of {SteerJson.Guid(guid)} came within {ActionPolicy.IdentifySeconds:0.#} s"), session, logic, utc);
        }
        else
        {
            return;
        }

        _appraising = null;
        _spool.Post(new SteerWrite(SteerWriteKind.Replace, $"outbox/{order.Id}.json", report.ToJson()));
        _events.Add("order", $"{order.Id} {order.Kind}: {report.State}:{report.Name}");
        _dirty = true;
    }
}
