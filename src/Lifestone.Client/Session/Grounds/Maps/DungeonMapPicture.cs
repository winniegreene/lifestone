using System.Globalization;
using System.Numerics;
using System.Text;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// A dungeon map as a picture (M7 head start, docs/dungeon-maps.md): one SVG, a panel a storey (three to a row), seen from above with north up. Each panel draws the rooms' floors, the ways between them (a letter where a
/// way leaves for another storey, the same letter where it arrives), the portals the room graph does not walk (a grey cross; flat portals left out), the doors, levers, plates and hot spots, the way in (green), the ways out
/// (red) and within (blue), every spawn slot as a dot coloured by its kind with one label a generator and kind (count, name, level, how long after a kill it returns), and the best spots numbered by rank: spot 1's clear
/// lines are drawn and the slots that notice her there ringed; any spot's lines and rings show when the pointer is on it, and every mark names itself on hover. A label that has no free place is numbered and written in
/// the panel's legend. With a ground's walk (<see cref="MapWalk"/>) it also draws the legs she walks, numbered where each ends, the cells she may not enter, the boxes her routes keep out of and, for a generated ground, the cells its pack rule cut.
/// The picture is derived from the dats and the world SQL: it stays in the cache, never committed.
/// </summary>
public static class DungeonMapPicture
{
    private const float Pad = 28f;
    private const float Head = 26f;
    private const float FontPx = 11f;
    private const float CharPx = 6.1f;
    private const float RowGap = 24f;
    private const int Columns = 3;
    private const int MostNotes = 6;

    /// <summary>Placeholders for the panel's height, known only once its legend is written; a control character no escaped text holds.</summary>
    private const string PanelHeightToken = "\u0001h\u0001", BarToken = "\u0001b\u0001", BarTextToken = "\u0001t\u0001";

    private static readonly string[] Palette = ["#c0392b", "#7d3c98", "#2471a3", "#117a65", "#b9770e", "#6e2c00", "#1a5276", "#a93226", "#0e6655", "#784212"];

