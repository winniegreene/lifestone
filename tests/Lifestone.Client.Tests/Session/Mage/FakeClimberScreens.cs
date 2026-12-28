using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Hosting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The screens' fake: the list's select and delete and the summary page's Finish act as the real clicks end (the delete and the create through the server, and the client entering with the new character at once).</summary>
internal sealed class FakeClimberScreens(Func<IGameSessionView> session, MageTemplate.ClimberCreationPlan plan, CharacterPolicy policy) : IClimberScreens
{
    private string? _selected;

    public List<string> Calls { get; } = [];

    public ClimberChargenPlan? Opened { get; private set; }

    public string? RefuseWith { get; set; }

    public ScreenOp SelectCharacter(string name)
    {
        Calls.Add("select");
        _selected = name;
        return ScreenOp.Completed();
    }

    public ScreenOp DeleteSelected()
    {
        Calls.Add("delete");
        var s = session();
        var slot = s.State.Characters.Entries.First(c => string.Equals(c.Name, _selected, StringComparison.OrdinalIgnoreCase) && !c.PendingDeletion);
        var handle = s.Actions.DeleteCharacter(slot.Guid, ActionSource.Ui);
        return new ScreenFrameOp(op => Await(op, handle, () => s.State.Characters.Entries.Any(c => c.Guid == slot.Guid && c.PendingDeletion)));
    }

    public ScreenOp OpenCharGenAs(ClimberChargenPlan chargen)
    {
        Calls.Add("chargen");
        Opened = chargen;
        return ScreenOp.Completed();
    }

    public ScreenOp Finish(string name)
    {
        Calls.Add("finish");
        if (RefuseWith is { } text)
        {
            return ScreenOp.Completed(text);
        }

        var s = session();
        var create = s.Actions.CreateCharacter(MageTemplate.ClimberCreationIntent(name, HeadlessCharacterTests.StandInClasses(), plan, policy), ActionSource.Ui); // what the summary page holds (ClimberChargenDriverTests)
        return new ScreenFrameOp(op => FinishSteps(op, s, create, name));
    }

    private static IEnumerable<object?> Await(ScreenFrameOp op, ActionHandle handle, Func<bool> listed)
    {
        yield return new ScreenFrameOp.Until(() => handle.IsCompleted, 30, "the delete's answer");
        if (handle.Outcome?.Kind != ActionOutcomeKind.Confirmed)
        {
            op.Abort("the delete: " + handle.Outcome?.Kind);
            yield break;
        }

        yield return new ScreenFrameOp.Until(listed, 30, "the list to show it pending");
        op.Succeed();
    }

    private static IEnumerable<object?> FinishSteps(ScreenFrameOp op, IGameSessionView s, ActionHandle create, string name)
    {
        yield return new ScreenFrameOp.Until(() => create.IsCompleted, 30, "the create's answer");
        if (create.Outcome?.Kind != ActionOutcomeKind.Confirmed)
        {
            op.Succeed("the create was refused: " + create.Outcome?.Kind);
            yield break;
        }

        yield return new ScreenFrameOp.Until(() => s.State.Characters.Entries.Any(c => c.Name == name && !c.PendingDeletion), 30, "the new character in the list");
        s.Actions.EnterWorld(s.State.Characters.Entries.First(c => c.Name == name && !c.PendingDeletion).Guid, ActionSource.Ui); // character creation logs the new character in at once
        op.Succeed();
    }
}

/// <summary>The game's own login, which the on-screen run waits for (the headless runner sends none itself).</summary>
internal sealed class HostLogin(IScenario inner) : IScenario
{
    private ActionHandle? _login;

    public string Name => inner.Name;

    public string Stage => _login is { Outcome.Kind: ActionOutcomeKind.Confirmed } ? inner.Stage : "host-login";

    public string? Failure => inner.Failure ?? (_login is { Outcome: { } o } && o.Kind != ActionOutcomeKind.Confirmed ? "the host's login: " + o.Kind : null);

    public double? WhereMaxMetres => null;

    public long Unmatched => 0;

    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        if (_login is null)
        {
            _login = session.Actions.Login(ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (_login.Outcome is not { } outcome)
        {
            return ScenarioStatus.Running;
        }

        return outcome.Kind == ActionOutcomeKind.Confirmed ? inner.Step(session, now) : ScenarioStatus.Failed;
    }
}
