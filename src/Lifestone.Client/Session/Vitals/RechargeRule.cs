using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Vitals;

/// <summary>What <see cref="RechargeRule.Decide"/> does next. A rest only where the rest policy lets her lie down (<see cref="RestPolicy.MayLieDown"/>, <c>docs/autopilot-rules.md</c>).</summary>
public enum RechargeMove : byte
{
    /// <summary>The mana and the stamina are at the recharge's targets: she goes on.</summary>
    Done,

    /// <summary>Stamina to Mana Self at the level <see cref="RechargeChoice.Index"/> of <see cref="RechargeFacts.Presses"/>.</summary>
    Press,

    /// <summary>The mana drink the pack's pick names (<see cref="ManaDrinks"/>: a Mana Tincture, Potion or Draught).</summary>
    Drink,

    /// <summary>Revitalize Self at the level <see cref="RechargeChoice.Index"/> of <see cref="VitalsMeans.RevitalizeSelf"/>.</summary>
    Revitalize,

    /// <summary>A Stamina Potion (<see cref="FighterKit.StaminaPotionWcid"/>).</summary>
    StaminaDrink,

    /// <summary>A target is short, but no spell or drink a standing mage has fills it: she goes on as she is.</summary>
    GoOn,

    /// <summary>A target is short, no spell or drink fills it, and she may lie down (<see cref="RechargeFacts.MayRest"/>): she rests lying, to the targets only.</summary>
    Rest,
}

/// <summary>What <see cref="RechargeRule.Decide"/> reads: every number live from her character and the ground's rule.</summary>
public readonly record struct RechargeFacts
{
    /// <summary>Her mana now.</summary>
    public uint Mana { get; init; }

    /// <summary>Her maximum mana.</summary>
    public uint ManaMax { get; init; }

    /// <summary>Her stamina now.</summary>
    public uint Stamina { get; init; }

    /// <summary>Her maximum stamina.</summary>
    public uint StaminaMax { get; init; }

    /// <summary>The mana the recharge goes on to (the ground's bar, or the potions' line while drinks are held).</summary>
    public uint ManaTarget { get; init; }

    /// <summary>The stamina the next leg needs (<c>RungChangeStation</c>'s targets say how it is read); 0: none.</summary>
    public uint StaminaTarget { get; init; }

    /// <summary>The mana that answers an attack (<see cref="RechargeRule.FloorOf"/>): under it a drink goes whatever the potion line says.</summary>
    public uint ManaFloor { get; init; }

    /// <summary>Her Mana Conversion (0: untrained).</summary>
    public uint ManaConversion { get; init; }

    /// <summary>The Stamina to Mana Self levels she may cast now (in the book, paid by the pack, landing at the try chance on the mana held), lowest first; <see cref="FillLevel.Seconds"/> is the ladder's measured table.</summary>
    public ReadOnlyMemory<FillLevel> Presses { get; init; }

    /// <summary>The boost of the drink the pack's pick names when it fits whole in the missing mana (the owner's rule: a drink that would overflow is not drunk); 0: none held, none fits, or the drinks are set aside.</summary>
    public uint DrinkBoost { get; init; }

    /// <summary>The seconds a drink takes (<see cref="RechargeRule.DrinkSeconds"/>).</summary>
    public double DrinkSeconds { get; init; }

    /// <summary>The mana under which a drink may go over the floor (the ground's own mana line); 0: over the floor no drink goes.</summary>
    public uint DrinkLine { get; init; }

    /// <summary>The Revitalize Self level she may cast, as its index in <see cref="VitalsMeans.RevitalizeSelf"/>; -1, or a <see cref="RevitalizeBoost"/> of 0: none the book holds and the pack pays, or set aside.</summary>
    public int RevitalizeIndex { get; init; }

    /// <summary>The mean stamina that level restores (the world database's <c>spell</c> rows, <see cref="BuffStatMods.Revitalize"/>).</summary>
    public double RevitalizeBoost { get; init; }

    /// <summary>The most that level costs (<c>GearCasts.ManaCeiling</c>): she casts it only with that much mana held.</summary>
    public uint RevitalizeMana { get; init; }

    /// <summary>Its expected cost on her Mana Conversion (<see cref="ManaConversionModel.ExpectedCost"/>).</summary>
    public double RevitalizeCost { get; init; }

    /// <summary>The stamina one held Stamina Potion restores (weenie 378's BoostValue, PropertyInt 90: <see cref="FighterKit.VitalPotionBoost"/>); 0: none held, or set aside.</summary>
    public uint StaminaDrinkBoost { get; init; }

    /// <summary>She may rest lying down for what nothing fills (<see cref="RestPolicy.MayLieDown"/>); false: she goes on.</summary>
    public bool MayRest { get; init; }

    /// <summary>A rest is all that fills the bars: a role that casts nothing in the field, whose drinks are for the fight.</summary>
    public bool RestsOnly { get; init; }
}

