using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>The buff bot's words, lines and post (<see cref="BuffBotWire"/>), which the bot and the climbers both read.</summary>
public sealed class BuffBotWireTests
{
    [Fact]
    public void Qwinnie_gets_Lockpick_Salvaging_and_Fealty_once_per_hunting_round_without_changing_other_callers_or_Wrens_requests()
    {
        var lockpick = new BuffBotLine(2270, "Oswald's Boon", "Lockpick Mastery Self");
        Assert.Equal(2271u, lockpick.SelfSpellId);
        Assert.Single(BuffBotWire.AllSpells, spell => spell == lockpick.SpellId);
        var loyalty = new BuffBotLine(2232, "Odif's Boon", "Fealty Self");
        var salvage = new BuffBotLine(3512, "Arcanum Enlightenment VII", "Arcanum Salvaging Self");
        Assert.Single(BuffBotWire.AllSpells, spell => spell == salvage.SpellId);
        Assert.Single(BuffBotWire.AllSpells, spell => spell == loyalty.SpellId);
        foreach (var basic in BuffBotWire.Profiles)
        {
            var round = BuffBotWire.ForRecipient(basic, "Qwinnie");
            Assert.Equal(basic.Key, round.Key);
            Assert.Equal(basic.Lines.Append(lockpick).Append(salvage).Append(loyalty), round.Lines);
            Assert.DoesNotContain(lockpick, basic.Lines);
            Assert.Same(round, BuffBotWire.ForRecipient(round, "Qwinnie"));
            Assert.Same(round, BuffBotWire.ForRecipient(basic, "QWINNIE"));
            Assert.Same(basic, BuffBotWire.ForRecipient(basic, "Dora"));
            Assert.Same(basic, BuffBotWire.ForRecipient(basic, "Wren the Blurry"));
            Assert.DoesNotContain(loyalty, basic.Lines);
            Assert.DoesNotContain(salvage, basic.Lines);
        }

        foreach (var profile in BuffBotWire.WorkshopProfiles)
        {
            Assert.Same(profile, BuffBotWire.ForRecipient(profile, "Qwinnie"));
            Assert.DoesNotContain(lockpick, profile.Lines);
            Assert.DoesNotContain(loyalty, profile.Lines);
            Assert.DoesNotContain(salvage, profile.Lines);
        }
    }

    [Fact]
    public void The_bots_post_is_in_the_cell_that_holds_it_and_clear_of_the_lifestone_and_Alcott()
    {
        Assert.Equal(BuffBotWire.Landblock, (ushort)(BuffBotWire.Cell >> 16));
        var cell = ((uint)Math.Floor(BuffBotWire.X / PlaceRules.CellLength) * PlaceRules.CellsPerSide) + (uint)Math.Floor(BuffBotWire.Y / PlaceRules.CellLength) + 1;
        Assert.Equal(BuffBotWire.Cell & 0xFFFF, cell);

        // Off the lifestone point every pass at home walks to (84, 7.7), and off the lifestone (81.3, 11.8) and Alcott (83.3, 14.0): five metres clear of each.
        (double X, double Y)[] keepClear = [(84.0, 7.7), (81.3, 11.8), (83.3, 14.0)];
        Assert.All(keepClear, p => Assert.True(Math.Sqrt(Math.Pow(p.X - BuffBotWire.X, 2) + Math.Pow(p.Y - BuffBotWire.Y, 2)) >= 5.0, $"clear of ({p.X}, {p.Y})"));
    }

