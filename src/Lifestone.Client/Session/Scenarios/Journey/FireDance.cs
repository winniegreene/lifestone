using System.Globalization;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The fire dance (the owner, 2026-11-15: fight the way to the grounds by killing everything; at her level the stamina dance replaces the potions, and dancing under fire is ordinary retail play). When the next bolt is more than
/// her mana, she dances instead of leaving, one cast at a time, then bolts again. Pure: every number from her live state, every answer with its numbers.
/// <list type="number">
/// <item><b>Covered</b>: the dance covers her (<see cref="StaminaDance.Round"/>), or a press from the stamina held nets by itself (<see cref="StaminaDance.PressHeld"/>); else she leaves (<see cref="Uncovered"/>, the dance's own why).</item>
/// <item><b>Not losing</b>: the last seconds' hits would not kill her within <see cref="ManaWayOut.LosingSeconds"/> at her health (<see cref="ManaWayOut.IsLosing"/>); else she leaves (<see cref="Losing"/>).</item>
/// <item><b>Still paying</b>: fewer than <see cref="BarrenRounds"/> rounds in a row landed nothing or netted no mana; else she leaves (<see cref="Barren"/>).</item>
/// <item><b>The cast</b>: the dance's next cast toward the bolt (<see cref="StaminaDance.Next"/> to the bolt's cost, capped at her maximum): Revitalize Self, then the best-net press; the press from the stamina held when a whole
/// Revitalize would not fit. A level is cast only when the mana held pays its most; neither paid: the stamina and the mana have run out, and she leaves (<see cref="Spent"/>).</item>
/// </list>
/// The heal is not the dance's: the survival layer's vitals guard holds the leg while it heals (the cast in flight ends first), so at the emergency or fight line the heal comes first.
/// </summary>
internal static class FireDance
{
    /// <summary>The rounds in a row that land nothing or net no mana after which the dance stops paying (the walk's dance's own two, <c>RungChangeStation.WalkDanceNoNetRounds</c>).</summary>
    public const int BarrenRounds = 2;

    /// <summary>The token of a Revitalize Self under fire.</summary>
    public const string GoRevitalize = "dance:revitalize";

    /// <summary>The token of a press under fire.</summary>
    public const string GoPress = "dance:press";

    /// <summary>The leaving's token when the dance does not cover her and no press nets from the stamina held.</summary>
    public const string Uncovered = "dance-uncovered";

    /// <summary>The leaving's token when the hits begin to win.</summary>
    public const string Losing = "dance-losing";

    /// <summary>The leaving's token when <see cref="BarrenRounds"/> rounds in a row landed nothing or netted no mana.</summary>
    public const string Barren = "dance-barren";

    /// <summary>The leaving's token when the stamina and the mana have both run out for the dance.</summary>
    public const string Spent = "dance-spent";

