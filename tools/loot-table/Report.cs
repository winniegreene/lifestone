using System.Globalization;
using System.Text;
using ClientTable = Lifestone.Client.Session.Mage.LootTable;

namespace Lifestone.LootTable;

/// <summary>The readable reports beside the tables.</summary>
internal static class Report
{
    /// <summary>One ground's table as markdown: the kinds a corpse shows, and the floor of the reference cycle.</summary>
    public static string Ground(Job job, ClientTable table, ReferenceCycle cycle)
    {
        var floor = table.FloorFor(cycle.RoomBurden, cycle.Slots, cycle.Corpses);
        var s = new StringBuilder();
        s.Append(CultureInfo.InvariantCulture, $"# Loot table: {job.Title}\n\n");
        s.Append(CultureInfo.InvariantCulture, $"Written by {table.Source}. {table.Corpses} corpses, seed {table.Seed}; creatures (share of the corpses): {string.Join("; ", table.Creatures)}.{(job.Band is null ? string.Empty : $" Ladder rung {job.Band}.")}\n\n");
        s.Append(CultureInfo.InvariantCulture, $"A corpse: {table.ItemsPerCorpse:0.##} items, payout {table.PayoutPerCorpse:0} at {job.SoldAt}.\n\n");
        s.Append(CultureInfo.InvariantCulture, $"Reference cycle ({cycle}): the table's floor is **{(floor is null ? "none (everything fits)" : floor.Price)}**.\n\n");
        s.Append("| take | kind (name) | key | a corpse | Value mean (sd) | min-max | burden | payout mean (sd) | payout/burden | share of payout | left by a standing rule |\n|---|---|---|---|---|---|---|---|---|---|---|\n");
        var total = table.Rows.Sum(r => r.MeanPayout * r.Count);
        foreach (var r in table.Rows)
        {
            var take = r.LeftBy >= 0.5 ? "left (rule)" : r.MeanPayout <= 0 ? "no sale" : Takes(floor, r) ? "take" : "leave";
            s.Append(CultureInfo.InvariantCulture, $"| {take} | {r.Name} | {r.Key} | {r.PerCorpse:0.###} | {r.MeanValue:0} ({r.SdValue:0}) | {r.MinValue}-{r.MaxValue} | {r.MeanBurden:0.#} | {r.MeanPayout:0} ({r.SdPayout:0}) | {Ratio(r.PayoutPerBurden)} | {(total <= 0 ? 0 : r.MeanPayout * r.Count / total):P1} | {r.LeftBy:P0} |\n");
        }

        s.Append("\nThe steps (sold items only, the standing rules' leaves out):\n\n| payout/burden at least | items a corpse | burden a corpse | payout a corpse |\n|---|---|---|---|\n");
        foreach (var step in table.Steps)
        {
            s.Append(CultureInfo.InvariantCulture, $"| {step.MinPayoutPerBurden:0.##} | {step.ItemsPerCorpse:0.###} | {step.BurdenPerCorpse:0.#} | {step.PayoutPerCorpse:0} |\n");
        }

        s.Append("\n'take' and 'leave' price a kind's mean burden and its slot at the reference floor against its mean payout; the live rule reads none of it: her settings file's [Loot] lines, worked out by the floors command, are its floors (docs/loot-table.md).\n");
        return s.ToString();
    }

    /// <summary>The rank's summary: per ground, the floor of the reference cycle and the kinds worth taking.</summary>
    public static string Summary(IReadOnlyList<(Job Job, ClientTable Table)> written, Options options)
    {
        var cycle = options.Cycle;
        var s = new StringBuilder();
        s.Append(CultureInfo.InvariantCulture, $"# Loot tables: what is worth taking\n\nWritten by tools\\loot-table.ps1 rank{(options.Level is { } l ? $" --level {l}" : string.Empty)}{(options.DungeonFit is null ? string.Empty : " --dungeon-fit")} ({options.Corpses} corpses a table, seed {options.Seed}). Reference cycle: {cycle}.\n\n");
        s.Append("| table | rung | items / corpse | payout / corpse | floor | kept a corpse: payout, burden, items | worth taking (payout/burden, a corpse) | left |\n|---|---|---|---|---|---|---|---|\n");
        foreach (var (job, table) in written)
        {
            var floor = table.FloorFor(cycle.RoomBurden, cycle.Slots, cycle.Corpses);
            var kept = table.Sold.Where(x => floor is null || !ClientTable.Under(floor, x[0], x[1], x[2] == 1 ? 0u : 0x1000u)).ToList();
            var take = table.Rows.Where(r => r.LeftBy < 0.5 && r.MeanPayout > 0 && Takes(floor, r)).OrderByDescending(r => r.MeanPayout * r.PerCorpse).Take(6)
                .Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Name} ({Ratio(r.PayoutPerBurden)}, {r.PerCorpse:0.##})"));
            var leave = table.Rows.Where(r => r.LeftBy < 0.5 && r.MeanPayout > 0 && !Takes(floor, r)).OrderByDescending(r => r.MeanBurden * r.PerCorpse).Take(4)
                .Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Name} ({Ratio(r.PayoutPerBurden)})"));
            s.Append(CultureInfo.InvariantCulture, $"| {job.Key} | {job.Band ?? "-"} | {table.ItemsPerCorpse:0.##} | {table.PayoutPerCorpse:0} | {(floor is null ? "none" : floor.Price)} | {kept.Sum(x => x[0]) / (double)table.Corpses:0}, {kept.Sum(x => x[1]) / (double)table.Corpses:0}, {kept.Count / (double)table.Corpses:0.##} | {string.Join("; ", take)} | {string.Join("; ", leave)} |\n");
        }

        return s.ToString();
    }

    /// <summary>True when a kind's mean payout reaches the floor's price of its mean burden and its slot.</summary>
    private static bool Takes(Lifestone.Client.Session.Mage.LootTableFloor? floor, Lifestone.Client.Session.Mage.LootTableRow r) =>
        floor is null || !ClientTable.Under(floor, (long)Math.Round(r.MeanPayout), (long)Math.Round(r.MeanBurden), Lifestone.Client.Session.Mage.CorpseLootKey.Parse(r.Key).ItemType);

    private static string Ratio(double r) => double.IsPositiveInfinity(r) ? "weightless" : r.ToString("0.#", CultureInfo.InvariantCulture);
}
