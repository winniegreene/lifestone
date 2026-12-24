using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// Whether Lifestone Recall can be the way home now, read in one place (M6, the recall's components; live 2026-11-18 20:29:54 UTC, the sprint's log: a level 8 climber had read the scroll five minutes before, the way home from Dryreach
/// was chosen because the spellbook held the spell, and ACE refused the cast with 0x0400, YouDontHaveAllTheComponents: her account's formula needs Comfrey and Powdered Malachite and the pack held neither; the trip's station failed by name
/// and the autopilot's recovery took the portals). The rule before read the book and, after a refusal, <see cref="JourneyFacts.LifestoneRecallUnavailable"/> (M6 7 AV): the first cast of a run was not checked. Here the check comes before the
/// act: the book, that fact, and the pack's components for the cast, judged as the retreat has judged them since M6 6 FXD2 (<see cref="LevelFloor.HeldForAccount"/> and <see cref="LevelFloor.ShortOf"/>; <c>TravelLeg.Retreat</c> takes this read too), on the foci formula
/// when the pack holds the Item Enchantment focus and on the account's full formula when it does not and the account's name is known. A pack that cannot be judged (unread or unsettled, the spell's row missing, no focus and no account name)
/// reads as castable, as before: the cast's own refusal names the component and sets the fact.
/// </summary>
public static class RecallReadiness
{
    /// <summary>Why /lifestone is no way home (<see cref="JourneyFacts.NoLifestoneBind"/>).</summary>
    public const string NoBind = "/lifestone was refused this run: the spirit is attuned to no lifestone";

    /// <summary>What was read.</summary>
    /// <param name="Known">The spellbook holds Lifestone Recall.</param>
    /// <param name="Unavailable">ACE refused it for a component earlier this run (<see cref="JourneyFacts.LifestoneRecallUnavailable"/>).</param>
    /// <param name="ShortOf">The first component the pack is short of for one cast (<see cref="LevelFloor.ShortOf"/>'s words), or null: none, or not judged.</param>
    /// <param name="Judged">The pack's components were judged (false: unread, unsettled, no row, or no focus and no account name).</param>
    public readonly record struct Read(bool Known, bool Unavailable, string? ShortOf, bool Judged)
    {
        /// <summary>
        /// M6 redoubt (live 2026-11-18 22:29:09 UTC: with the components held, the cast in Dryreach was refused 0x049E, YouMustLinkToLifestoneToRecall: she had read the Recall and the Tie scrolls on that trip and no tie was cast yet; the
        /// recall-home station then repeated the cast and the run stopped <c>failed:travel:no-lifestone-bind</c>): ACE refused a Lifestone Recall this run because no lifestone is tied (<see cref="JourneyFacts.LifestoneTied"/> is false). The
        /// recall is no way home until a tie or an arrived recall proves the link; an unknown tie (null) is tried, as before.
        /// </summary>
        public bool Untied { get; init; }

        /// <summary>The way home is the /lifestone command (<see cref="CharacterRole.HomeByCommand"/>): no spell, no component and no mana stands in its way, only a spirit attuned to no lifestone.</summary>
        public bool ByCommand { get; init; }

        /// <summary>The way home may be the recall: known, not refused this run for a component or a missing tie, and no component known short.</summary>
        public bool Castable => Known && !Unavailable && !Untied && ShortOf is null;

        /// <summary>Why the recall is not the way home, in words for a log line or a plan's reason; null when <see cref="Castable"/>.</summary>
        public string? WhyNot => ByCommand
            ? Untied ? NoBind : null
            : !Known
            ? "the spellbook lacks Lifestone Recall"
            : Untied
                ? "Lifestone Recall is in the spellbook and no lifestone is tied (ACE refused it 0x049E this run; recall-untied)"
            : Unavailable
                ? "Lifestone Recall is in the spellbook and ACE refused it for a component earlier this run (recall-unavailable:components)"
                : ShortOf is { } need
                    ? string.Create(CultureInfo.InvariantCulture, $"Lifestone Recall is in the spellbook and the pack is short for one cast: {need} (recall-short:components)")
                    : null;

        /// <summary>The read as log fields: <c>lifestone_recall=yes|no</c> and, when known, the components' word.</summary>
        public string Fields => ByCommand
            ? "lifestone_recall=command" + (Untied ? " bound=no" : string.Empty)
            : !Known
            ? "lifestone_recall=no"
            : "lifestone_recall=yes components=" + (Unavailable ? "refused-this-run" : ShortOf is not null ? "short" : Judged ? "held" : "not-judged") + (Untied ? " tie=no" : string.Empty);
    }

