using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Net.Session;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S15, the stand-in's titles (<c>StandInWorld.Titles.cs</c>): a visit's placeholder table arrives after the PlayerDescription as ACE's GameEvent 0x0029, and a set-display through the
/// real Action API is ACE's <c>AddTitle(title, true)</c> (the 0x002B), read back through the read model.
/// </summary>
public sealed class StandInTitlesTests
{
    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig(bool titles = true)
        {
            Log = new RecordingLogSink();
            var visit = new StandInVisit
            {
                EnterAfter = 0.2,
                UnhideAfter = 1.0,
                Stats = new StandInPlayerStats { Level = 40, Gender = 2, HeritageGroup = 3 },
                Titles = titles ? StandInTitles.Placeholders : null,
            };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
                },
                _time,
                Log);
            Run(3.0);
        }

        public RecordingLogSink Log { get; }

        public GameSession Session { get; }

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void The_visit_s_placeholder_titles_and_the_gender_and_heritage_arrive_at_world_entry()
    {
        using var rig = new Rig();

        Assert.Equal(SessionPhase.InWorld, rig.Session.State.Phase);
        Assert.True(rig.Session.State.Titles.IsKnown);
        Assert.Equal(StandInTitles.Placeholders.Display, rig.Session.State.Titles.DisplayTitle);
        Assert.Equal(StandInTitles.Placeholders.Ids, rig.Session.State.Titles.Titles);
        Assert.Contains("0029", rig.World.AnswerLog);
        Assert.Single(rig.Log.Entries, e => e.Message.Contains("TODO(s15-standin-titles)", StringComparison.Ordinal));
        Assert.Equal(2, rig.Session.State.Self.Qualities.Ints[113]);
        Assert.Equal(3, rig.Session.State.Self.Qualities.Ints[188]);
    }

    [Fact]
    public void A_set_display_is_answered_with_ACE_s_update_and_a_visit_without_titles_sends_no_table()
    {
        using var rig = new Rig();
        var set = rig.Session.Actions.SetDisplayTitle(14, ActionSource.Ui);
        rig.Run(1.0);

        Assert.Equal([14u], rig.World.TitleSets);
        Assert.Equal(ActionOutcomeKind.Confirmed, set.Outcome!.Value.Kind);
        Assert.Equal(14u, rig.Session.State.Titles.DisplayTitle);
        Assert.Contains("002B", rig.World.AnswerLog);

        using var none = new Rig(titles: false);
        Assert.False(none.Session.State.Titles.IsKnown);
        Assert.DoesNotContain("0029", none.World.AnswerLog);
    }

    [Fact]
    public void The_stand_in_answers_an_unheld_title_as_ACE_grants_it_and_the_display_title_not_at_all()
    {
        using var rig = new Rig();
        var before = rig.World.AnswerLog.Count(static a => a == "002B");
        rig.World.SetDisplayTitle(1); // the display title already: ACE's AddTitle sends nothing
        rig.Run(1.0);
        Assert.Equal(before, rig.World.AnswerLog.Count(static a => a == "002B"));

        rig.World.SetDisplayTitle(7); // straight to the stand-in (the Action API refuses it): ACE adds it, displays it and says so
        rig.Run(1.0);
        Assert.Equal(7u, rig.Session.State.Titles.DisplayTitle);
        Assert.Equal(7u, rig.Session.State.Titles.Titles[0]);
    }
}
