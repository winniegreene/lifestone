using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;

namespace Lifestone.Client.Session.Grounds.Maps;

public static partial class SpotRanking
{
    /// <summary>What waking the creature of a slot brings on one who goes to his creatures (<see cref="SpotHer.Calls"/>), and why he does not survive it, or null when he does; a count of 0 for one whose pulls are not counted.</summary>
    internal static (int Count, string? Why) Pull(DungeonMap map, SpotHer her, int slot) => new Context(map, her, null).PullOf(slot);

    /// <summary>The pulls of one who goes to his creatures, counted on the map's slots as his hunt counts them in the game (docs/rating.md section 16, "On a ground").</summary>
    private sealed partial class Context
    {
        private readonly Dictionary<int, (int Count, string? Why)> _pulls = [];
        private List<WakeCreature>? _standing;

        /// <summary>
        /// How many waking the creature of <paramref name="slot"/> brings with every slot standing, itself among them, by the hunt's own count (<see cref="WakeReach.PullMembers"/>), and why he does not survive them all at once. A hunt in a
        /// dungeon reads no body's Setup, so each has the radius it gives one it does not know.
        /// </summary>
        public (int Count, string? Why) PullOf(int slot)
        {
            if (her.Calls is not { } calls)
            {
                return default;
            }

            if (_pulls.TryGetValue(slot, out var known))
            {
                return known;
            }

            _standing ??= [.. map.Slots.Where(s => !_absent.Contains(s.Id) && !(her.Kills.TryGetValue(s.Wcid, out var kill) && !kill.Attackable && !kill.FightsUnharmed)).Select(s =>
            {
                var facts = calls(s.Wcid);
                return new WakeCreature((uint)s.Id, s.Wcid, s.Name, new Vector2(s.Point.X, s.Point.Y), NavCreatures.UnknownCreatureRadiusMetres, facts.SightMetres, facts.HearingMetres, facts.Kind, facts.FriendKind, facts.ToleranceBits, Z: s.Point.Z);
            })];
            var self = _standing.FindIndex(c => c.Guid == (uint)slot);
            if (self < 0)
            {
                return _pulls[slot] = default; // nobody may attack it, and it attacks nobody
            }

            var pull = new List<WakeCreature>();
            WakeReach.PullMembers(_standing, self, pull);
            return _pulls[slot] = (pull.Count, Judge(pull.Select(c => c.Wcid), her, asked));
        }

        /// <summary>
        /// Why he may not stand at <paramref name="c"/> for those that come to him there by themselves (<see cref="Comes"/>), or null: one of them brings a pull he does not survive. What he goes to he may leave alone, and these he may not.
        /// </summary>
        private string? ComerWhy(MapCandidate c)
        {
            if (her.Calls is null)
            {
                return null;
            }

            foreach (var slot in Comes(c).Order())
            {
                if (PullOf(slot) is { Why: { } why, Count: var count })
                {
                    return $"{_slots[slot].Name} comes there by itself, one of a pull of {count}: {why}";
                }
            }

            return null;
        }

        /// <summary>The largest pull of the map he survives; null for one whose pulls are not counted, or who survives none.</summary>
        private int? LargestPull() => map.Slots.Where(s => !_absent.Contains(s.Id)).Select(s => PullOf(s.Id)).Where(p => p is { Count: > 0, Why: null }).Max(p => (int?)p.Count);
    }
}
