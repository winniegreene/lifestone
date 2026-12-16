using System.Globalization;
using System.Text;
using System.Text.Json;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>
/// The full record of every piece of armour, clothing and jewellery she owns, written at each keep (docs/rating.md, "The gear keep", "The full record"): for each piece where it is, everything the server said of it when she
/// read it (<see cref="BotItemStats.Write"/>: the named stats and every property table), the keep's answer and its best showing in her fight score. A question about her gear is answered from this file, not from log lines.
/// </summary>
public static class GearLedger
{
    /// <summary>The file's name beside the session's log.</summary>
    public const string FileName = "gear-ledger.json";

    /// <summary>The record as JSON.</summary>
    /// <param name="plan">The keep.</param>
    /// <param name="spellName">A spell's name from the dat spell table, or null when the table has no such spell.</param>
    /// <param name="at">The time of the keep.</param>
    /// <param name="banked">Her book's record of the piece the bot holds under a number, or null.</param>
    public static string Json(GearKeepPlan plan, Func<uint, string?> spellName, DateTimeOffset at, Func<int, BankedPiece?> banked)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(spellName);
        ArgumentNullException.ThrowIfNull(banked);
        var c = CultureInfo.InvariantCulture;
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 1);
            w.WriteString("at_utc", at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", c));
            w.WriteString("ground", plan.Ground);
            w.WriteBoolean("report", plan.Report);
            w.WriteNumber("count", plan.Pieces.Count);
            w.WriteStartArray("pieces");
            foreach (var p in plan.Pieces)
            {
                var piece = p.Piece.Piece;
                w.WriteStartObject();
                w.WriteString("guid", string.Create(c, $"0x{p.Guid:X8}"));
                w.WriteString("name", piece.Name);
                w.WriteString("place", p.Piece.Place.ToString().ToLowerInvariant());
                if (p.Piece.Place == ArmourPlace.Koji)
                {
                    w.WriteNumber("bank_number", p.Piece.BankNumber);
                    w.WriteBoolean("record_whole", banked(p.Piece.BankNumber)?.Whole ?? false);
                }

                if (p.Piece.Chest != 0)
                {
                    w.WriteString("chest", string.Create(c, $"0x{p.Piece.Chest:X8}"));
                }

                w.WriteString("slot", GearKeep.SlotName(piece));
                w.WriteString("item_type", string.Create(c, $"0x{piece.ItemType:X}"));
                w.WriteString("valid_locations", string.Create(c, $"0x{piece.ValidLocations:X}"));
                w.WriteString("coverage", string.Create(c, $"0x{piece.Coverage:X}"));
                w.WriteNumber("burden", piece.Burden);
                w.WriteStartObject("keep");
                w.WriteBoolean("held", p.Held);
                w.WriteString("reason", p.Reason?.ToString());
                w.WriteString("let_go_class", p.Class.ToString());
                w.WriteNumber("key", Finite(p.Key));
                w.WriteNumber("worth", Finite(p.Worth));
                w.WriteString("ground", p.Ground);
                w.WriteBoolean("fantastic", p.Fantastic);
                w.WriteBoolean("would_let_go", p.WouldLetGo);
                w.WriteBoolean("never_lights", p.NeverLights);
                w.WriteString("stands_in_for", p.StandsInFor);
                w.WriteString("outdone_by", p.OutdoneBy);
                w.WriteString("why", p.Why);
                w.WriteEndObject();
                if (p.Showing is { } s)
                {
                    w.WriteStartObject("fight");
                    w.WriteString("in_place_of", s.Backs);
                    w.WriteString("ground", s.Ground);
                    w.WriteNumber("share", Finite(s.Share));
                    w.WriteNumber("gain_over_empty", Finite(s.Value));
                    w.WriteNumber("health_saved_a_fight", Finite(s.Saved));
                    w.WriteEndObject();
                }
                else
                {
                    w.WriteNull("fight");
                }

                w.WritePropertyName("stats");
                if (piece.Appraisal is { } a)
                {
                    BotItemStats.Write(w, a, spellName);
                }
                else
                {
                    w.WriteNullValue();
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // JSON has no infinity: a pin's key (double.MaxValue) and a NaN are written as the largest and as 0
    private static double Finite(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, -1e300, 1e300);
}
