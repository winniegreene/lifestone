using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// The pits of a landblock a running jump crosses (M7 head start, docs/dungeon-maps.md), found on the dats with no hand: a floorless cell between two rooms whose doorways onto it stand at one height (within a step), each
/// brink the doorway's centre at its sill, the gap the flat distance between them. The run-up and the landing are laid on the jump's line as the Tusker Abode's hand-measured jump lays them (tusker-abode.json, <c>jumps</c>: run-up
/// <see cref="RunUpMetres"/> back from the brink, landing <see cref="LandingMetres"/> past the far one). The flight a jump needs is measured on each pit by the runner's own jump when the host can (<see cref="RoomJumps"/>), else
/// it is the gap and the margin the Abode's jump measured (<see cref="NeedOverGapMetres"/>). Whether a body can make the flight is its own (<c>JumpReach</c>); the map records the need.
/// </summary>
public static class PitFinder
{
    /// <summary>How far back from the brink the run starts: the Abode's hand jump's (tusker-abode.json, jumps, run_up 4 m from the brink). The converter's own setting.</summary>
    public const float RunUpMetres = 4f;

    /// <summary>How far past the far brink the landing is aimed: the Abode's hand jump's (landing 1.5 m past). The converter's own setting.</summary>
    public const float LandingMetres = 1.5f;

    /// <summary>
    /// The flight over the gap a jump needs: the Abode's measured 10.75 m over its 10.0 m gap (tusker-abode.json, jumps, need_m: the shortest landing flight 10.06 m by the client's own physics, PitJumpDatTests, and Lifestone's
    /// 0.69 m margin). Taken only where no trial measures the pit (<see cref="Find"/>'s <c>measure</c>).
    /// </summary>
    public const float NeedOverGapMetres = 0.75f;

    /// <summary>The height over the sill at which a jump's line is swept (<see cref="Find"/>'s <c>clear</c>): a jumping body's middle. The converter's own setting.</summary>
    public const float LineHeightMetres = 1f;

    /// <summary>How far inside each brink the jump's line is swept from and to, so its ends stand in the rooms. The converter's own setting.</summary>
    public const float LineInsetMetres = 0.3f;

    /// <summary>Every pit of <paramref name="graph"/>'s landblock: one a floorless cell and pair of rooms, both directions, in the cells' order.</summary>
    /// <param name="graph">The landblock's room graph (its planner reads the doorways).</param>
    /// <param name="clear">Whether a jump's line is open (the host's physics sweep of a body-wide sphere from brink to brink at <see cref="LineHeightMetres"/>: a railing or a wall across the pit is no jump), or null to take every pit.</param>
    /// <param name="measure">
    /// One direction of a jump measured by the host's trial of the runner's own jump (<see cref="RoomJumps.Measure"/>: the shortest landing flight and the run-up it ran from), or null when none lands; null to take the gap and
    /// the Abode's margin. A pit is kept when both directions land, with the longer of the two and <see cref="RoomJumps.MarginMetres"/> as its need (0 when both ways a body walks across).
    /// </param>
    public static IReadOnlyList<PitJump> Find(RoomGraph graph, Func<PitJump, bool>? clear = null, Func<DirectedJump, JumpMeasure?>? measure = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var cells = graph.Cells;
        var planner = graph.Planner;
        var pits = new List<PitJump>();
        foreach (var pit in cells.Cells.Where(c => cells.GetStructure(c).Floors.Count == 0).OrderBy(c => c.Id))
        {
            // The rooms with a floor whose doorway opens onto the pit, each with the brink: the doorway's centre at its sill (the room's own portal into the pit).
            var sides = new List<(uint Room, Vector3 Brink)>();
            foreach (var portal in pit.Portals.Where(p => !p.LeadsOutside))
            {
                if (cells.GetCell(portal.OtherCellId) is not { } room || cells.GetStructure(room).Floors.Count == 0 || sides.Any(s => s.Room == room.Id))
                {
                    continue;
                }

                var back = room.Portals.FirstOrDefault(p => p.OtherCellId == pit.Id);
                if (back.OtherCellId != pit.Id || planner.DoorwayOf(room, back) is not { } door)
                {
                    continue;
                }

                sides.Add((room.Id, door.Centre with { Z = door.Sill }));
            }

            for (var i = 0; i < sides.Count; i++)
            {
                for (var j = i + 1; j < sides.Count; j++)
                {
                    var (a, b) = (sides[i], sides[j]);
                    var flat = new Vector2(b.Brink.X - a.Brink.X, b.Brink.Y - a.Brink.Y);
                    var gap = flat.Length();
                    if (gap < 1e-3f || MathF.Abs(a.Brink.Z - b.Brink.Z) > CellRoutePlanner.StepUpMetres)
                    {
                        continue; // one doorway, or two at different heights: a drop, not a jump
                    }

                    var along = new Vector3(flat.X / gap, flat.Y / gap, 0f);
                    var jump = new PitJump(
                        string.Create(CultureInfo.InvariantCulture, $"pit 0x{pit.Id:X8}"),
                        pit.Id,
                        gap,
                        gap + NeedOverGapMetres,
                        new PitJumpSide(a.Room, a.Brink, a.Brink - (along * RunUpMetres), a.Brink - (along * LandingMetres)),
                        new PitJumpSide(b.Room, b.Brink, b.Brink + (along * RunUpMetres), b.Brink + (along * LandingMetres)));
                    if (clear?.Invoke(jump) == false)
                    {
                        continue;
                    }

                    if (measure is not null)
                    {
                        // Each direction's own landing: a pit only one way lands (or neither) is no jump the walk plans. Each side's run-up is the one its direction's run started from; a pit both ways walked across needs
                        // no flight (need 0: its floor is another cell's).
                        var (there, back) = (measure(jump.Directions[0]), measure(jump.Directions[1]));
                        if (there is not { } ab || back is not { } ba)
                        {
                            continue;
                        }

                        var longest = MathF.Max(ab.FlightMetres, ba.FlightMetres);
                        jump = jump with
                        {
                            NeedMetres = longest > 0f ? longest + RoomJumps.MarginMetres : 0f,
                            A = jump.A with { RunUp = a.Brink - (along * ab.RunUpMetres) },
                            B = jump.B with { RunUp = b.Brink + (along * ba.RunUpMetres) },
                        };
                    }

                    pits.Add(jump);
                }
            }
        }

        return pits;
    }
}