/// <summary>A choice: the move, the level's index (a press's in <see cref="RechargeFacts.Presses"/>, a Revitalize's in <see cref="VitalsMeans.RevitalizeSelf"/>; -1 otherwise), what it gives, and the reason.</summary>
/// <param name="Move">The move.</param>
/// <param name="Index">The level's index, or -1.</param>
/// <param name="Give">The mana or stamina it gives (a press: its net after its expected cost).</param>
/// <param name="Taken">The stamina a press takes.</param>
/// <param name="Why">A fixed reason (the log's key).</param>
public readonly record struct RechargeChoice(RechargeMove Move, int Index, double Give, double Taken, string Why);

/// <summary>
/// The recharge's choice at a dungeon's door and before a hostile drop, pure (<c>docs/session.md</c> section 108). Each choice is a spell, a drink, going on, or, where the rest policy lets her lie down (<see cref="RechargeFacts.MayRest"/>), a rest lying
/// down to the targets (the owner, 2026-11-23, amended 2026-11-24, <c>docs/autopilot-rules.md</c>).
/// <list type="bullet">
/// <item><b>Mana first.</b> Under its target: the press or the drink with the fewest seconds a point (<see cref="VitalsPolicy.BestTransfer"/>: ACE's transfer and cost); a drink goes under the floor (<see cref="FloorOf"/>) or under the
/// ground's potion line (<see cref="RechargeFacts.DrinkLine"/>), and never overflows. When no press nets from the stamina she holds: Revitalize Self first, when its mean fits whole in the missing stamina, she holds its most in mana,
/// and the press from the stamina it restores nets more than it costs. None of these: she goes on.</item>
/// <item><b>Then the stamina, only to its need.</b> Under <see cref="RechargeFacts.StaminaTarget"/>: Revitalize Self when its mean fits whole, else a Stamina Potion when it fits whole, else she goes on.</item>
/// <item><b>A role that casts nothing in the field</b> (<see cref="RechargeFacts.RestsOnly"/>) rests for what is short, whatever it carries.</item>
/// <item><b>No drain.</b> A recharge fights nothing: a drain at a creature that is not on her pulls it; one that is on her is fought back first (M5 D88).</item>
/// </list>
/// </summary>
public static class RechargeRule
{
    /// <summary>The seconds a drink takes (Lifestone's own measure: live, a drink from the magic stance ends 2.5 s after its send, <c>FightScenario.Hunt.cs</c>'s emergency drink note).</summary>
    public const double DrinkSeconds = 2.5;

    /// <summary>The reason of a recharge at its targets.</summary>
    public const string AtTargets = "at the targets";

