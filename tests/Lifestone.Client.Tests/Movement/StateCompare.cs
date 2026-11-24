using System.Collections;
using System.Reflection;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;

namespace Lifestone.Client.Tests.Movement;

/// <summary>
/// Compares two object graphs field by field, bit for bit (the ghost body's proof): every instance field of every object
/// reached, private ones too, so a field a copy forgot shows up by name. Floats and doubles are compared by their bits.
/// What each object owns for itself and is no part of its state is listed in <see cref="Skipped"/> and <see cref="SkippedTypes"/>.
/// </summary>
internal static class StateCompare
{
    /// <summary>Fields that are not state: scratch, wiring, counters and once-only log switches.</summary>
    private static readonly HashSet<string> Skipped =
    [
        "PhysicsObj._ghost", "PhysicsObj._ghostOfPlayer", "PhysicsObj._endedCollisions", "PhysicsObj._targetWorldView",
        "PhysicsObj._shadowIds", "PhysicsObj._shadowCells", // their capacity is each object's own: the used part is compared by ShadowsDifference
        "TransitionObstacle.Object", // the copy drops it: it is an object of the source's world
        "AnimSequence._free", "AnimSequence._animations",
        "MotionPlayer._fired", "MotionPlayer._animations",
        "TargetManager._sending", "TargetManager._owner", "TargetManager._world",
        "PlayerMovementController._loggedUnenforcedRestriction", "PlayerMovementController._loggedLanding", "PlayerMovementController._loggedThinDoorway",
        "PlayerMovementController._loggedDeadPlayer", "PlayerMovementController._timeBetweenPositionEvents", "PlayerMovementController.PredictsEchoes", // what a ghost is, not what it holds
    ];

    /// <summary>Types whose instances are each object's own wiring, or data both sides share by reference.</summary>
    private static readonly Type[] SkippedTypes =
    [
        typeof(PhysicsWorld), typeof(Delegate), typeof(IPhysicsEvents), typeof(ITargetWorld), typeof(IPhysicsWeenie), typeof(IMotionWeenie),
        typeof(ILogSink), typeof(IMovementSink), typeof(MovementStats), typeof(MovementOptions), typeof(IAnimationSource),
    ];

    /// <summary>Types both sides hold the very same instance of (built once, never changed).</summary>
    private static readonly Type[] SharedTypes =
    [
        typeof(PhysCell), typeof(PhysicsSetup), typeof(MotionTableData), typeof(AnimationData), typeof(AnimationPartFrame), typeof(PhysPart),
    ];

    /// <summary>The first difference between <paramref name="a"/> and <paramref name="b"/>, as a path and the two values; null when there is none.</summary>
    public static string? FirstDifference(object a, object b, string name)
    {
        var seen = new HashSet<(object, object)>(PairComparer.Instance);
        return Diff(a, b, name, a.GetType(), seen, root: true);
    }

    /// <summary>The first difference between two physics objects' shadow lists (the used part of the arrays).</summary>
    public static string? ShadowsDifference(PhysicsObj a, PhysicsObj b)
    {
        if (a.ShadowCellCount != b.ShadowCellCount)
        {
            return $"ShadowCellCount: {a.ShadowCellCount} != {b.ShadowCellCount}";
        }

        for (var i = 0; i < a.ShadowCellCount; i++)
        {
            if (a.ShadowCellIdAt(i) != b.ShadowCellIdAt(i))
            {
                return $"shadow {i}: 0x{a.ShadowCellIdAt(i):X8} != 0x{b.ShadowCellIdAt(i):X8}";
            }
        }

        return null;
    }

