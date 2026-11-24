using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (<c>m6-loot-drinks-ditched</c>; the owner's ruling of 2026-11-22; docs/session.md section 191): while the stamina dance covers her mana, no drink she uses is picked up from a corpse. The owner's rule of 2026-11-14 is already
/// in the trips: no potion is bought or kept then, and those held are sold (<see cref="DrinkDitch"/>, section 143). The loot kept them by their value: after each run's first <c>potions: ditched</c> reading, run 6
/// (<c>cache/m6/sprint/run6/one-window.log</c>) made 20 pick-ups of them, run 9 20, run 11 4 and run 12 4 (<c>loot: took</c> lines of the ten drinks of <see cref="PackBudgetRule.DrinkBurdens"/>), and the pull rest drinks a
/// Mana Tincture held (<c>FightScenario.PullRest.cs</c>, section 143's "What the drinks were used for").
/// <para><b>Check before.</b> Each corpse's plan asks the rule's one read (<see cref="DrinkDitch.Now"/> on her live state, with the fight's SpellTable): no second copy of the answer is kept. The reading is logged when it changes
/// (<c>loot: drinks: check before: ditched: ...</c> or <c>kept: ...</c>).</para>
/// <para><b>Act.</b> The plan leaves every drink she uses (<see cref="MageLootVerdict.Ditched"/>), each named in its decision line. When the dance stops covering her (a lower level, a skill lost, a level the pack no longer pays, a
/// new character), the next corpse's read says <c>kept</c> and the drinks go by the value rules again.</para>
/// <para><b>Check after.</b> When the corpse is done, the drinks held are counted again: with the dance covering her they must not have risen (a WARN names the rise); a corpse that held a drink says what was left.</para>
/// <para><b>A potion she does not drink</b> (<c>m6-loot-potions-unused</c>; the owner's ruling of 2026-11-22: drinks are never looted to sell, they are not worth it): a potion by its description (<see cref="MageLootRules.IsPotion"/>)
/// that is no drink she uses is left whatever the dance reads (<see cref="MageLootVerdict.PotionUnused"/>). Over the whole runs the loot took such potions 16 times in run 6, 22 in run 9, 4 in run 11 and 7 in run 12 (Mana Elixirs and
/// Tonics, Stamina Brews, Tonics, Elixirs and Philtres; their <c>loot: took</c> lines). Check before at the first corpse that holds one; check after, the potions she does not drink held have not risen.</para>
/// </summary>
public sealed partial class FightScenario
{
    private sealed partial class LootStep
    {
        /// <summary>The rule's tag in the log.</summary>
        private const string DrinksTag = "m6-loot-drinks-ditched";

        private readonly List<uint> _drinkScratch = [];

        /// <summary>The last reading logged: null before the first, else whether the dance covered her.</summary>
        private bool? _drinksSaid;

        /// <summary>The drinks she held when the corpse in hand was planned with the dance covering her; -1 when it was not.</summary>
        private int _drinksBefore = -1;

        /// <summary>Check before: the stamina dance's reading when it covers her mana (the plan then leaves every drink), else null; logged at the first read and at each change.</summary>
        private string? DrinksDitchedNow(GameState state)
        {
            var ditched = DrinkDitch.Now(state, owner._spells, out var why);
            if (_drinksSaid != ditched)
            {
                _drinksSaid = ditched;
                log.Info(LogCategory, ditched
                    ? $"loot: drinks: check before: ditched: {why}; every drink she uses is left on the corpse while the dance covers her mana ({DrinksTag}, the owner's ruling of 2026-11-22)"
                    : $"loot: drinks: check before: kept: {why}; the drinks she uses go by the value rules ({DrinksTag})");
            }

            return ditched ? why : null;
        }

        /// <summary>M6 sprint (<c>m6-loot-potions-unused</c>): the rule's tag in the log.</summary>
        private const string PotionsTag = "m6-loot-potions-unused";

        /// <summary>M6 sprint (<c>m6-loot-potions-unused</c>): the potions she does not drink held when the corpse in hand was planned with one on it; -1 when it held none.</summary>
        private int _potionsBefore = -1;

        /// <summary>M6 sprint (<c>m6-loot-potions-unused</c>): true once the rule's check before was logged (the first corpse that held such a potion).</summary>
        private bool _potionsSaid;

        /// <summary>
        /// The counts before the take, for the check after: the drinks she uses when the plan was made with the dance covering her; the potions she does not drink when the plan left one (M6 sprint <c>m6-loot-potions-unused</c>: its
        /// check before, logged at the first such corpse).
        /// </summary>
        private void DrinksBeforeTake(GameState state)
        {
            _drinksBefore = _plan?.DrinksDitchedWhy is null ? -1 : DrinksHeld(state);
            _potionsBefore = _plan is { } plan && plan.Count(MageLootVerdict.PotionUnused) > 0 ? UnusedPotionsHeld(state) : -1;
            if (_potionsBefore >= 0 && !_potionsSaid)
            {
                _potionsSaid = true;
                log.Info(LogCategory, $"loot: potions: check before: a potion she does not drink (a consumable of the Misc type by its description, and no drink of hers) is left on the corpse whatever its value: no drink is looted to sell ({PotionsTag}, the owner's ruling of 2026-11-22)");
            }
        }

        /// <summary>
        /// Check after the corpse: with the dance covering her, the drinks she holds have not risen since the plan (a WARN when they did, naming each drink the corpse held); a corpse whose plan left a drink says so in one line. Silent
        /// when the plan was made with the drinks kept, or the corpse held none and nothing rose. M6 sprint (<c>m6-loot-potions-unused</c>): the same for the potions she does not drink, whatever the dance reads.
        /// </summary>
        private void DrinksCheckAfter(GameState state)
        {
            if (_plan is not { } plan)
            {
                return;
            }

            if (_drinksBefore >= 0)
            {
                var before = _drinksBefore;
                _drinksBefore = -1;
                var after = DrinksHeld(state);
                var left = plan.Count(MageLootVerdict.Ditched);
                if (after > before)
                {
                    log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: drinks: check after: the drinks she holds rose {before} -> {after} on '{_corpseName}' 0x{_corpse:X8} while the stamina dance covers her mana ({left} left by the plan): the rule was not honoured ({DrinksTag})"));
                }
                else if (left > 0)
                {
                    log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: drinks: check after: {left} drink(s) left on '{_corpseName}' 0x{_corpse:X8} ({LeftNames(plan, MageLootVerdict.Ditched)}); the drinks she holds {before} -> {after} ({DrinksTag})"));
                }
            }

            if (_potionsBefore >= 0)
            {
                var before = _potionsBefore;
                _potionsBefore = -1;
                var after = UnusedPotionsHeld(state);
                var left = plan.Count(MageLootVerdict.PotionUnused);
                if (after > before)
                {
                    log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: potions: check after: the potions she does not drink rose {before} -> {after} on '{_corpseName}' 0x{_corpse:X8} ({left} left by the plan): the rule was not honoured ({PotionsTag})"));
                }
                else
                {
                    log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"loot: potions: check after: {left} potion(s) she does not drink left on '{_corpseName}' 0x{_corpse:X8} ({LeftNames(plan, MageLootVerdict.PotionUnused)}); held {before} -> {after} ({PotionsTag})"));
                }
            }
        }

        private static string LeftNames(MageLootPlan plan, MageLootVerdict verdict) =>
            string.Join(", ", plan.Items.Where(i => plan.VerdictOf(i.Guid) == verdict).Select(i => string.Create(CultureInfo.InvariantCulture, $"'{i.Name}' 0x{i.Guid:X8}")));

        /// <summary>M6 sprint (<c>m6-loot-potions-unused</c>): the potions she holds that are no drink of hers (<see cref="MageLootRules.IsPotion"/> and not <see cref="DrinkDitch.IsDrink"/>), stacks summed.</summary>
        private int UnusedPotionsHeld(GameState state)
        {
            GearInventory.Collect(state, _drinkScratch);
            var n = 0;
            foreach (var guid in _drinkScratch)
            {
                if (state.Objects.TryGet(guid, out var item) && MageLootRules.IsPotion(item.ItemType, item.Weenie.ObjectDescriptionFlags) && !DrinkDitch.IsDrink(item.Weenie.WeenieClassId))
                {
                    n += GearInventory.StackOf(state, item);
                }
            }

            return n;
        }

        /// <summary>The count of every drink she uses held (<see cref="PackBudgetRule.DrinkBurdens"/>, the rule's wares: <see cref="DrinkDitch.IsDrink"/>), stacks summed.</summary>
        private int DrinksHeld(GameState state)
        {
            var n = 0;
            foreach (var wcid in PackBudgetRule.DrinkBurdens.Keys)
            {
                n += GearInventory.CountOf(state, _drinkScratch, wcid);
            }

            return n;
        }
    }
}