    /// <summary>
    /// The mana that answers an attack at a door: the fight-back's bolt, the guard's Heal Self and the cheapest press, each at its base mana (the most it costs): the terms of <see cref="VitalsLines.ManaFloor"/> (a bolt, the fight's heal by
    /// drain and a press), the heal being the guard's at a door. A term the book does not hold is 0.
    /// </summary>
    /// <param name="boltBaseMana">The fight-back's bolt's base mana (0: no bolt).</param>
    /// <param name="healBaseMana">The Heal Self the guard casts, its base mana (0: none in the book).</param>
    /// <param name="presses">The presses she may cast.</param>
    public static uint FloorOf(uint boltBaseMana, uint healBaseMana, ReadOnlySpan<FillLevel> presses)
    {
        var cheapest = uint.MaxValue;
        foreach (var p in presses)
        {
            cheapest = Math.Min(cheapest, p.BaseMana);
        }

        return boltBaseMana + healBaseMana + (cheapest == uint.MaxValue ? 0 : cheapest);
    }

    /// <summary>The choice (the class's summary has the order).</summary>
    /// <param name="f">The facts.</param>
    public static RechargeChoice Decide(in RechargeFacts f)
    {
        if (f.Mana >= f.ManaTarget && f.Stamina >= f.StaminaTarget)
        {
            return new RechargeChoice(RechargeMove.Done, -1, 0, 0, AtTargets);
        }

        if (f.RestsOnly)
        {
            return new RechargeChoice(RechargeMove.Rest, -1, 0, 0, "short of the bar his own rests stop at: he lies down until he has it, and keeps his drinks for the fight");
        }

        var staminaMissing = f.StaminaMax > f.Stamina ? f.StaminaMax - f.Stamina : 0;
        var revitalizeFits = f.RevitalizeIndex >= 0 && f.RevitalizeBoost > 0 && f.RevitalizeBoost <= staminaMissing && f.Mana >= f.RevitalizeMana;
        if (f.Mana < f.ManaTarget)
        {
            var under = f.Mana < f.ManaFloor;
            var manaMissing = f.ManaMax > f.Mana ? f.ManaMax - f.Mana : 0;
            var press = VitalsPolicy.BestTransfer(f.Presses.Span, f.Stamina, manaMissing, 0, 0, f.ManaConversion, health: false, mana: true);
            var drinkFits = f.DrinkBoost > 0 && f.DrinkBoost <= manaMissing && (under || f.Mana < f.DrinkLine);
            var drinkPrice = drinkFits ? f.DrinkSeconds / f.DrinkBoost : double.PositiveInfinity;
            if (press.Index >= 0 && press.Price <= drinkPrice)
            {
                return new RechargeChoice(RechargeMove.Press, press.Index, Net(in press), press.Taken, under ? "under the floor: the press at once from the stamina she has" : "the press from the stamina she has, the fewest seconds a point");
            }

            if (drinkFits)
            {
                return new RechargeChoice(RechargeMove.Drink, -1, f.DrinkBoost, 0, under ? "under the floor: the drink, fewer seconds a point than any press" : "the drink, fewer seconds a point than any press");
            }

            if (revitalizeFits)
            {
                var restored = (uint)Math.Min(f.StaminaMax, f.Stamina + f.RevitalizeBoost);
                var after = VitalsPolicy.BestTransfer(f.Presses.Span, restored, manaMissing + f.RevitalizeMana, 0, 0, f.ManaConversion, health: false, mana: true);
                if (after.Index >= 0 && Net(in after) > f.RevitalizeCost)
                {
                    return new RechargeChoice(RechargeMove.Revitalize, f.RevitalizeIndex, f.RevitalizeBoost, 0, "no press nets from the stamina she holds: Revitalize Self first, and the press after it nets more than it costs");
                }
            }

            if (f.MayRest)
            {
                return new RechargeChoice(RechargeMove.Rest, -1, 0, 0, "the mana is short, and no press nets, no drink fits and no Revitalize Self feeds a press: she lies down to rest (under level 36, no Mana Conversion)");
            }

            return new RechargeChoice(
                RechargeMove.GoOn,
                -1,
                0,
                0,
                under ? "under the floor, and no press nets, no drink fits and no Revitalize Self feeds a press: she goes on" : "the mana is short, and no press nets, no drink fits and no Revitalize Self feeds a press: she goes on");
        }

        if (revitalizeFits)
        {
            return new RechargeChoice(RechargeMove.Revitalize, f.RevitalizeIndex, f.RevitalizeBoost, 0, "the stamina under its need: Revitalize Self fits whole");
        }

        if (f.StaminaDrinkBoost > 0 && f.StaminaDrinkBoost <= staminaMissing)
        {
            return new RechargeChoice(RechargeMove.StaminaDrink, -1, f.StaminaDrinkBoost, 0, "the stamina under its need: a Stamina Potion fits whole");
        }

        return f.MayRest
            ? new RechargeChoice(RechargeMove.Rest, -1, 0, 0, "the stamina under its need, and no Revitalize Self or Stamina Potion she has fits whole: she lies down to rest (under level 36, no Mana Conversion)")
            : new RechargeChoice(RechargeMove.GoOn, -1, 0, 0, "the stamina under its need, but no Revitalize Self or Stamina Potion she has fits whole: she goes on");
    }

