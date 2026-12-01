using System.Globalization;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The rating on a real saved sheet, for a lead or a check slice: set <c>LIFESTONE_RATING_SHEET</c> to a <c>sheet.json</c> (<c>tools\fight-sim.ps1 sheet --sheet-file</c>) and, to rate other kinds than the Nubilous Golem,
/// <c>LIFESTONE_RATING_KINDS</c> to their weenie classes with commas between. It prints what the rating reads of her and says of each kind, to set beside <c>tools\fight-sim.ps1 matchup &lt;wcid&gt; --her-sheet &lt;the same file&gt;</c>.
/// <c>Tier=Tool</c>: it reads a file outside the repository's tracked files, so it is no part of the default run.
/// </summary>
public sealed class RatingSheetFileRunTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    [Trait("Tier", "Tool")]
    public void The_rating_of_a_saved_sheet_is_printed_for_the_simulator_s_side()
    {
        var path = Environment.GetEnvironmentVariable("LIFESTONE_RATING_SHEET");
        Assert.True(!string.IsNullOrEmpty(path) && File.Exists(path), "set LIFESTONE_RATING_SHEET to a sheet.json written by tools\fight-sim.ps1 sheet --sheet-file");
        var json = File.ReadAllText(path);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var account = doc.RootElement.TryGetProperty("save", out var save) && save.ValueKind == System.Text.Json.JsonValueKind.Object ? save.GetProperty("account_name").GetString() ?? string.Empty : string.Empty;
        var her = HerSheetFile.FromJson(json, HerTables.FromDats(fixture.Dats, account));
        var c = CultureInfo.InvariantCulture;
        output.WriteLine(string.Create(c, $"level {her.Level}: War {her.WarMagic}, Life {her.LifeMagic}, Mana Conversion {her.ManaConversion}; {her.Defence.Words()}; melee defence x{her.MeleeDefenceMod:0.###}"));
        output.WriteLine(string.Create(c, $"health {her.HealthMax}, stamina {her.StaminaMax}, mana {her.ManaMax}; regeneration {her.HealthRegen:0.###}/{her.StaminaRegen:0.###}/{her.ManaRegen:0.###} a second; run {her.RunSpeed:0.##} m/s"));
        output.WriteLine(string.Create(c, $"heal: {her.Heal.Name} {her.Heal.Heal:0.#} at {her.Heal.CastChance:P1}, {her.Heal.Mana:0.#} mana, {her.Heal.CastSeconds:0.##} s: {her.Heal.PerSecond:0.#}/s"));
        output.WriteLine("caster: elemental " + string.Join(" ", her.Elemental.Select(v => v.ToString("0.###", c))) + "; cleave " + string.Join(" ", her.Cleave.Select(v => v.ToString("0.###", c))) + string.Create(c, $"; rating x{her.DamageRating:0.##}"));
        output.WriteLine("resistance on her: " + string.Join(" ", her.Resistance.Select((v, i) => string.Create(c, $"{RatingElements.Names[i]} {v:0.###}"))));
        for (var e = 0; e < RatingElements.Count; e++)
        {
            output.WriteLine(string.Create(c, $"armour vs {RatingElements.Names[e]}: ") + string.Join(" ", ArmorReport.HitShares.Select((p, j) => string.Create(c, $"{p.Part} {her.ArmourOn(e, j):0.####}"))));
        }

        output.WriteLine(string.Create(c, $"{her.Bolts.Length} bolts, {her.Vulnerabilities.Length} vulnerabilities: ") + string.Join(", ", her.Vulnerabilities.Select(v => v.Name)));
        foreach (var todo in her.Todos)
        {
            output.WriteLine(todo);
        }

        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var wcids = (Environment.GetEnvironmentVariable("LIFESTONE_RATING_KINDS") ?? "23082").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(uint.Parse);
        Span<BoltRating> lines = new BoltRating[KindRating.MostLines];
        foreach (var wcid in wcids)
        {
            var kind = Bestiary.Find(wcid);
            Assert.NotNull(kind);
            var count = KindRating.AllLines(her, kind, lines);
            output.WriteLine(string.Create(c, $"== {kind.Identity.Name} ({wcid}): health {kind.Vitals.MaxHealth}, Magic Defense {kind.Defence.MagicDefence}"));
            foreach (var line in lines[..Math.Min(count, lines.Length)].ToArray().Where(l => l.Kills).OrderBy(l => l.SecondsPerKill).Take(12))
            {
                output.WriteLine(string.Create(c, $"  {line.Bolt.Name}{(line.Vulnerable ? " +vuln" : string.Empty)}: casts {line.CastChance:P1} lands {line.LandChance:P1} hit {line.MeanHit:0.#} (sd {Math.Sqrt(line.HitVariance):0.#}) x{line.Resist:0.###}; {line.CastsToKill:0.##} casts, {line.SecondsPerKill:0.#} s, {line.ManaPerKill:0.#} mana a kill; {line.XpPerSecond:0} xp/s"));
            }

            var i = Incoming.Of(her, kind, times, paces);
            var t = times.Of(wcid, kind.Identity.Name);
            output.WriteLine(string.Create(c, $"  on her: {i.PerSecond:0.###}/s (strikes {i.Melee.PerSecond:0.###}/s: {t.HitsPerSecond * 60:0.#} a minute, {i.Melee.HitsPerSecond * 60:0.#} land, mean {i.Melee.MeanHit:0.##}, largest {i.Melee.LargestHit:0}, vs 0x{i.DamageType:X}; spells {i.Spells.PerSecond:0.###}/s: {i.Spells.HitsPerSecond * 60:0.##} land a minute, mean {i.Spells.MeanHit:0.#}, largest {i.Spells.LargestHit:0.#}); p95 hit {i.P95Hit:0.#}; pace {i.PaceMetresPerSecond:0.##} m/s, wakes at {i.WakeMetres:0.#} m"));
            output.WriteLine("  " + t.Why);
        }
    }
}
