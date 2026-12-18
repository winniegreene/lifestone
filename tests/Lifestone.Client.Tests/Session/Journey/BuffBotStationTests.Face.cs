using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// Where she stands for the bot's round: she walks to within <see cref="BuffBotStation.StandMetres"/> of it and turns her body with the turn keys to face <see cref="BuffBotStation.FaceOffsetDegrees"/> to its left, so the camera
/// behind her shows it beside her. The rig's body turns while a turn key is held and draws nothing.
/// </summary>
public sealed partial class BuffBotStationTests
{
    /// <summary>The rig's turn rate, in degrees a second: test data, the size of one turn step at the rig's 0.25 s frame.</summary>
    private const float TurnDegreesPerSecond = 30;

    /// <summary>The rig's walk rate either way, in metres a second: test data, a quarter metre a 0.25 s frame, so a step released at the middle of the stand ends inside it.</summary>
    private const float WalkMetresPerSecond = 1;

    /// <summary>Her body as her client moves it, for the rig: its place is the state's, its heading its own, turned while a turn key is held.</summary>
    internal sealed class TurningBody : IPlayerMovementIntents
    {
        private uint _held;
        private uint _walk;
        private int _walkPresses;
        private CellFrame _at = new(BuffBotWire.Cell, new AcFrame(Vector3.Zero, Quaternion.Identity));
        private CellFrame? _placed;
        private Vector3 _walked;

        /// <summary>The first this many presses of a walk key move her nowhere (a step blocked).</summary>
        public int StuckPresses { get; set; }

        /// <summary>The walk keys pressed and released, in order: the command, and true for a press.</summary>
        public List<(uint Command, bool Start)> Walks { get; } = [];

        /// <summary>Puts her <paramref name="metres"/> south of <paramref name="bot"/>, facing it (north), as ACE's walk to a give's receiver leaves her.</summary>
        public void PlaceBy(CellFrame bot, float metres)
        {
            _placed = new CellFrame(bot.CellId, new AcFrame(bot.Origin - new Vector3(0, metres, 0), Quaternion.Identity));
            _walked = Vector3.Zero;
            Heading = 0;
            _at = _placed.Value;
        }

        /// <summary>Her heading, in compass degrees.</summary>
        public float Heading { get; private set; }

        /// <summary>The turn keys pressed and released, in order: the command, and true for a press.</summary>
        public List<(uint Command, bool Start)> Turns { get; } = [];

        public CellFrame Position => _at;

        public bool OnGround => true;

        public void Advance(GameState state, double seconds)
        {
            var sign = _held == MotionCommands.TurnRight ? 1 : _held == MotionCommands.TurnLeft ? -1 : 0;
            Heading = (((Heading + (sign * TurnDegreesPerSecond * (float)seconds)) % 360) + 360) % 360;
            var way = _walk == MotionCommands.WalkForward ? 1 : _walk == MotionCommands.WalkBackwards ? -1 : 0;
            if (way != 0 && _walkPresses > StuckPresses)
            {
                var rad = Heading * MathF.PI / 180;
                _walked += new Vector3(MathF.Sin(rad), MathF.Cos(rad), 0) * (way * WalkMetresPerSecond * (float)seconds); // compass heading: 0 north (+y), 90 east (+x)
            }

            var origin = _placed ?? (state.Self.Position is { } p ? p : _at);
            _at = new CellFrame(origin.CellId, new AcFrame(origin.Origin + _walked, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Heading * MathF.PI / 180)));
        }

        public void HandleCommand(uint command, bool start, float speed = 1)
        {
            if (command is MotionCommands.TurnRight or MotionCommands.TurnLeft)
            {
                Turns.Add((command, start));
                _held = start ? command : _held == command ? 0 : _held;
            }

            if (command is MotionCommands.WalkForward or MotionCommands.WalkBackwards)
            {
                Walks.Add((command, start));
                _walkPresses += start ? 1 : 0;
                _walk = start ? command : _walk == command ? 0 : _walk;
            }
        }

        public void SetHoldRun(bool on)
        {
        }

        public void SetHoldSidestep(bool on)
        {
        }

        public void ToggleAutoRun()
        {
        }

        public void CommenceJump(double now)
        {
        }

        public void DoJump(double now)
        {
        }
    }

    [Fact]
    public void She_stands_back_from_the_bot_and_turns_her_body_to_face_just_left_of_it_by_the_turn_keys_then_releases_them()
    {
        var bot = new Bot();
        var (run, status, _) = bot.Run();
        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());

        // The walk asks for the stand distance, not the reach.
        var request = Assert.Single(bot.T.Travel.Requests);
        Assert.Equal((BotTestId.Guid, BuffBotStation.StandMetres), (request.ObjectGuid, request.Range));

        // One key pressed, then released, and none held after; her heading ends on the face line, at most one rig frame past it.
        var body = bot.Body;
        Assert.Equal(2, body.Turns.Count);
        Assert.Equal((body.Turns[0].Command, true), body.Turns[0]);
        Assert.Equal((body.Turns[0].Command, false), body.Turns[1]);
        // The stop's own check after reads her within the tolerance, or past the line by at most one rig frame's turn (0.25 s), never turned back.
        var afterLine = Assert.Single(bot.Log, l => l.Contains("face the bot: check after: ", StringComparison.Ordinal));
        var off = double.Parse(System.Text.RegularExpressions.Regex.Match(afterLine, @"check after: (?:still )?(-?\d+) degrees off").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(Math.Abs(off) <= (TurnDegreesPerSecond * 0.25) + BuffBotStation.FaceToleranceDegrees, afterLine);

        // Check before and check after, before the word is told.
        var lines = bot.Log.ToList();
        var before = lines.FindIndex(l => l.Contains("face the bot: check before: she stands ", StringComparison.Ordinal));
        var after = lines.FindIndex(l => l.Contains("face the bot: check after: ", StringComparison.Ordinal));
        var told = lines.FindIndex(l => l.Contains("told 'tusker'", StringComparison.Ordinal));
        Assert.True(before >= 0 && after > before && told > after, "check before, the turn, check after, then the word");
        Assert.DoesNotContain(lines, l => l.Contains("the turn is given up", StringComparison.Ordinal));
    }
}
