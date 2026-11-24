using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The stand-in's tools carry their use rules (the key's ItemUseable and TargetType, ACE world weenie 291) and its base answer to a tool it does not know otherwise
/// (<c>StandInWorld.TargetUse.cs</c>, ACE <c>Player_Use.cs:42-56</c> and <c>RecipeManager.cs:59-73</c>), read back through the real Action API.
/// </summary>
public sealed class StandInTargetUseTests
{
    private const uint DyeWcid = 7977;

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
            var v = new StandInVisit
            {
                EnterAfter = 0.2,
                UnhideAfter = 1.0,
                Stats = new StandInPlayerStats { Level = 40 },
                Items = StandInServer.WithKey(new Dictionary<uint, StandInItemKind>(StandInItemKind.Default) { [DyeWcid] = new StandInItemKind("Vial of Hennacin Dye", null, Usable: 0x80008, TargetType: 0x400000) }), // ACE world weenie 7977 (SELECT 2026-11-22)
            };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h, new StandInCharacter("Stand-in Alpha"));
                    StandInSessions.PlayerVisits(h, v);
                    StandInSessions.AnswerWorld(h, v);
                },
                _time,
                new RecordingLogSink());
            Server = StandInSessions.Server(Session.Reducer);
            Run(3.0);
        }

        public GameSession Session { get; }

        public StandInServer Server { get; }

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public uint SpawnKey() => Spawn(StandInServer.KeyWcid);

        public uint Spawn(uint wcid)
        {
            var spawn = Session.Tools.SpawnItem(wcid, 1, ActionSource.Host);
            Run(2.0);
            Assert.True(spawn.IsCompleted, spawn.Summary);
            return spawn.Result!.Guid;
        }

        public IEnumerable<string> ChatText() => Enumerable.Range(0, Session.State.Chat.Count).Select(i => Session.State.Chat[i].Text);

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void The_stand_in_key_carries_a_real_keys_use_rules()
    {
        using var rig = new Rig();
        var key = rig.SpawnKey();
        Assert.True(rig.Session.State.Objects.TryGet(key, out var obj));
        Assert.Equal(0x200008u, obj.Weenie.Usable);
        Assert.Equal(0x280u, obj.Weenie.TargetType);
    }

    [Fact]
    public void A_tool_on_an_object_with_no_recipe_ends_on_aces_line_and_on_itself_on_the_itself_lines()
    {
        using var rig = new Rig();
        var dye = rig.Spawn(DyeWcid);
        var key = rig.SpawnKey();
        Assert.True(rig.Session.State.Objects.TryGet(dye, out var vial));
        Assert.Equal(0x80008u, vial.Weenie.Usable);

        var onKey = rig.Session.Actions.UseOnTarget(dye, key, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, onKey.Outcome!.Value.Kind);
        Assert.Contains(rig.ChatText(), static l => l == "The Vial of Hennacin Dye cannot be used on the Stand-in Key (placeholder).");

        var onItself = rig.Session.Actions.UseOnTarget(dye, dye, ActionSource.Ui);
        rig.Run(1.0);
        Assert.True(onItself.IsCompleted);
        Assert.Contains(rig.ChatText(), static l => l == "The Vial of Hennacin Dye cannot be combined with itself.");
        Assert.Contains(rig.ChatText(), static l => l == "You can't use the Vial of Hennacin Dye on itself.");
    }

    [Fact]
    public void A_missing_target_is_a_bare_UseDone()
    {
        using var rig = new Rig();
        var dye = rig.Spawn(DyeWcid);
        var lines = rig.Session.State.Chat.Count;
        var use = rig.Session.Actions.UseOnTarget(dye, 0x80000EEE, ActionSource.Ui);
        rig.Run(1.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, use.Outcome!.Value.Kind);
        Assert.Equal(lines, rig.Session.State.Chat.Count);
    }
}