    /// <summary>The map as SVG text.</summary>
    /// <param name="map">The map.</param>
    /// <param name="walk">A ground's walk to draw over it, or null.</param>
    public static string Svg(DungeonMap map, MapWalk? walk = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        var storeys = map.Storeys.Select(s => s.Name).Distinct(StringComparer.Ordinal).ToArray();
        var roomsBy = map.Rooms.ToLookup(r => r.Storey, StringComparer.Ordinal);
        var storeyOf = map.Rooms.GroupBy(r => r.Cell).ToDictionary(g => g.Key, g => g.First().Storey);
        var extent = storeys.Select(s => Bounds(roomsBy[s])).Select(b => MathF.Max(b.High.X - b.Low.X, b.High.Y - b.Low.Y)).DefaultIfEmpty(1f).Max();
        var scale = Math.Clamp(1100f / MathF.Max(extent, 1f), 5f, 16f);
        var kinds = map.Slots.Select(s => s.Wcid).Distinct().Order().Select((w, i) => (w, i)).ToDictionary(p => p.w, p => Palette[p.i % Palette.Length]);
        var letters = CrossLetters(map, storeyOf);

        var panelOf = PanelOf(map, storeyOf);
        var boxPanel = (walk?.Avoid ?? []).ToDictionary(b => b, b => map.Rooms.Count == 0 ? string.Empty : map.Rooms.MinBy(r => Vector3.DistanceSquared(r.Middle, (b.Min + b.Max) / 2f))!.Storey);
        var panels = storeys.Select(s => Panel(map, s, roomsBy[s].ToArray(), storeyOf, scale, kinds, letters, [.. map.Slots.Where(x => panelOf.GetValueOrDefault(x.Id) == s)], walk, [.. boxPanel.Where(b => b.Value == s).Select(b => b.Key)])).ToList();
        var body = new StringBuilder();
        // A cut cell that is no room of the map has no floor to draw the cut on: it is named, not left out.
        var all = walk is null ? [] : walk.Notes.Concat((walk.Cuts ?? []).Where(c => !storeyOf.ContainsKey(c.Cell)).Select(c => Invariant($"the cut cell 0x{c.Cell:X8} is no room of the map"))).ToArray();
        IReadOnlyList<string> notes = all.Length <= MostNotes ? all : [.. all.Take(MostNotes - 1), Invariant($"and {all.Length - MostNotes + 1} more (the tours run prints every one)")];
        var y = walk is null ? 64f : 82f + (notes.Count * (FontPx + 4));
        var width = 0f;
        for (var row = 0; row < panels.Count; row += Columns)
        {
            var x = 16f;
            var tallest = 0f;
            foreach (var panel in panels.Skip(row).Take(Columns))
            {
                body.Append(Invariant($"<g transform=\"translate({x:0.#},{y:0.#})\">")).Append(panel.Text).Append("</g>\n");
                x += panel.Width + RowGap;
                tallest = MathF.Max(tallest, panel.Height);
            }

            width = MathF.Max(width, x);
            y += tallest + RowGap;
        }

        var svg = new StringBuilder();
        svg.Append(Invariant($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{MathF.Max(width, 900f):0}\" height=\"{y:0}\" viewBox=\"0 0 {MathF.Max(width, 900f):0} {y:0}\" font-family=\"Segoe UI, Arial, sans-serif\" font-size=\"{FontPx}\">\n"));
        svg.Append("<style>.spot .more{display:none}.spot:hover .more{display:inline}.spot:hover .star{stroke:#000;stroke-width:2}text{paint-order:stroke;stroke:#fff;stroke-width:3px;stroke-linejoin:round}</style>\n");
        svg.Append(Invariant($"<rect width=\"100%\" height=\"100%\" fill=\"#fbfaf7\"/>\n"));
        svg.Append(Invariant($"<text x=\"16\" y=\"26\" font-size=\"18\" font-weight=\"600\">{Escape(map.Header.Name)}</text>\n"));
        svg.Append(Invariant($"<text x=\"16\" y=\"46\" fill=\"#444\">{Escape(Subtitle(map))}</text>\n"));
        if (walk is not null)
        {
            svg.Append("<defs><pattern id=\"nogo\" width=\"6\" height=\"6\" patternUnits=\"userSpaceOnUse\" patternTransform=\"rotate(45)\"><line x1=\"0\" y1=\"0\" x2=\"0\" y2=\"6\" stroke=\"#c0392b\" stroke-width=\"2\"/></pattern>"
                + Invariant($"<pattern id=\"cut\" width=\"5\" height=\"5\" patternUnits=\"userSpaceOnUse\"><line x1=\"0\" y1=\"2.5\" x2=\"5\" y2=\"2.5\" stroke=\"{CutColour}\" stroke-width=\"1.6\"/></pattern></defs>\n"));
            svg.Append(Invariant($"<text x=\"16\" y=\"64\" fill=\"{TourColour}\">{Escape(WalkLine(walk))}</text>\n"));
            for (var i = 0; i < notes.Count; i++)
            {
                svg.Append(Invariant($"<text x=\"16\" y=\"{80 + (i * (FontPx + 4)):0.#}\" fill=\"#922b21\">not drawn: {Escape(notes[i])}</text>\n"));
            }
        }

        svg.Append(body);
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    /// <summary>What a way is, with what a jump or a drop asks of her.</summary>
    private static string WayNote(MapWay way) =>
        way.NeedMetres is 0f ? "walk across a floor another cell holds"
        : way.Kind == "plate-jump" && way.NeedMetres is { } over ? Invariant($"standing jump over a pressure plate (needs {over:0.##} m of flight)")
        : way.NeedMetres is { } need ? Invariant($"jump over a pit (needs {need:0.##} m of flight)")
        : way.DropMetres is { } drop ? Invariant($"drop of {drop:0.#} m (one way)")
        : way.Kind;

    private static string Subtitle(DungeonMap map)
    {
        var levels = map.Slots.Where(s => s.Level is not null).Select(s => s.Level!.Value).ToArray();
        var best = map.BestSpots.FirstOrDefault();
        var who = map.Header.RankedFor is { } r ? Invariant($"for {r.Character} (level {r.Level})") : "not ranked yet";
        return Invariant($"{map.Rooms.Count} rooms, {map.Slots.Count} spawns{(levels.Length > 0 ? $", levels {levels.Min()} to {levels.Max()}" : string.Empty)}; ")
            + (best is null ? $"no best spot {who}" : Invariant($"best spot {best.XpPerHour:N0} XP an hour {who}"))
            + Invariant($"; cell 0x{map.Header.Arrival:X8}; north is up");
    }

    /// <summary>
    /// The panel each spawn is drawn in: its cell's storey; else the storey of the cell its body stands in (<see cref="MapSlot.StandsIn"/>); else the nearest room's (a bridge or ramp whose cell holds no floor of its own, or a cell past
    /// a closed way).
    /// </summary>
    private static Dictionary<int, string> PanelOf(DungeonMap map, Dictionary<uint, string> storeyOf)
    {
        var panel = new Dictionary<int, string>();
        foreach (var slot in map.Slots)
        {
            if (storeyOf.TryGetValue(slot.Cell, out var storey) || (slot.StandsIn is { } body && storeyOf.TryGetValue(body, out storey)))
            {
                panel[slot.Id] = storey;
            }
            else if (map.Rooms.Count > 0)
            {
                panel[slot.Id] = map.Rooms.MinBy(r => Vector3.DistanceSquared(r.Middle, slot.Point))!.Storey;
            }
        }

        return panel;
    }

    private const string TourColour = "#7d3c98", HoldColour = "#117a65", OutColour = "#922b21", CutColour = "#566573";

    /// <summary>The walk's own line under the title: the ground, the tour's stops and metres, the hold spots or that there is none, the walk out, and what was cut.</summary>
    private static string WalkLine(MapWalk walk)
    {
        var tour = walk.Legs.Where(l => l.Kind is MapWalkKind.Tour or MapWalkKind.TourAgain).ToArray();
        var text = Invariant($"{walk.Name}: the tour (purple) {walk.Stops.Count(s => s.Kind == MapWalkKind.Tour)} stops, {walk.TourInMetres:0} m in from the arrival, {walk.TourRoundMetres:0} m a round, {tour.Sum(l => l.Jumps)} jumps");
        foreach (var hold in walk.Legs.Where(l => l.Kind == MapWalkKind.Hold))
        {
            text += Invariant($"; hold spot {hold.Order} (teal) {hold.Metres:0} m in");
        }

        var heldCut = (walk.Cuts ?? []).Count(c => c.Kind == MapWalkKind.Hold);
        if (!walk.Stops.Any(s => s.Kind == MapWalkKind.Hold))
        {
            text += heldCut == 0 ? "; no hold spot" : "; no hold spot (the ranked one was cut: the struck H)";
        }

        foreach (var exit in walk.Legs.Where(l => l.Kind == MapWalkKind.Out))
        {
            text += Invariant($"; the way out (red) {exit.Metres:0} m");
        }

        text += Invariant($"; no-go cells (hatched): {walk.NoGo.Count}; avoid boxes: {walk.Avoid.Count}");
        return walk.Cuts is null ? text : text + Invariant($"; tour cells cut for their packs (grey bars): {walk.Cuts.Count(c => c.Kind == MapWalkKind.Tour)}, {walk.CutCellsOnTheTour.Count} of them on the tour's legs");
    }

    private static (string Colour, string Dash, float Width, string What) Stroke(MapWalkLeg leg) => leg.Kind switch
    {
        MapWalkKind.Tour => (TourColour, string.Empty, 2f, Invariant($"tour leg {leg.Order}")),
        MapWalkKind.TourAgain => (TourColour, " stroke-dasharray=\"2 3\"", 1.6f, "the tour's last stop back to its first"),
        MapWalkKind.Hold => (HoldColour, " stroke-dasharray=\"7 3\"", 2.2f, Invariant($"the walk in to hold spot {leg.Order}")),
        _ => (OutColour, " stroke-dasharray=\"7 3\"", 2.2f, "the walk to the way out"),
    };

    private sealed record PanelText(string Text, float Width, float Height);

    private static PanelText Panel(DungeonMap map, string storey, MapRoom[] rooms, Dictionary<uint, string> storeyOf, float scale, Dictionary<uint, string> kinds, Dictionary<(uint, uint), string> letters, MapSlot[] slots, MapWalk? walk, MapWalkBox[] boxes)
    {
        var (low, high) = Bounds(rooms);
        foreach (var slot in slots)
        {
            // A spawn off the floors drawn (a bridge's cell, a cell past a closed way) widens the panel to it.
            low = Vector2.Min(low, new Vector2(slot.Point.X, slot.Point.Y));
            high = Vector2.Max(high, new Vector2(slot.Point.X, slot.Point.Y));
        }

        var width = ((high.X - low.X) * scale) + (2 * Pad);
        var height = ((high.Y - low.Y) * scale) + (2 * Pad) + Head;
        Vector2 P(Vector3 v) => new(Pad + ((v.X - low.X) * scale), Head + Pad + ((high.Y - v.Y) * scale));
        var cells = rooms.Select(r => r.Cell).ToHashSet();
        bool Here(uint cell) => cells.Contains(cell);
        var labels = new List<RectangleF>();
        var legend = new List<string>();
        foreach (var spot in map.BestSpots.Where(b => Here(b.Cell)))
        {
            labels.Add(Box(P(spot.Point), 10)); // the stars are drawn last, over the rest, but their places are kept from the start
        }

        foreach (var at in (walk?.Stops ?? []).Where(x => Here(x.Cell)).Select(x => x.Point).Concat((walk?.Cuts ?? []).Where(c => c.Point is not null && Here(c.Cell)).Select(c => c.Point!.Value)))
        {
            labels.Add(Box(P(at), 9)); // as the stars: a walk's stops keep their places
        }

        var s = new StringBuilder();
        s.Append(Invariant($"<rect x=\"0\" y=\"0\" width=\"{width:0.#}\" height=\"{PanelHeightToken}\" fill=\"#fff\" stroke=\"#bbb\"/>"));
        s.Append(Invariant($"<text x=\"8\" y=\"17\" font-weight=\"600\">{Escape(storey)} · {rooms.Length} rooms</text>"));
        North(s, width - 18f, Head + 6f);

        foreach (var room in rooms)
        {
            foreach (var floor in room.Floors)
            {
                s.Append("<polygon fill=\"#e9e4d8\" stroke=\"#9a917c\" stroke-width=\"0.6\" points=\"").Append(string.Join(' ', floor.Select(v => Pt(P(v))))).Append("\"><title>").Append(Invariant($"0x{room.Cell:X8}, {room.Area:0} m²")).Append("</title></polygon>");
            }
        }

        if (walk is not null)
        {
            // The tour cells the pack rule cut, barred over their floors, each cell one mark that says why. A cut cell is one she may walk through; a no-go cell is not, and is hatched over it.
            var onTheTour = walk.CutCellsOnTheTour.ToHashSet();
            foreach (var cut in (walk.Cuts ?? []).Where(c => c.Kind == MapWalkKind.Tour && Here(c.Cell)))
            {
                s.Append("<g>");
                foreach (var floor in rooms.Where(r => r.Cell == cut.Cell).SelectMany(r => r.Floors))
                {
                    s.Append(Invariant($"<polygon fill=\"url(#cut)\" fill-opacity=\"0.6\" stroke=\"{CutColour}\" stroke-width=\"0.8\" stroke-dasharray=\"2 2\" points=\"")).Append(string.Join(' ', floor.Select(v => Pt(P(v))))).Append("\"/>");
                }

                s.Append(Invariant($"<title>cut from the tour: 0x{cut.Cell:X8}: {Escape(cut.Reason)}{(onTheTour.Contains(cut.Cell) ? "; a tour leg still walks through it" : string.Empty)}</title></g>"));
            }

            // The cells she may not enter, hatched over their floors; the boxes her routes keep out of.
            var noGo = walk.NoGo.ToHashSet();
            foreach (var room in rooms.Where(r => noGo.Contains(r.Cell)))
            {
                foreach (var floor in room.Floors)
                {
                    s.Append("<polygon fill=\"url(#nogo)\" fill-opacity=\"0.55\" stroke=\"#c0392b\" stroke-width=\"0.8\" points=\"").Append(string.Join(' ', floor.Select(v => Pt(P(v))))).Append("\"><title>").Append(Invariant($"no-go cell 0x{room.Cell:X8}")).Append("</title></polygon>");
                }
            }

            foreach (var box in boxes)
            {
                var (a, b) = (P(new Vector3(box.Min.X, box.Max.Y, 0f)), P(new Vector3(box.Max.X, box.Min.Y, 0f)));
                s.Append(Invariant($"<rect x=\"{a.X:0.#}\" y=\"{a.Y:0.#}\" width=\"{b.X - a.X:0.#}\" height=\"{b.Y - a.Y:0.#}\" fill=\"#c0392b\" fill-opacity=\"0.18\" stroke=\"#c0392b\" stroke-width=\"1.4\" stroke-dasharray=\"3 2\"><title>avoid: {Escape(box.Name)}</title></rect>"));
            }
        }

        foreach (var way in map.Ways.Where(w => Here(w.From)))
        {
            var from = P(way.Approach ?? way.Push);
            if (Here(way.To) && (way.NeedMetres is not null || way.DropMetres is not null))
            {
                // A jump over a pit or a drop on one storey is drawn bold and dashed, and names what it asks of her.
                var colour = way.NeedMetres is not null ? "#d35400" : "#7b241c";
                s.Append(Invariant($"<line x1=\"{from.X:0.#}\" y1=\"{from.Y:0.#}\" x2=\"{P(way.Push).X:0.#}\" y2=\"{P(way.Push).Y:0.#}\" stroke=\"{colour}\" stroke-width=\"2.2\" stroke-dasharray=\"4 2\"><title>{Escape(WayNote(way))}: 0x{way.From:X8} to 0x{way.To:X8}</title></line>"));
            }
            else if (Here(way.To))
            {
                s.Append(Invariant($"<line x1=\"{from.X:0.#}\" y1=\"{from.Y:0.#}\" x2=\"{P(way.Push).X:0.#}\" y2=\"{P(way.Push).Y:0.#}\" stroke=\"#b5ad99\" stroke-width=\"1\"/>"));
            }
            else if (letters.TryGetValue(Pair(way.From, way.To), out var letter))
            {
                Tag(s, labels, from, letter, Invariant($"{WayNote(way)} to {storeyOf.GetValueOrDefault(way.To, "another part")}: 0x{way.From:X8} to 0x{way.To:X8}"), "#5d6d7e");
            }
        }

        foreach (var way in map.Ways.Where(w => Here(w.To) && !Here(w.From)))
        {
            if (letters.TryGetValue(Pair(way.From, way.To), out var letter))
            {
                Tag(s, labels, P(way.Push), letter, Invariant($"{WayNote(way)} from {storeyOf.GetValueOrDefault(way.From, "another part")}: 0x{way.From:X8} to 0x{way.To:X8}"), "#5d6d7e");
            }
        }

        foreach (var c in map.Closed.Where(c => Here(c.From) && c.Centre is not null && c.Cause != "flat-portal"))
        {
            var at = P(c.Centre!.Value);
            s.Append(Invariant($"<path d=\"M{at.X - 3:0.#},{at.Y - 3:0.#}l6,6m0,-6l-6,6\" stroke=\"#999\" stroke-width=\"1.4\"><title>closed: {c.Cause}, 0x{c.From:X8} to 0x{c.To:X8}</title></path>"));
        }

        foreach (var o in (map.Objects ?? []).Where(o => Here(o.Cell)))
        {
            var at = P(o.Point);
            var (fill, mark) = o.Kind switch { "door" => ("#6e2c00", "D"), "lever" => ("#5b2c6f", "L"), "plate" => ("#ca6f1e", "P"), _ => ("#922b21", "H") };
            s.Append(Invariant($"<g><rect x=\"{at.X - 5:0.#}\" y=\"{at.Y - 5:0.#}\" width=\"10\" height=\"10\" rx=\"2\" fill=\"{fill}\"/><text x=\"{at.X:0.#}\" y=\"{at.Y + 3.5:0.#}\" font-size=\"8\" fill=\"#fff\" stroke=\"none\" text-anchor=\"middle\">{mark}</text><title>{Escape(o.Kind)}: {Escape(o.Name)} (wcid {o.Wcid}){(o.Links.Count > 0 ? $", linked to {string.Join(", ", o.Links.Select(l => $"0x{l:X8}"))}" : string.Empty)}</title></g>"));
            labels.Add(Box(at, 6));
        }

        foreach (var entry in map.Entries.Where(e => Here(e.Destination)).GroupBy(e => e.Destination))
        {
            var at = P(entry.First().DestinationPoint);
            s.Append(Invariant($"<g><circle cx=\"{at.X:0.#}\" cy=\"{at.Y:0.#}\" r=\"7\" fill=\"#1e8449\"/><title>the way in: {Escape(string.Join("; ", entry.Select(e => Gate(e))))}</title></g>"));
            labels.Add(Box(at, 8));
            Label(s, labels, legend, at, "IN", "#1e8449", width, height);
        }

        foreach (var exit in map.Exits.Where(e => Here(e.Cell)))
        {
            var at = P(exit.Point);
            s.Append(Invariant($"<g><rect x=\"{at.X - 6:0.#}\" y=\"{at.Y - 6:0.#}\" width=\"12\" height=\"12\" fill=\"#922b21\"/><title>a way out: {Escape(exit.Name)} to 0x{exit.Destination:X8}</title></g>"));
            labels.Add(Box(at, 8));
            Label(s, labels, legend, at, "OUT", "#922b21", width, height);
        }

        foreach (var inner in map.Inner.Where(e => Here(e.Cell)))
        {
            var at = P(inner.Point);
            labels.Add(Box(at, 8));
            s.Append(Invariant($"<g><path d=\"M{at.X:0.#},{at.Y - 7:0.#}l7,7l-7,7l-7,-7z\" fill=\"#1f618d\"/><title>{Escape(inner.Name)}: to 0x{inner.Destination:X8} ({storeyOf.GetValueOrDefault(inner.Destination, "another part")})</title></g>"));
        }

        foreach (var slot in slots)
        {
            // A spawn in a room is a filled dot; one whose cell is no room of the map (a walkway, a pit's lip, a bridge's cell, past a closed way) is a ring, its title naming where it stands.
            var at = P(slot.Point);
            var inRoom = Here(slot.Cell);
            var where = inRoom ? string.Empty : slot.StandsIn is { } body ? Invariant($", in 0x{slot.Cell:X8}, standing in 0x{body:X8}") : Invariant($", in 0x{slot.Cell:X8}, no room of the map");
            s.Append(Invariant($"<circle cx=\"{at.X:0.#}\" cy=\"{at.Y:0.#}\" r=\"3.2\" fill=\"{(inRoom ? kinds[slot.Wcid] : "#fff")}\" stroke=\"{(inRoom ? "#fff" : kinds[slot.Wcid])}\" stroke-width=\"{(inRoom ? 0.8 : 1.6)}\"><title>{Escape(slot.Name)}{(slot.Level is { } l ? $", level {l}" : string.Empty)} (slot {slot.Id}{(slot.Scattered ? ", scattered round this point" : string.Empty)}{where})</title></circle>"));
            labels.Add(Box(at, 3));
        }

        var generators = map.Generators.DistinctBy(g => g.Guid).ToDictionary(g => g.Guid);
        foreach (var group in slots.GroupBy(x => (x.Generator, x.Wcid)).OrderByDescending(g => g.Count()))
        {
            var anchor = new Vector2(group.Average(x => P(x.Point).X), group.Average(x => P(x.Point).Y));
            var first = group.First();
            var text = Invariant($"{group.Count()}x {first.Name}{(first.Level is { } l ? $" L{l}" : string.Empty)}, {Returns(generators.GetValueOrDefault(group.Key.Generator))}");
            Label(s, labels, legend, anchor, text, kinds[group.Key.Wcid], width, height);
        }

        if (walk is not null)
        {
            WalkOn(s, walk, Here, P);
        }

        // The best spots last, over the rest: spot 1's lines and rings always, every spot's on hover.
        var slotsById = map.Slots.DistinctBy(x => x.Id).ToDictionary(x => x.Id);
        foreach (var spot in map.BestSpots.Where(b => Here(b.Cell)).OrderByDescending(b => b.Rank))
        {
            var at = P(spot.Point);
            var lines = new StringBuilder();
            foreach (var hit in spot.Hits.Where(slotsById.ContainsKey))
            {
                var to = P(slotsById[hit].Point);
                lines.Append(Invariant($"<line x1=\"{at.X:0.#}\" y1=\"{at.Y:0.#}\" x2=\"{to.X:0.#}\" y2=\"{to.Y:0.#}\" stroke=\"#d4a017\" stroke-width=\"1.2\" stroke-dasharray=\"4 2\"/>"));
            }

            foreach (var wake in spot.Wakes.Where(slotsById.ContainsKey))
            {
                var to = P(slotsById[wake].Point);
                lines.Append(Invariant($"<circle cx=\"{to.X:0.#}\" cy=\"{to.Y:0.#}\" r=\"7\" fill=\"none\" stroke=\"#e67e22\" stroke-width=\"1.6\"/>"));
            }

            s.Append("<g class=\"spot\">").Append(spot.Rank == 1 ? lines.ToString() : $"<g class=\"more\">{lines}</g>");
            s.Append(Invariant($"<path class=\"star\" d=\"{Star(at, 9f)}\" fill=\"#f4c430\" stroke=\"#7d6608\" stroke-width=\"1\"/><text x=\"{at.X:0.#}\" y=\"{at.Y + 3.5:0.#}\" font-size=\"9\" font-weight=\"700\" text-anchor=\"middle\" stroke=\"none\">{spot.Rank}</text>"));
            s.Append(Invariant($"<title>spot {spot.Rank}: {Escape(spot.Reason)}</title></g>"));
        }

        // The scale: ten metres.
        s.Append(Invariant($"<g><line x1=\"{Pad:0.#}\" y1=\"{BarToken}\" x2=\"{Pad + (10 * scale):0.#}\" y2=\"{BarToken}\" stroke=\"#333\" stroke-width=\"2\"/><text x=\"{Pad:0.#}\" y=\"{BarTextToken}\" fill=\"#333\">10 m</text></g>"));
        var legendTop = height;
        foreach (var line in legend)
        {
            s.Append(Invariant($"<text x=\"10\" y=\"{legendTop + 4:0.#}\">")).Append(line).Append("</text>");
            legendTop += FontPx + 4;
        }

        var total = legendTop + (legend.Count > 0 ? 6 : 0);
        var drawn = s.ToString()
            .Replace(BarToken, Invariant($"{height - 10:0.#}"), StringComparison.Ordinal)
            .Replace(BarTextToken, Invariant($"{height - 14:0.#}"), StringComparison.Ordinal)
            .Replace(PanelHeightToken, Invariant($"{total:0.#}"), StringComparison.Ordinal);
        return new PanelText(drawn, width, total);
    }

    /// <summary>
    /// The walk's legs and stops in one panel. A leg's piece is drawn where both its ends lie in the panel's rooms, and to its middle where one does (the way
    /// to another storey); each leg carries an arrowhead on its longest piece here.
    /// </summary>
    private static void WalkOn(StringBuilder s, MapWalk walk, Func<uint, bool> here, Func<Vector3, Vector2> p)
    {
        foreach (var leg in walk.Legs)
        {
            var (colour, dash, width, what) = Stroke(leg);
            var pieces = new StringBuilder();
            var (best, arrowAt, arrowAlong) = (0f, Vector2.Zero, Vector2.Zero);
            for (var i = 1; i < leg.Track.Count; i++)
            {
                var (a, b) = (leg.Track[i - 1], leg.Track[i]);
                var (inA, inB) = (here(a.Cell), here(b.Cell));
                if (!inA && !inB)
                {
                    continue;
                }

                var middle = (a.Point + b.Point) / 2f;
                var (from, to) = (p(inA ? a.Point : middle), p(inB ? b.Point : middle));
                pieces.Append(Invariant($"M{from.X:0.#},{from.Y:0.#}L{to.X:0.#},{to.Y:0.#}"));
                if (Vector2.Distance(from, to) is var length && length > best)
                {
                    (best, arrowAt, arrowAlong) = (length, (from + to) / 2f, (to - from) / length);
                }
            }

            if (pieces.Length == 0)
            {
                continue;
            }

            s.Append(Invariant($"<g><path d=\"{pieces}\" fill=\"none\" stroke=\"{colour}\" stroke-width=\"{width:0.#}\" stroke-opacity=\"0.8\" stroke-linecap=\"round\"{dash}/>"));
            if (best > 9f)
            {
                var side = new Vector2(-arrowAlong.Y, arrowAlong.X);
                var (tip, left, right) = (arrowAt + (arrowAlong * 5f), arrowAt - (arrowAlong * 4f) + (side * 3.5f), arrowAt - (arrowAlong * 4f) - (side * 3.5f));
                s.Append(Invariant($"<polygon points=\"{Pt(tip)} {Pt(left)} {Pt(right)}\" fill=\"{colour}\"/>"));
            }

            s.Append(Invariant($"<title>{Escape(what)}: {leg.Metres:0} m{(leg.Jumps > 0 ? Invariant($", {leg.Jumps} jumps") : string.Empty)}</title></g>"));
        }

        foreach (var stop in walk.Stops.Where(x => here(x.Cell)))
        {
            var at = p(stop.Point);
            var colour = stop.Kind switch { MapWalkKind.Hold => HoldColour, MapWalkKind.Out => OutColour, _ => TourColour };
            var radius = stop.Label.Length > 2 ? 8.5f : 7f;
            s.Append(Invariant($"<g><circle cx=\"{at.X:0.#}\" cy=\"{at.Y:0.#}\" r=\"{radius:0.#}\" fill=\"{(stop.Reached ? "#fff" : "#f5b7b1")}\" stroke=\"{colour}\" stroke-width=\"1.6\"/><text x=\"{at.X:0.#}\" y=\"{at.Y + 3:0.#}\" font-size=\"8\" font-weight=\"700\" fill=\"{colour}\" stroke=\"none\" text-anchor=\"middle\">{Escape(stop.Label)}</text><title>{Escape(stop.Title)}</title></g>"));
        }

        // The ranked hold spot the pack rule dropped: an H struck through, where it would have been held.
        foreach (var cut in (walk.Cuts ?? []).Where(c => c.Kind == MapWalkKind.Hold && c.Point is not null && here(c.Cell)))
        {
            var at = p(cut.Point!.Value);
            s.Append(Invariant($"<g><circle cx=\"{at.X:0.#}\" cy=\"{at.Y:0.#}\" r=\"7\" fill=\"#fff\" stroke=\"{CutColour}\" stroke-width=\"1.6\" stroke-dasharray=\"2 2\"/><text x=\"{at.X:0.#}\" y=\"{at.Y + 3:0.#}\" font-size=\"8\" font-weight=\"700\" fill=\"{CutColour}\" stroke=\"none\" text-anchor=\"middle\">H</text><line x1=\"{at.X - 6:0.#}\" y1=\"{at.Y + 6:0.#}\" x2=\"{at.X + 6:0.#}\" y2=\"{at.Y - 6:0.#}\" stroke=\"{CutColour}\" stroke-width=\"1.6\"/><title>the ranked hold spot, cut: 0x{cut.Cell:X8}: {Escape(cut.Reason)}</title></g>"));
        }
    }

    /// <summary>One letter for each pair of rooms a way joins across storeys (or parts), in the order the ways come.</summary>
    private static Dictionary<(uint, uint), string> CrossLetters(DungeonMap map, Dictionary<uint, string> storeyOf)
    {
        var letters = new Dictionary<(uint, uint), string>();
        foreach (var way in map.Ways.Where(w => storeyOf.ContainsKey(w.From) && storeyOf.ContainsKey(w.To) && storeyOf[w.From] != storeyOf[w.To]))
        {
            var key = Pair(way.From, way.To);
            if (!letters.ContainsKey(key))
            {
                letters[key] = Letter(letters.Count);
            }
        }

        return letters;
    }

    private static (uint, uint) Pair(uint a, uint b) => a < b ? (a, b) : (b, a);

    private static string Letter(int i) => i < 26 ? ((char)('A' + i)).ToString() : Letter((i / 26) - 1) + (char)('A' + (i % 26));

    private static string Returns(MapGenerator? g) => g switch
    {
        { TickSeconds: { } tick and > 0, DelaySeconds: { } delay } => Duration(SpotRanking.Returns(tick, delay)) + " to return",
        { TickSeconds: 0 } => "no timer",
        _ => "return time not in the data",
    };

    private static string Duration(double seconds) => seconds >= 120 ? Invariant($"{seconds / 60:0.#} min") : Invariant($"{seconds:0} s");

    private static string Gate(MapPortal e) =>
        Invariant($"{e.Name}{(e.MinLevel is { } min ? $", level {min}" : string.Empty)}{(e.MaxLevel is { } max ? $" to {max}" : string.Empty)}{(e.Quest is { } q ? $", quest {q}" : string.Empty)}");

    /// <summary>A small grey letter tag (a way to another storey), placed where it fits.</summary>
    private static void Tag(StringBuilder s, List<RectangleF> labels, Vector2 at, string letter, string title, string colour)
    {
        s.Append(Invariant($"<g><circle cx=\"{at.X:0.#}\" cy=\"{at.Y:0.#}\" r=\"6.5\" fill=\"{colour}\"/><text x=\"{at.X:0.#}\" y=\"{at.Y + 3.5:0.#}\" font-size=\"9\" fill=\"#fff\" stroke=\"none\" text-anchor=\"middle\">{Escape(letter)}</text><title>{Escape(title)}</title></g>"));
        labels.Add(Box(at, 7));
    }

    /// <summary>A text label near <paramref name="anchor"/> where it overlaps no other mark or label; with no free place, a number there and the text in the legend.</summary>
    private static void Label(StringBuilder s, List<RectangleF> labels, List<string> legend, Vector2 anchor, string text, string colour, float width, float height)
    {
        var w = (text.Length * CharPx) + 4;
        var h = FontPx + 3;
        foreach (var ring in (ReadOnlySpan<float>)[1f, 2f, 3.5f])
        {
            foreach (var (dx, dy) in (ReadOnlySpan<(float, float)>)[(8, -6), (8, 10), (-w - 8, -6), (-w - 8, 10), (-w / 2, -14), (-w / 2, 18)])
            {
                var box = new RectangleF(anchor.X + (dx * ring), anchor.Y + (dy * ring) - h + 3, w, h);
                if (box.X >= 2 && box.Y >= Head && box.Right <= width - 2 && box.Bottom <= height - 2 && !labels.Any(l => l.Overlaps(box)))
                {
                    labels.Add(box);
                    s.Append(Invariant($"<text x=\"{box.X + 2:0.#}\" y=\"{box.Bottom - 3:0.#}\" fill=\"{colour}\">")).Append(Escape(text)).Append("</text>");
                    return;
                }
            }
        }

        var number = Invariant($"[{legend.Count + 1}]");
        s.Append(Invariant($"<text x=\"{anchor.X + 6:0.#}\" y=\"{anchor.Y - 4:0.#}\" fill=\"{colour}\" font-weight=\"700\">{number}</text>"));
        legend.Add(Invariant($"<tspan fill=\"{colour}\" font-weight=\"700\">{number}</tspan> {Escape(text)}"));
    }

    private static void North(StringBuilder s, float x, float y) =>
        s.Append(Invariant($"<g><path d=\"M{x:0.#},{y:0.#}l5,14l-5,-4l-5,4z\" fill=\"#333\"/><text x=\"{x:0.#}\" y=\"{y + 26:0.#}\" text-anchor=\"middle\" font-size=\"9\">N</text></g>"));

    private static string Star(Vector2 c, float r)
    {
        var points = Enumerable.Range(0, 10).Select(i =>
        {
            var a = (MathF.PI / 2f) + (i * MathF.PI / 5f);
            var radius = i % 2 == 0 ? r : r * 0.45f;
            return Invariant($"{c.X + (radius * MathF.Cos(a)):0.#},{c.Y - (radius * MathF.Sin(a)):0.#}");
        });
        return "M" + string.Join("L", points) + "z";
    }

    private static (Vector2 Low, Vector2 High) Bounds(IEnumerable<MapRoom> rooms)
    {
        var all = rooms.SelectMany(r => r.Floors).SelectMany(f => f).ToArray();
        return all.Length == 0 ? (Vector2.Zero, Vector2.One) : (new Vector2(all.Min(v => v.X), all.Min(v => v.Y)), new Vector2(all.Max(v => v.X), all.Max(v => v.Y)));
    }

    private static RectangleF Box(Vector2 at, float r) => new(at.X - r, at.Y - r, 2 * r, 2 * r);

    private static string Pt(Vector2 p) => Invariant($"{p.X:0.#},{p.Y:0.#}");

    private static string Escape(string text) => text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>A rectangle of the picture, in pixels.</summary>
    private readonly record struct RectangleF(float X, float Y, float W, float H)
    {
        public float Right => X + W;

        public float Bottom => Y + H;

        public bool Overlaps(RectangleF o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
    }
}