    /// <summary>The dance's answer under fire (the class's list, in its order).</summary>
    /// <param name="i">Her live numbers.</param>
    /// <param name="round">The round on her live state, or null: the dance does not cover her.</param>
    /// <param name="coverWhy">Why the dance covers her or not (<see cref="StaminaDance.Round"/>'s words).</param>
    /// <param name="presses">The press levels (<see cref="StaminaPress.Levels"/>), lowest first.</param>
    public static FireDanceStep Decide(in FireDanceInput i, DanceRound? round, string coverWhy, ReadOnlySpan<DanceLevel> presses)
    {
        var c = CultureInfo.InvariantCulture;
        var target = Math.Min(Math.Max(i.BoltCost, i.Line), i.ManaMax);
        var paid = 0;
        while (paid < presses.Length && presses[paid].BaseMana <= i.Mana)
        {
            paid++; // the levels whose most the mana pays (the levels run lowest first, their base mana rising)
        }

        var levels = presses[..paid];
        var alone = round is null ? StaminaDance.PressHeld(levels, i.Conversion, i.Mana, i.ManaMax, i.Stamina, target) : default;
        if (round is null && alone.Move != WalkDanceMove.Press)
        {
            return Leave(Uncovered, $"the stamina dance does not cover her: {coverWhy}; {alone.Why}");
        }

        if (ManaWayOut.IsLosing(i.Health, i.IncomingPerSecond))
        {
            return Leave(Losing, string.Create(c, $"the hits win: {i.IncomingPerSecond:0.#} a second over {ManaWayOut.LosingSeconds:0} s is {i.IncomingPerSecond * ManaWayOut.LosingSeconds:0} against her health {i.Health}"));
        }

        if (i.Barren >= BarrenRounds)
        {
            return Leave(Barren, string.Create(c, $"{i.Barren} rounds in a row landed nothing or netted no mana (the round's reading {round?.Net ?? alone.Gives:0.#}): the dance does not pay under these hits"));
        }

        var toward = string.Create(c, $"toward {target} (the bolt's {i.BoltCost}{(target > i.BoltCost ? " and the next press's" : string.Empty)}{(target == i.ManaMax ? string.Create(c, $", capped at her maximum {i.ManaMax}") : string.Empty)})");
        if (round is not { } r)
        {
            return new FireDanceStep(FireDanceMove.Press, alone.Index, alone.Gives, GoPress, string.Create(c, $"{alone.Why}, {toward}"));
        }

        var step = StaminaDance.Next(in r, levels, i.Mana, i.ManaMax, i.Stamina, i.StaminaMax, target, i.AfterRevitalize);
        switch (step.Move)
        {
            case WalkDanceMove.Press:
                return new FireDanceStep(FireDanceMove.Press, step.Index, step.Gives, GoPress, string.Create(c, $"{step.Why}, {toward}; the mana held pays its most"));

            case WalkDanceMove.Revitalize:
                if (r.Cost <= i.Mana && r.RevitalizeMana <= i.Mana)
                {
                    return new FireDanceStep(FireDanceMove.Revitalize, step.Index, step.Gives, GoRevitalize, string.Create(c, $"{step.Why}, {toward}: its expected {r.Cost:0.#} and its most {r.RevitalizeMana} are paid by the {i.Mana} held"));
                }

                var refused = string.Create(c, $"{r.RevitalizeName}'s expected {r.Cost:0.#}, its most {r.RevitalizeMana} against the {i.Mana} held: the mana does not pay it");
                var held = StaminaDance.Next(in r, levels, i.Mana, i.ManaMax, i.Stamina, i.StaminaMax, target, afterRevitalize: true);
                return held.Move == WalkDanceMove.Press
                    ? new FireDanceStep(FireDanceMove.Press, held.Index, held.Gives, GoPress, string.Create(c, $"{refused}; the press from the stamina held: {held.Why}, {toward}"))
                    : Leave(Spent, string.Create(c, $"{refused}, and no press nets from stamina {i.Stamina} of {i.StaminaMax} at a level the mana pays: the stamina and the mana have run out"));

            default:
                return Leave(Spent, string.Create(c, $"{step.Why} (the levels the mana pays, {toward}): the stamina and the mana have run out"));
        }
    }

    private static FireDanceStep Leave(string token, string why) => new(FireDanceMove.Leave, -1, 0, token, why);
}

/// <summary>What <see cref="FireDance.Decide"/> reads: her live numbers.</summary>
/// <param name="BoltCost">The bolt's most mana.</param>
/// <param name="Mana">Her mana.</param>
/// <param name="ManaMax">Her maximum mana.</param>
/// <param name="Stamina">Her stamina.</param>
/// <param name="StaminaMax">Her maximum stamina.</param>
/// <param name="Health">Her health.</param>
/// <param name="IncomingPerSecond">The last seconds' hits, a second (the recent hits' read, the autopilot's own seam).</param>
/// <param name="AfterRevitalize">True when the last cast was a Revitalize that landed (the round's press is next).</param>
/// <param name="Barren">The rounds in a row that landed nothing or netted no mana.</param>
internal readonly record struct FireDanceInput(uint BoltCost, uint Mana, uint ManaMax, uint Stamina, uint StaminaMax, uint Health, double IncomingPerSecond, bool AfterRevitalize, int Barren)
{
    /// <summary>The mana she presses under (<see cref="StaminaDance.PressLine"/>); under the bolt's cost it is the bolt's cost.</summary>
    public uint Line { get; init; }

    /// <summary>Her Mana Conversion (0: untrained), for the press with no round.</summary>
    public uint Conversion { get; init; }
}

/// <summary>The fire dance's move.</summary>
internal enum FireDanceMove : byte
{
    /// <summary>She leaves (the token names why).</summary>
    Leave,

    /// <summary>Revitalize Self at the round's level.</summary>
    Revitalize,

    /// <summary>Stamina to Mana Self at <see cref="FireDanceStep.Index"/> of the press levels.</summary>
    Press,
}

/// <summary>The fire dance's answer: the move, the level's index (a press: in the press levels; a Revitalize: in <see cref="VitalsMeans.RevitalizeSelf"/>), what it is expected to give, its token and its reason.</summary>
/// <param name="Move">The move.</param>
/// <param name="Index">The level's index, or -1.</param>
/// <param name="Gives">The press's expected net mana, or the Revitalize's stamina.</param>
/// <param name="Token">The token (<see cref="FireDance"/>'s constants).</param>
/// <param name="Why">The reason with its numbers.</param>
internal readonly record struct FireDanceStep(FireDanceMove Move, int Index, double Gives, string Token, string Why);
