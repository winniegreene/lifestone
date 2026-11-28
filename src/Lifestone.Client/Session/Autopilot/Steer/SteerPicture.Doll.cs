using System.Globalization;
using System.Text.Json;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// The <c>doll</c> and <c>examine</c> sections (docs/autopilot-steer-contract.md, "The doll and examine sheets"): the paper doll's layout with what each slot shows, and the examination window's lines for one item. Positions,
/// backgrounds and lines come from the game's own windows (<see cref="ISteerDollUi"/>); with none, those fields are null and the lines empty.
/// </summary>
public static partial class SteerPicture
{
    /// <summary>The doll section's name.</summary>
    public const string DollSection = "doll";

    /// <summary>The examine section's name; it takes the <c>guid</c> argument (<see cref="SteerSheetArgs.Guid"/>).</summary>
    public const string ExamineSection = "examine";

    private static void WriteDollSheet(Utf8JsonWriter w, IGameSessionView session, ISteerDollUi? ui)
    {
        var state = session.State;
        var layout = ui?.Doll();
        if (layout is null)
        {
            w.WriteNull("panel");
            w.WriteNull("figure");
        }
        else
        {
            w.WriteStartObject("panel");
            w.WriteNumber("w", layout.W);
            w.WriteNumber("h", layout.H);
            WriteImages(w, layout.Backgrounds);
            w.WriteEndObject();
            w.WritePropertyName("figure");
            WriteBox(w, layout.Figure);
        }

        w.WriteString("gear", SteerGearHash.Of(state));
        var equipped = state.Self.Inventory.Equipped;
        state.Self.Qualities.TryGetInt(GamePaperDoll.AetheriaBitfieldProperty, out var aetheria);
        w.WriteStartArray("slots");
        foreach (var slot in GamePaperDoll.SlotTable)
        {
            w.WriteStartObject();
            w.WriteString("slot", slot.Name);
            w.WriteBoolean("shown", GamePaperDoll.FigureViewShows(slot, aetheria));
            var laid = layout?.Slots.FirstOrDefault(s => s.Mask == slot.Mask && s.Slot == slot.Name);
            foreach (var (key, value) in new[] { ("x", laid?.Box.X), ("y", laid?.Box.Y), ("w", laid?.Box.W), ("h", laid?.Box.H) })
            {
                WriteNullable(w, key, value);
            }

            if (laid is null)
            {
                w.WriteNull("background");
                w.WriteNull("backgrounds");
            }
            else
            {
                WriteImages(w, laid.Backgrounds);
            }

            var shown = GamePaperDoll.ShownIn(slot.Mask, equipped, state.Objects);
            if (shown != 0 && state.Objects.TryGet(shown, out var item))
            {
                w.WriteString("guid", SteerJson.Guid(shown));
                w.WriteString("name", item.Name);
                WriteIcon(w, item);
            }
            else
            {
                w.WriteNull("guid");
                w.WriteNull("name");
                w.WriteNull("icon");
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteExamineSheet(Utf8JsonWriter w, IGameSessionView session, in SteerSheetArgs args)
    {
        var state = session.State;
        var guid = args.Guid ?? 0;
        WorldObject? item = guid != 0 && state.Objects.TryGet(guid, out var found) ? found : null;
        Appraisal? appraisal = guid != 0 && session.TryGetAppraisal(guid, out var held) && !held.IsNotFound ? held : null;
        var name = appraisal?.Name is { Length: > 0 } an ? an : item?.Name is { Length: > 0 } on ? on : null;
        w.WriteString("guid", guid == 0 ? null : SteerJson.Guid(guid));
        w.WriteString("name", name);
        w.WriteBoolean("appraised", appraisal is not null);
        w.WriteString("appraised_utc", appraisal is null ? null : SteerJson.Utc(session.Clock.Time.GetUtcNow() - TimeSpan.FromSeconds(Math.Max(0, session.Clock.Now - appraisal.ReceivedAt))));
        if (item is null)
        {
            w.WriteNull("icon");
        }
        else
        {
            WriteIcon(w, item);
        }

        if (args.Ui?.ExamineWindow() is { } window)
        {
            w.WriteStartObject("window");
            w.WriteNumber("w", window.W);
            w.WriteNumber("h", window.H);
            WriteImages(w, window.Backgrounds);
            w.WriteString("title", name ?? "???"); // gmExaminationUI::SetTitleText: the window's title is the object's name, "???" when it has none (GameExaminePanel.Fill)
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("window");
        }

        w.WriteStartArray("lines");
        if (appraisal is not null && args.Ui?.ItemLines(guid, appraisal) is { } lines)
        {
            foreach (var line in lines)
            {
                w.WriteStartObject();
                w.WriteString("text", line.Text);
                w.WriteString("color", line.Rgb is { } rgb ? "#" + rgb.ToString("x6", CultureInfo.InvariantCulture) : null);
                w.WriteEndObject();
            }
        }

        w.WriteEndArray();
    }

    /// <summary>The icon's fields as the gear page's <c>/icon/&lt;id&gt;?u=&amp;o=&amp;t=&amp;e=</c> takes them, composed as the item lists compose them (<see cref="GameInventoryPage.IconOf"/>).</summary>
    private static void WriteIcon(Utf8JsonWriter w, WorldObject item)
    {
        var icon = GameInventoryPage.IconOf(item);
        w.WriteStartObject("icon");
        w.WriteString("id", SteerJson.Guid(icon.IconId)); // the /icon/<id> path's id, as 0x06xxxxxx
        w.WriteNumber("u", icon.UnderlayId);
        w.WriteNumber("o", icon.OverlayId);
        w.WriteNumber("t", icon.ItemType);
        w.WriteNumber("e", icon.UiEffects);
        w.WriteEndObject();
    }

    private static void WriteBox(Utf8JsonWriter w, SteerBox box)
    {
        w.WriteStartObject();
        w.WriteNumber("x", box.X);
        w.WriteNumber("y", box.Y);
        w.WriteNumber("w", box.W);
        w.WriteNumber("h", box.H);
        w.WriteEndObject();
    }

    /// <summary><c>background</c>, the bottom image (null for none), and <c>backgrounds</c>, every layout image back to front with its box.</summary>
    private static void WriteImages(Utf8JsonWriter w, IReadOnlyList<SteerImage> images)
    {
        w.WriteString("background", images.Count == 0 ? null : SteerJson.Guid(images[0].Image));
        w.WriteStartArray("backgrounds");
        foreach (var image in images)
        {
            w.WriteStartObject();
            w.WriteString("image", SteerJson.Guid(image.Image));
            w.WriteNumber("x", image.Box.X);
            w.WriteNumber("y", image.Box.Y);
            w.WriteNumber("w", image.Box.W);
            w.WriteNumber("h", image.Box.H);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }
}