    private static string? Diff(object? a, object? b, string path, Type declared, HashSet<(object, object)> seen, bool root = false)
    {
        if (a is null || b is null)
        {
            if (a is null && b is null)
            {
                return null;
            }

            // An empty collection one side has not made yet holds what a null one holds.
            var other = a ?? b!;
            if (other is ICollection { Count: 0 })
            {
                return null;
            }

            return $"{path}: {Show(a)} != {Show(b)}";
        }

        var type = a.GetType();
        if (type != b.GetType())
        {
            return $"{path}: type {type.Name} != {b.GetType().Name}";
        }

        if (SkippedTypes.Any(skipped => skipped.IsAssignableFrom(type)))
        {
            return null;
        }

        if (type == typeof(float))
        {
            return BitConverter.SingleToInt32Bits((float)a) == BitConverter.SingleToInt32Bits((float)b) ? null : $"{path}: {(float)a:R} != {(float)b:R}";
        }

        if (type == typeof(double))
        {
            return BitConverter.DoubleToInt64Bits((double)a) == BitConverter.DoubleToInt64Bits((double)b) ? null : $"{path}: {(double)a:R} != {(double)b:R}";
        }

        if (type.IsPrimitive || type.IsEnum || type == typeof(string))
        {
            return a.Equals(b) ? null : $"{path}: {a} != {b}";
        }

        if (SharedTypes.Any(shared => shared.IsAssignableFrom(type)))
        {
            return ReferenceEquals(a, b) ? null : $"{path}: not the same {type.Name}";
        }

        if (a is PhysicsObj objA && b is PhysicsObj objB && !root)
        {
            return objA.Id == objB.Id ? null : $"{path}: object 0x{objA.Id:X8} != 0x{objB.Id:X8}"; // another object: the ghost's world holds its copy
        }

        if (!type.IsValueType && !seen.Add((a, b)))
        {
            return null;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(LinkedListNode<>))
        {
            var (indexA, indexB) = (NodeIndex(a), NodeIndex(b));
            if (indexA != indexB)
            {
                return $"{path}: node {indexA} of its list != node {indexB}";
            }
        }

        if (a is IDictionary dictA && b is IDictionary dictB)
        {
            if (dictA.Count != dictB.Count)
            {
                return $"{path}: {dictA.Count} entries != {dictB.Count}";
            }

            foreach (DictionaryEntry entry in dictA)
            {
                if (!dictB.Contains(entry.Key))
                {
                    return $"{path}[{entry.Key}]: missing";
                }

                if (Diff(entry.Value, dictB[entry.Key], $"{path}[{entry.Key}]", typeof(object), seen) is { } d)
                {
                    return d;
                }
            }

            return null;
        }

        if (a is IEnumerable listA && b is IEnumerable listB)
        {
            var ea = listA.GetEnumerator();
            var eb = listB.GetEnumerator();
            for (var i = 0; ; i++)
            {
                var (moreA, moreB) = (ea.MoveNext(), eb.MoveNext());
                if (moreA != moreB)
                {
                    return $"{path}: lengths differ at {i}";
                }

                if (!moreA)
                {
                    return null;
                }

                if (Diff(ea.Current, eb.Current, $"{path}[{i}]", typeof(object), seen) is { } d)
                {
                    return d;
                }
            }
        }

        for (var t = type; t is not null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType)
        {
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var fieldName = field.Name.StartsWith('<') ? field.Name[1..field.Name.IndexOf('>')] : field.Name;
                if (Skipped.Contains($"{t.Name}.{fieldName}"))
                {
                    continue;
                }

                // A linked-list node's place in its list is compared by the list's order, not by walking its neighbours.
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(LinkedListNode<>) && fieldName != "item")
                {
                    continue;
                }

                if (Diff(field.GetValue(a), field.GetValue(b), $"{path}.{fieldName}", field.FieldType, seen) is { } d)
                {
                    return d;
                }
            }
        }

        return null;
    }

    /// <summary>A linked-list node's place in its list, counted from the head.</summary>
    private static int NodeIndex(object node)
    {
        var previous = node.GetType().GetProperty("Previous")!;
        var index = 0;
        for (var at = previous.GetValue(node); at is not null; at = previous.GetValue(at))
        {
            index++;
        }

        return index;
    }

    private static string Show(object? value) => value is null ? "null" : value is ICollection c ? $"{value.GetType().Name}({c.Count})" : value.ToString() ?? value.GetType().Name;

    private sealed class PairComparer : IEqualityComparer<(object, object)>
    {
        public static readonly PairComparer Instance = new();

        public bool Equals((object, object) x, (object, object) y) => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);

        public int GetHashCode((object, object) pair) =>
            HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(pair.Item1), System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(pair.Item2));
    }
}