    /// <summary>The line of a choice: the move and every number it read.</summary>
    /// <param name="f">The facts.</param>
    /// <param name="c">The choice.</param>
    public static string Line(in RechargeFacts f, in RechargeChoice c)
    {
        var ci = CultureInfo.InvariantCulture;
        var level = c.Move switch
        {
            RechargeMove.Press when c.Index >= 0 => string.Create(ci, $" level {f.Presses.Span[IndexOf(f.Presses.Span, c.Index)].Level}"),
            RechargeMove.Revitalize when c.Index >= 0 => string.Create(ci, $" level {c.Index + 1}"),
            _ => string.Empty,
        };
        var gives = c.Move is RechargeMove.Press or RechargeMove.Drink or RechargeMove.Revitalize or RechargeMove.StaminaDrink
            ? string.Create(ci, $"; gives {c.Give:0.#}{(c.Taken > 0 ? string.Create(ci, $" for {c.Taken:0} stamina") : string.Empty)}")
            : string.Empty;
        var drink = f.DrinkBoost > 0 ? string.Create(ci, $"{f.DrinkBoost} under {f.DrinkLine}") : "none";
        var revitalize = f.RevitalizeIndex >= 0 && f.RevitalizeBoost > 0 ? string.Create(ci, $"level {f.RevitalizeIndex + 1}, {f.RevitalizeBoost:0.#} stamina for up to {f.RevitalizeMana} mana") : "none";
        var staminaDrink = f.StaminaDrinkBoost > 0 ? f.StaminaDrinkBoost.ToString(ci) : "none";
        return string.Create(ci, $"recharge policy: {Word(c.Move)}{level} ({c.Why}{gives}): mana {f.Mana}/{f.ManaMax} to {f.ManaTarget}, stamina {f.Stamina}/{f.StaminaMax} to {f.StaminaTarget}; floor {f.ManaFloor}; presses {f.Presses.Length}; drink {drink}; Revitalize Self {revitalize}; Stamina Potion {staminaDrink}; Mana Conversion {f.ManaConversion}");
    }

    private static string Word(RechargeMove move) => move switch
    {
        RechargeMove.StaminaDrink => "stamina drink",
        RechargeMove.GoOn => "go on",
        _ => move.ToString().ToLowerInvariant(),
    };

    /// <summary>A press's net as expected: its give at the chance it lands, less its expected cost.</summary>
    private static double Net(in VitalsPolicy.TransferPick p) => (p.Chance * p.Give) - p.Cost;

    private static int IndexOf(ReadOnlySpan<FillLevel> levels, int index)
    {
        for (var i = 0; i < levels.Length; i++)
        {
            if (levels[i].Index == index)
            {
                return i;
            }
        }

        return 0;
    }
}
