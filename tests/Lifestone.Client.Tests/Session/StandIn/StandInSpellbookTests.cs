using System.Collections.Immutable;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail gap S09: the stand-in answers the spellbook's sends as ACE's <c>Player_Spells.cs</c> handlers do (<c>StandInWorld.Spellbook.cs</c>). A known spell's removal is answered by GameEvent 0x01A8 after the stand-in's delay
/// and an unknown one (or one already removed) by nothing; what the character stored rides the next visit's description (the removed spells out, the filter word, the desired table), and a spell learned again is known again.
/// </summary>
public sealed class StandInSpellbookTests
{
    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
            var visit = new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0 };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
                },
                _time,
                new RecordingLogSink());
            Server = StandInSessions.Server(Session.Reducer);
            Run(3.0);
        }

        public GameSession Session { get; }

        public StandInServer Server { get; }

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

        public Spellbook Book => Session.State.Self.Spellbook;

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public void Learn(params uint[] ids)
        {
            var learn = Session.Tools.LearnSpells(ids, ActionSource.Host);
            Run(1.0);
            Assert.True(learn.IsCompleted);
        }

        public int Answers(string code) => World.AnswerLog.Count(a => a == code);

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void A_known_spells_removal_is_answered_with_01A8_and_an_unknown_or_repeated_one_with_nothing()
    {
        using var rig = new Rig();
        rig.Learn(2, 3);
        Assert.True(rig.Book.Knows(2));

        rig.Session.Actions.RemoveSpell(2, ActionSource.Ui);
        rig.Session.Actions.RemoveSpell(2, ActionSource.Ui); // before the answer: ACE's TryRemoveKnownSpell has already failed for it
        rig.Session.Actions.RemoveSpell(77, ActionSource.Ui); // never known
        rig.Run(1.0);
        Assert.Equal(1, rig.Answers("01A8"));
        Assert.False(rig.Book.Knows(2));
        Assert.True(rig.Book.Knows(3));
        Assert.Equal([2u, 2u, 77u], rig.Server.SpellbookSends.Where(s => s.Type == GameActionTypes.RemoveSpell).Select(s => s.First));
    }

    [Fact]
    public void The_filter_word_the_desired_table_and_the_removal_ride_the_next_visits_description()
    {
        using var rig = new Rig();
        rig.Learn(2, 3);
        rig.Session.Actions.RemoveSpell(3, ActionSource.Ui);
        rig.Session.Actions.SetSpellbookFilters(0x3FF7, ActionSource.Ui);
        rig.Session.Actions.SetDesiredComponentLevel(691, 75, ActionSource.Ui); // Lead Scarab and Iron Scarab, pinned spell components (ComponentWeenies)
        rig.Session.Actions.SetDesiredComponentLevel(689, 10, ActionSource.Ui);
        rig.Session.Actions.SetDesiredComponentLevel(689, 0, ActionSource.Ui); // 0 removes, as ACE's TryRemoveFillComponent
        rig.Session.Actions.SetDesiredComponentLevel(1, 5, ActionSource.Ui); // not a component: ACE warns and drops it
        rig.Run(1.0);

        var next = rig.World.WithSpellbookKept(new PlayerDescriptionMsg
        {
            Spells = ImmutableDictionary<uint, float>.Empty.Add(2, 2f).Add(3, 2f),
            SpellbookFilters = 0x3FFF,
            DesiredComponents = [new DesiredComponentDesc(689, 40)],
        });
        Assert.Equal([2u], next.Spells!.Keys);
        Assert.Equal(0x3FF7u, next.SpellbookFilters);
        Assert.Equal([new DesiredComponentDesc(691, 75)], next.DesiredComponents.ToArray());

        // A spell learned again is no longer a kept removal.
        rig.Learn(3);
        var again = rig.World.WithSpellbookKept(new PlayerDescriptionMsg { Spells = ImmutableDictionary<uint, float>.Empty.Add(2, 2f).Add(3, 2f) });
        Assert.Equal([2u, 3u], again.Spells!.Keys.Order());
    }

    [Fact]
    public void A_learned_spell_is_in_the_reconnects_description_and_a_removed_one_is_not()
    {
        using var rig = new Rig();
        rig.Learn(2, 3);
        rig.Session.Actions.RemoveSpell(3, ActionSource.Ui);
        rig.Run(1.0);
        Assert.False(rig.Book.Knows(3));

        // The reconnect builds a new world, which knows nothing the tool taught: the description carries what ACE's database kept.
        rig.Session.Reconnect();
        rig.Run(5.0);
        Assert.True(rig.Book.IsKnown);
        Assert.True(rig.Book.Knows(2));
        Assert.False(rig.Book.Knows(3));
        var description = rig.World.WithSpellbookKept(new PlayerDescriptionMsg());
        Assert.Equal(2.0f, description.Spells[2]); // LearnSpellWithNetworking's probability (BiotaExtensions.GetOrAddKnownSpell)
        Assert.False(description.Spells.ContainsKey(3));
    }

    [Fact]
    public void A_spell_kept_from_an_earlier_visit_is_known_to_the_learn_tool_and_is_not_sent_again()
    {
        using var rig = new Rig();
        rig.Learn(2);
        rig.Session.Reconnect();
        rig.Run(5.0);
        Assert.True(rig.Book.Knows(2));

        // The mod's SpellVerb classifies by ACE's SpellIsKnown, which reads the whole saved book, and calls LearnSpellWithNetworking (the 0x02C1 send) only for a spell it does not know.
        var again = rig.Session.Tools.LearnSpells([2u, 3u], ActionSource.Host);
        rig.Run(1.0);
        Assert.True(again.IsCompleted);
        Assert.Equal([SpellOutcomeKind.Known, SpellOutcomeKind.Learned], again.Result!.Spells.Select(s => s.Outcome));
        Assert.Equal(1, rig.Answers("02C1"));
    }
}