    [Fact]
    public void A_word_asks_for_its_profile_whole_and_ignoring_case()
    {
        Assert.Same(BuffBotWire.Tusker, BuffBotWire.ProfileOf("tusker"));
        Assert.Same(BuffBotWire.Tusker, BuffBotWire.ProfileOf(" Tuskers "));
        Assert.Same(BuffBotWire.All, BuffBotWire.ProfileOf("all"));
        Assert.Same(BuffBotWire.All, BuffBotWire.ProfileOf(" ALL "));
        Assert.Null(BuffBotWire.ProfileOf("alls"));
        Assert.Null(BuffBotWire.ProfileOf("all please"));
        Assert.Equal([BuffBotWire.Tusker, BuffBotWire.All, BuffBotWire.Wasp, BuffBotWire.Sword], BuffBotWire.Profiles);
        Assert.Same(BuffBotWire.Sword, BuffBotWire.ProfileOf(" Sword "));
        Assert.Same(BuffBotWire.Sword, BuffBotWire.ProfileOf("MELEE"));
        Assert.Same(BuffBotWire.Wasp, BuffBotWire.ProfileOf("Wasps"));
        Assert.Same(BuffBotWire.Wasp, BuffBotWire.ProfileOf("phyntos"));
        Assert.Same(BuffBotWire.All, BuffBotWire.Default); // the owner, 2026-11-12: the client says the word all when no word is named
        Assert.Null(BuffBotWire.ProfileOf("tuskerz"));
        Assert.Null(BuffBotWire.ProfileOf("tusker please"));
        Assert.Null(BuffBotWire.ProfileOf(BuffBotWire.HelpWord));
        Assert.Null(BuffBotWire.ProfileOf(null));
        Assert.Null(BuffBotWire.ProfileOf("  "));

        var words = BuffBotWire.Profiles.SelectMany(p => p.Words).Append(BuffBotWire.HelpWord).Append(BuffBotWire.CreditWord).ToArray();
        Assert.Equal(words.Length, words.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(words, w => Assert.Equal(w.Trim().ToLowerInvariant(), w));
        Assert.All(BuffBotWire.Profiles, p => Assert.Equal(p.Key, p.Words[0]));
        Assert.All(BuffBotWire.Profiles.SelectMany(p => p.Words), w => Assert.Contains(w, BuffBotWire.Help, StringComparison.Ordinal));
    }

    [Fact]
    public void The_tuskers_profile_is_its_nineteen_lines_by_spell_and_name_each_once_and_none_is_cast_on_armour()
    {
        // The whole list, pinned: the order cast, each spell's id and name and the Self line it stands over (BuffBotSpellsDatTests proves each from the dat). A line added or moved changes this list and nothing else here.
        (uint SpellId, string Spell, string Line)[] pinned =
        [
            (2066, "Calming Gaze", "Focus Self"),
            (2090, "Bolstered Will", "Willpower Self"),
            (2086, "Might of the 5 Mules", "Strength Self"),
            (2060, "Temeritous Touch", "Endurance Self"),
            (2058, "Boon of Refinement", "Coordination Self"),
            (2080, "Ogfoot", "Quickness Self"),
            (2214, "Adja's Boon", "Creature Enchantment Mastery Self"),
            (2266, "Harlune's Boon", "Life Magic Mastery Self"),
            (2322, "Hieromancer's Boon", "War Magic Mastery Self"),
            (2248, "Celcynd's Boon", "Item Enchantment Mastery Self"),
            (2286, "Nuhmudira's Boon", "Mana Mastery Self"),
            (2244, "Web of Defense", "Invulnerability Self"),
            (2052, "Executor's Boon", "Armor Self"),
            (2152, "Boon of the Mace Turner", "Bludgeon Protection Self"),
            (2184, "Hydra's Head", "Regeneration Self"),
            (2186, "Tenaciousness", "Rejuvenation Self"),
            (2182, "Battlemage's Boon", "Mana Renewal Self"),
            (2300, "Saladur's Boon", "Sprint Self"), // Run
            (2256, "Jahannan's Boon", "Jumping Mastery Self"), // Jump
        ];
        var lines = BuffBotWire.Tusker.Lines;
        Assert.Equal(19, pinned.Length);
        Assert.Equal(pinned, lines.Select(l => (l.SpellId, l.Spell, l.Line)));
        Assert.Equal(lines.Count, lines.Select(l => l.SpellId).Distinct().Count());
        Assert.Equal(lines.Count, lines.Select(l => l.Line).Distinct(StringComparer.Ordinal).Count());
        Assert.All(lines, l => Assert.EndsWith(" Self", l.Line, StringComparison.Ordinal)); // the line it stands over, by the climber's own name for it (Run and Jump, which she holds no line of, by the Self spell's line)
        Assert.DoesNotContain(lines, l => l.Line.Contains("Impenetrability", StringComparison.Ordinal) || l.Line.Contains("Bane", StringComparison.Ordinal)); // D127: only a shield takes those from another's hand
    }

    [Fact]
    public void The_profile_all_is_the_tuskers_lines_first_then_the_other_six_protections_and_the_three_skills_each_once()
    {
        // The nine lines after the tuskers', pinned: each spell's id and name (the world copy's spell table, read 2026-11-12: the Other spell at level VII, one id under its Self spell) and the Self line it stands over.
        (uint SpellId, string Spell, string Line)[] added =
        [
            (2150, "Boon of the Blade Turner", "Blade Protection Self"),
            (2160, "Boon of the Arrow Turner", "Piercing Protection Self"),
            (2156, "Fiery Boon", "Fire Protection Self"),
            (2154, "Icy Boon", "Cold Protection Self"),
            (2148, "Caustic Boon", "Acid Protection Self"),
            (2158, "Storm's Boon", "Lightning Protection Self"),
            (2280, "Web of Resistance", "Magic Resistance Self"), // Magic Defense
            (2242, "Web of Deflection", "Impregnability Self"), // Missile Defense
            (2194, "Aliester's Boon", "Arcane Enlightenment Self"), // Arcane Lore
        ];
        var tusker = BuffBotWire.Tusker.Lines;
        var all = BuffBotWire.All.Lines;
        Assert.Equal(("all", "every ground"), (BuffBotWire.All.Key, BuffBotWire.All.Purpose));
        Assert.Equal(["all"], BuffBotWire.All.Words);
        Assert.Equal(28, all.Count);

        // A superset, the tuskers' lines first and in their order: whatever reads a line of the tuskers' (the rung gates, the Strength floor, the start's read) finds it at the same place.
        Assert.Equal(tusker, all.Take(tusker.Count));
        Assert.Equal(added, all.Skip(tusker.Count).Select(l => (l.SpellId, l.Spell, l.Line)));
        Assert.Equal(all.Count, all.Select(l => l.SpellId).Distinct().Count());
        Assert.Equal(all.Count, all.Select(l => l.Line).Distinct(StringComparer.Ordinal).Count());
        Assert.All(all, l => Assert.EndsWith(" Self", l.Line, StringComparison.Ordinal));
        Assert.DoesNotContain(all, l => l.Line.Contains("Impenetrability", StringComparison.Ordinal) || l.Line.Contains("Bane", StringComparison.Ordinal)); // D127 holds for every profile
        Assert.Equal(7, all.Count(l => l.Line.EndsWith(" Protection Self", StringComparison.Ordinal))); // every damage type: the tuskers' Bludgeoning and the six others
        Assert.DoesNotContain(all, l => l.Line.Contains("Deception", StringComparison.Ordinal)); // left out by name: no rule of hers reads it

        // A line has one spell in every profile that holds it, and LineNamed finds it.
        foreach (var line in BuffBotWire.Profiles.SelectMany(p => p.Lines))
        {
            Assert.Equal(line, BuffBotWire.LineNamed(line.Line));
        }

        Assert.Equal(2086u, BuffBotWire.LineNamed("Strength Self")!.SpellId);
        Assert.Null(BuffBotWire.LineNamed("Deception Mastery Self"));
        Assert.Null(BuffBotWire.LineNamed("strength self")); // by the exact name
    }

    [Fact]
    public void The_wasps_profile_is_the_tuskers_lines_then_blade_piercing_cold_and_acid_protection_magic_resistance_and_arcane_enlightenment()
    {
        // The owner, 2026-11-14: a word for the Phyntos Menace. The White Phyntos Wasp bites (Pierce) and stings (Slash), casts Frost Bolt and Frost Volley (Cold); the hotspots burn Acid.
        Assert.Equal(("wasp", "the wasps"), (BuffBotWire.Wasp.Key, BuffBotWire.Wasp.Purpose));
        Assert.Equal(["wasp", "wasps", "phyntos"], BuffBotWire.Wasp.Words);
        var tusker = BuffBotWire.Tusker.Lines.ToList();
        var wasp = BuffBotWire.Wasp.Lines.ToList();
        Assert.Equal(25, wasp.Count);
        Assert.Equal(tusker, wasp.Take(tusker.Count));
        Assert.Equal(["Blade Protection Self", "Piercing Protection Self", "Cold Protection Self", "Acid Protection Self", "Magic Resistance Self", "Arcane Enlightenment Self"], wasp.Skip(tusker.Count).Select(l => l.Line));
        Assert.All(wasp, l => Assert.Contains(l, BuffBotWire.All.Lines)); // the same spell as 'all' for every line: LineNamed finds one
        Assert.DoesNotContain(wasp, l => l.Line is "Fire Protection Self" or "Lightning Protection Self" or "Impregnability Self");
        Assert.Equal(wasp.Count, wasp.Select(l => l.SpellId).Distinct().Count());
    }

    [Fact]
    public void Each_profile_says_its_own_count_and_purpose_and_no_profiles_last_line_is_anothers()
    {
        Assert.Equal("Stand by me: 19 spells for the tuskers, an hour each.", BuffBotWire.Begins(BuffBotWire.Tusker)); // the tuskers' two lines read as before the second profile
        Assert.Equal("Done: 19 spells for the tuskers. Come back within the hour.", BuffBotWire.Done(BuffBotWire.Tusker));
        Assert.Equal("Stand by me: 28 spells for every ground, an hour each.", BuffBotWire.Begins(BuffBotWire.All));
        Assert.Equal("Done: 28 spells for every ground. Come back within the hour.", BuffBotWire.Done(BuffBotWire.All));

        // The station reads a profile's last line as its sign that the bot is done: no profile's line is in another's.
        var done = BuffBotWire.Profiles.Select(BuffBotWire.Done).ToArray();
        Assert.Equal(done.Length, done.Distinct(StringComparer.Ordinal).Count());
        Assert.All(done, d => Assert.Single(done, other => other.Contains(d, StringComparison.Ordinal)));
        Assert.Equal("Stand by me: 25 spells for the wasps, an hour each.", BuffBotWire.Begins(BuffBotWire.Wasp));
        Assert.Equal("Done: 25 spells for the wasps. Come back within the hour.", BuffBotWire.Done(BuffBotWire.Wasp));
        Assert.Equal("Tell me one of these words and I will buff you: tusker, tuskers, all, wasp, wasps, phyntos, sword, melee. From level 60 a round costs a credit: hand me a Platinum Scarab for each. Tell me credits for your count. I do not cast on armour: only a shield takes a bane from another's hand.", BuffBotWire.Help);
        Assert.StartsWith(BuffBotWire.HelpStart, BuffBotWire.Help, StringComparison.Ordinal); // the client's sign of a word the bot did not know: the start of the line, whatever words it lists
        Assert.All(BuffBotWire.Profiles, p => Assert.DoesNotContain(BuffBotWire.HelpStart, BuffBotWire.Begins(p) + BuffBotWire.Done(p), StringComparison.Ordinal));
    }
}
