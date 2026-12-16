using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The dial's feed of the autopilot HUD (docs/session.md section 212): the dial's plain words and the session's numbers, read on the game thread.</summary>
/// <param name="logic">The dial.</param>
/// <param name="session">The session now, or null before login.</param>
public sealed class AutopilotHudFeed(AutopilotHostLogic logic, Func<IGameSessionView?> session) : IAutopilotHudFeed
{
    /// <summary>The story lines read for a refresh; the window shows as many as fit.</summary>
    public const int StoryRead = 24;

    private readonly List<string> _rares = [];
    private IGameSessionView? _watched;
    private IDisposable? _chat;

    /// <inheritdoc/>
    public AutopilotMode Mode => logic.Mode;

    /// <inheritdoc/>
    public long StoryVersion => logic.Story.Version;

    /// <inheritdoc/>
    public event Action? Changed
    {
        add => logic.Changed += value;
        remove => logic.Changed -= value;
    }

    /// <inheritdoc/>
    public AutopilotHudInput Read()
    {
        var now = session();
        Watch(now);
        return Gather(logic, now) with { Rares = [.. _rares] };
    }

    /// <inheritdoc/>
    public void DismissRares() => _rares.Clear();

    /// <summary>Hears the chat of the session now: a rare find is kept until it is clicked away, read or not.</summary>
    private void Watch(IGameSessionView? now)
    {
        if (ReferenceEquals(now, _watched))
        {
            return;
        }

        _chat?.Dispose();
        _watched = now;
        _chat = now?.Events.Subscribe<ChatReceived>((in ChatReceived e) =>
        {
            if (RareItems.Discovery(e.Line, now.State.Self.Name) is { } rare)
            {
                _rares.Add(rare);
            }
        });
    }

    /// <summary>Reads the HUD's input from the dial and the session. Allocates: the HUD calls it at most once a second and on a change.</summary>
    /// <param name="logic">The dial.</param>
    /// <param name="session">The session, or null before login.</param>
    public static AutopilotHudInput Gather(AutopilotHostLogic logic, IGameSessionView? session)
    {
        ArgumentNullException.ThrowIfNull(logic);
        var scenario = logic.Scenario;
        string? targetName = null;
        float? targetHealth = null;
        string? spellName = null;
        var attackers = 0;
        var level = 0;
        long? xpToNext = null;
        HudProgress? progress = null;
        if (session is not null)
        {
            var q = session.State.Self.Qualities;
            if (q.TryGetInt(PlayerQualities.LevelProperty, out var l))
            {
                level = l;
                xpToNext = SteerPicture.XpToNext(session.XpTable?.CharacterLevelXpList, l, q.TotalExperience);
            }

            var fight = scenario?.CurrentRun switch
            {
                IStationInner { Scenario: FightScenario inner } => inner,
                _ => null,
            };
            if (fight is { Fighting: true, Target: not 0 } && session.State.Objects.TryGet(fight.Target, out var target))
            {
                targetName = target.Name;
                targetHealth = target.Health;
                spellName = fight.SpellId is not 0 and var spell ? session.Spell(spell)?.Name : null;
            }

            attackers = SteerPicture.AttackersOnHer(session); // the one threat board's query, as status.json's threat.attackers
            progress = logic.PlainProgress(session);
        }

        var story = logic.Story;
        var lines = new StoryEntry[Math.Min(StoryRead, story.Count)];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = story.Back(i);
        }

        var next = logic.PlainNext(out var supplies);
        return new AutopilotHudInput(
            logic.Mode,
            scenario?.Plain ?? new PlainNow("Waiting to start.", "The autopilot is not running.", null),
            targetName,
            targetHealth,
            next,
            logic.Options.Level,
            level,
            xpToNext,
            lines,
            session?.Clock.Now ?? 0,
            scenario?.PlainSince,
            supplies,
            progress,
            spellName,
            attackers);
    }
}