    /// <summary>Reads the book, the run's fact and the pack; for a role that goes home by command, its bind alone.</summary>
    /// <param name="state">The session's state (the spellbook and the pack).</param>
    /// <param name="facts">The journey's facts (the refusal of this run, the account's name for the formula).</param>
    /// <param name="spells">The spell table, or null: the components are not judged.</param>
    /// <param name="accountName">The login name the server hashes for the formula, when the caller holds its own (a station's option); null: <see cref="JourneyFacts.FormulaAccount"/>. Hashed, never logged.</param>
    public static Read Of(GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, SpellInfo>? spells, string? accountName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        if (state.Policy.Role.HomeByCommand)
        {
            return new(true, false, null, false) { ByCommand = true, Untied = facts.NoLifestoneBind };
        }

        var known = state.Self.Spellbook.Knows(RecallHome.LifestoneRecallSpell);
        if (!known || spells is null || !spells.TryGetValue(RecallHome.LifestoneRecallSpell, out var info))
        {
            return new(known, facts.RecallUnavailable(state), null, false) { Untied = facts.LifestoneTied == false };
        }

        var account = string.IsNullOrEmpty(accountName) ? facts.FormulaAccount : accountName;
        if (LevelFloor.HeldForAccount(state, info.School, account) is not { } held)
        {
            return new(true, facts.RecallUnavailable(state), null, false) { Untied = facts.LifestoneTied == false };
        }

        return new(true, facts.RecallUnavailable(state), LevelFloor.ShortOf(held, info, out var need, account) ? need : null, true) { Untied = facts.LifestoneTied == false };
    }

    /// <summary>
    /// Whether the ground's Primary Portal Recall can be cast now, judged as <see cref="Of"/> judges Lifestone Recall: ACE refuses a cast whose components the pack lacks (<c>Player_Magic.cs</c>:406, YouDontHaveAllTheComponents;
    /// <c>HasComponentsForSpell</c>, 1227-1248) on the school's focus formula when the focus is held and the account's full formula when it is not (live: a climber that learned the recall with no Foci of Artifice and no full formula
    /// was refused three times and stopped). A book without the spell is not castable; a pack that cannot be judged reads as castable, as <see cref="Of"/> does.
    /// </summary>
    /// <param name="state">The session's state.</param>
    /// <param name="facts">The journey's facts (the account's name for the formula).</param>
    /// <param name="spells">The spell table, or null: the components are not judged.</param>
    /// <param name="spellId">The ground's Primary Portal Recall.</param>
    /// <param name="accountName">The login name for the formula, or null for the facts'; hashed, never logged.</param>
    public static (bool Castable, string? WhyNot) PortalRecall(GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, SpellInfo>? spells, uint spellId, string? accountName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        if (!state.Self.Spellbook.Knows(spellId))
        {
            return (false, null);
        }

        if (spells is null || !spells.TryGetValue(spellId, out var info))
        {
            return (true, null);
        }

        var account = string.IsNullOrEmpty(accountName) ? facts.FormulaAccount : accountName;
        if (LevelFloor.HeldForAccount(state, info.School, account) is not { } held || !LevelFloor.ShortOf(held, info, out var need, account))
        {
            return (true, null);
        }

        return (false, string.Create(CultureInfo.InvariantCulture, $"Primary Portal Recall {spellId} is in the spellbook and the pack is short for one cast: {need} (portal-recall-short:components)"));
    }
}
