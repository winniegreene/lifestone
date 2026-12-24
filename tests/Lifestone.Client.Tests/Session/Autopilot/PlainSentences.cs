using System.Reflection;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Every sentence <see cref="AutopilotPlain"/> can make: its constants, and its methods over samples of what they take. A sample comes from the parameter's name and type, a record's from its constructor, so a new sentence is
/// here by itself. A type no sample can be made of throws, by name.
/// </summary>
/// <param name="name">The name put for every creature, place, item, quest and person.</param>
internal sealed class PlainSentences(string name)
{
    private const BindingFlags Own = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>A word or a name each, or the check itself.</summary>
    private static readonly string[] NoSentence = [nameof(AutopilotPlain.Jargon), nameof(AutopilotPlain.Plural), nameof(AutopilotPlain.Place), nameof(AutopilotPlain.PortalWords), nameof(AutopilotPlain.DamageOfWard)];

    private static readonly string[] Kinds = [.. typeof(StationKinds).GetFields(Own).Where(f => f.FieldType == typeof(string)).Select(f => (string)f.GetValue(null)!)];

    private static readonly string[] Stops =
    [
        "level", "minutes", "request:chat", "restock-stop:Prismatic_Taper", "logistics-stop", "failed:leave:lifestone-recall:timed-out", "failed:leave:lifestone-recall:not-arrived", "failed:leave:lifestone-recall:wrong-home",
        "failed:leave:lifestone-recall:no-sanctuary", "failed:leave:lifestone-recall:busy", "failed:leave:lifestone-recall:other", AutopilotScenario.NoBindStop, AutopilotScenario.ReconnectFailedStop, AutopilotScenario.SessionClosedStop,
        AutopilotScenario.NoReconnectStop, "failed:fight:" + FightScenario.SwingStalled, "failed:travel", "body-lost", "death", AutopilotHostLogic.MoveOnReason, "other",
    ];

    private readonly Dictionary<(Type, string), object?[]> _made = [];
    private readonly HashSet<Type> _making = [];

    /// <summary>The sentences in one order whatever the name, each with the member that makes it.</summary>
    public IEnumerable<(string Member, string Text)> All()
    {
        foreach (var field in typeof(AutopilotPlain).GetFields(Own).Where(f => f.FieldType == typeof(string)))
        {
            yield return (field.Name, (string)field.GetValue(null)!);
        }

        foreach (var method in typeof(AutopilotPlain).GetMethods(Own).Where(m => !m.IsPrivate && Speaks(m.ReturnType) && !NoSentence.Contains(m.Name)))
        {
            var said = false;
            foreach (var text in ArgumentsOf(method).SelectMany(a => Said(method, a)))
            {
                said = true;
                yield return (method.Name, text);
            }

            Assert.True(said || method.Name == nameof(AutopilotPlain.StaysAlive), $"no sample makes AutopilotPlain.{method.Name} say anything"); // that one takes a live state and hands on two others' words
        }
    }

    private static bool Speaks(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(PlainNow) || (type.IsGenericType && type.IsAssignableTo(typeof(ITuple)));
    }

    private IEnumerable<object?[]> ArgumentsOf(MethodInfo method)
    {
        var parameters = method.GetParameters();
        if (parameters is [{ ParameterType.IsByRef: true } only] && only.ParameterType.GetElementType() == typeof(PlainFacts))
        {
            return Facts().Select(f => new object?[] { f });
        }

        return Mixed([.. parameters.Select(p => Samples(p, method.Name))], [.. parameters.Select(p => p.ParameterType.IsEnum || p.ParameterType == typeof(bool))]);
    }

    /// <summary>A move of each kind in each state, with each other fact in turn, and first with the facts its kind reads together.</summary>
    private IEnumerable<object?> Facts()
    {
        var constructor = Constructor(typeof(PlainFacts))!;
        var parameters = constructor.GetParameters();
        var samples = parameters.Select(p => Some(Samples(p, nameof(PlainFacts)))).ToArray();
        int At(string fact) => Array.FindIndex(parameters, p => p.Name == fact);
        var (state, kind) = (At(nameof(PlainFacts.State)), At(nameof(PlainFacts.Kind)));
        samples[kind] = [.. Kinds];
        foreach (var at in samples[state].SelectMany(v => samples[kind].Select(k => (State: v, Kind: (string)k!))))
        {
            string[] together = at.Kind switch
            {
                _ when Equals(at.State, AutopilotState.Stopped) => [nameof(PlainFacts.StopName)],
                StationKinds.RecallHome or StationKinds.RungChange => [nameof(PlainFacts.Direction), nameof(PlainFacts.UrgentRecall)],
                StationKinds.DenTravel => [nameof(PlainFacts.From)],
                StationKinds.DenFight => [nameof(PlainFacts.HuntedBefore)],
                StationKinds.Quest or StationKinds.Villa => [nameof(PlainFacts.VillaOrdered)],
                _ => [],
            };
            object?[][] of = [.. samples];
            (of[state], of[kind]) = ([at.State], [at.Kind]);
            foreach (var arguments in Mixed(of, [.. parameters.Select(p => together.Contains(p.Name))]))
            {
                yield return constructor.Invoke(arguments);
            }
        }
    }

    /// <summary>At most a few of the samples of a fact inside a fact, spread over all of them: the method that says it itself takes every one.</summary>
    private static object?[] Some(object?[] samples)
    {
        const int Most = 40;
        return samples.Length <= Most ? samples : [.. Enumerable.Range(0, Most).Select(i => samples[i * samples.Length / Most])];
    }

    /// <summary>Every mix of the samples marked in <paramref name="every"/>, and in each the other samples one at a time.</summary>
    private static IEnumerable<object?[]> Mixed(object?[][] samples, bool[] every)
    {
        var first = samples.Select(s => s[0]).ToArray();
        IEnumerable<object?[]> mixes = [first];
        for (var i = 0; i < samples.Length; i++)
        {
            if (every[i])
            {
                var at = i;
                mixes = mixes.SelectMany(m => samples[at].Select(v => With(m, at, v)));
            }
        }

        foreach (var mix in mixes)
        {
            yield return mix;
            for (var i = 0; i < samples.Length; i++)
            {
                for (var k = 1; k < samples[i].Length && !every[i]; k++)
                {
                    yield return With(mix, i, samples[i][k]);
                }
            }
        }
    }

    private static object?[] With(object?[] values, int at, object? value)
    {
        var copy = (object?[])values.Clone();
        copy[at] = value;
        return copy;
    }

    private static IEnumerable<string> Said(MethodInfo method, object?[] arguments)
    {
        object? made;
        try
        {
            made = method.Invoke(null, arguments);
        }
        catch (TargetInvocationException e) when (e.InnerException is ArgumentException or InvalidOperationException)
        {
            return []; // a mix the caller never makes: a daily task of a quest with no kill
        }

        return made switch
        {
            string text => [text],
            PlainNow now => now.Story is null ? [now.Doing, now.Why] : [now.Doing, now.Why, now.Story],
            ITuple tuple => Enumerable.Range(0, tuple.Length).Select(i => tuple[i]).OfType<string>(),
            _ => [],
        };
    }

    private object?[] Samples(ParameterInfo parameter, string owner)
    {
        var type = parameter.ParameterType.IsByRef ? parameter.ParameterType.GetElementType()! : parameter.ParameterType;
        var values = Of(type, parameter.Name!, owner);
        return !type.IsValueType && new NullabilityInfoContext().Create(parameter).ReadState == NullabilityState.Nullable && !values.Contains(null) ? [null, .. values] : values;
    }

    private object?[] Of(Type type, string parameter, string owner)
    {
        if (type == typeof(string))
        {
            return Strings(parameter, owner);
        }

        var key = (type, type.IsPrimitive || type.IsEnum ? string.Empty : parameter);
        if (!_made.TryGetValue(key, out var values))
        {
            _made[key] = values = Make(type, parameter, owner);
        }

        return values;
    }

    private object?[] Make(Type type, string parameter, string owner)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            return [null, .. Of(inner, parameter, owner)];
        }

        if (type.IsEnum)
        {
            return [.. Enum.GetValues(type).Cast<object?>()];
        }

        if (type.IsGenericType && type.IsInterface && type.GetGenericArguments() is [var element] && type.IsAssignableFrom(element.MakeArrayType()))
        {
            var each = Of(element, parameter, owner);
            return [ListOf(element, each.Take(2)), .. Some(each).Select(v => ListOf(element, [v])), ListOf(element, [])];
        }

        object?[]? known = type switch
        {
            _ when type == typeof(bool) => [false, true],
            _ when type == typeof(int) => [3, 1, 0],
            _ when type == typeof(uint) => [12u, 3u],
            _ when type == typeof(long) => [2500L, 1L, 0L],
            _ when type == typeof(double) => [90d, 0d],
            _ when type == typeof(DateTimeOffset) => [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(3)],
            _ when type == typeof((string, string)) => [("Foci of Strife", "War Magic"), ("Focus of " + name, "Life Magic")],
            _ when type == typeof(CharacterRole) => [CharacterRole.WarMage, CharacterRole.Fighter],
            _ when type == typeof(Quest) => [.. QuestCatalog.All.Where(q => q.Steps.Any(s => s.Kind == QuestStepKind.Kill)).Take(6)],
            _ => null,
        };
        if (known is not null)
        {
            return known;
        }

        if (!_making.Add(type) || Constructor(type) is not { } constructor)
        {
            return type.IsValueType || _making.Contains(type) ? [null] : throw new NotSupportedException($"no sample for {type.Name} {parameter} of {owner}: add one to {nameof(PlainSentences)}");
        }

        var parameters = constructor.GetParameters();
        object?[][] samples = [.. parameters.Select(p => Some(Samples(p, type.Name)))];
        var made = Mixed(samples, [.. parameters.Select(p => p.ParameterType.IsEnum)]).ToList();
        var set = type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(p => p.CanWrite && !parameters.Any(q => q.Name == p.Name)).ToList();
        var values = made.Select(a => Built(constructor, a)).Where(v => v is not null).ToList();
        var bases = Mixed([.. samples.Select((of, i) => parameters[i].ParameterType.IsEnum ? of : of[..1])], [.. parameters.Select(p => p.ParameterType.IsEnum)]).ToList();
        foreach (var (property, value) in set.SelectMany(p => Some(Of(p.PropertyType, p.Name, type.Name)).Where(v => v is not null).Select(v => (p, v))))
        {
            foreach (var with in bases.Select(a => Built(constructor, a)).OfType<object>())
            {
                property.SetValue(with, value);
                values.Add(with);
            }
        }

        _making.Remove(type);
        return [.. values];
    }

    private static object? Built(ConstructorInfo constructor, object?[] arguments)
    {
        try
        {
            return constructor.Invoke(arguments);
        }
        catch (TargetInvocationException e) when (e.InnerException is ArgumentException)
        {
            return null;
        }
    }

    private static ConstructorInfo? Constructor(Type type) => type.GetConstructors().Where(c => c.GetParameters().Length > 0).MaxBy(c => c.GetParameters().Length);

    private static Array ListOf(Type element, IEnumerable<object?> values)
    {
        var list = values.ToArray();
        var array = Array.CreateInstance(element, list.Length);
        for (var i = 0; i < list.Length; i++)
        {
            array.SetValue(list[i], i);
        }

        return array;
    }

    /// <summary>What a string parameter holds: one of the code's own words where the method picks by it, a name otherwise.</summary>
    private object?[] Strings(string parameter, string owner) => (owner, parameter.ToLowerInvariant()) switch
    {
        (nameof(PlainFacts), "direction") => ["out", "home"],
        (nameof(PlainFacts), "ownpasswhy") => [AutopilotPlain.BuffsUnpaidWhy, AutopilotPlain.NoBuffDueWhy, AutopilotPlain.NoPassWhy(true), AutopilotPlain.NoPassWhy(false)],
        (nameof(PlainFacts), "learnschool") => ["War Magic"],
        (nameof(PlainHunt), "until") => ["200 kills", "her Prismatic Tapers run low"],
        (nameof(PlainHunt), "over") => ["she made 200 kills.", "it no longer pays enough more than her usual ground."],
        (nameof(PlainErrandItem), "do") => ["equip", "buy", "get", "give", "use", "go", "other"],
        (nameof(AutopilotPlain.TrapStop), "stop") => ["heal", "mana", "rebuff"],
        (nameof(AutopilotPlain.HuntOverWords), "outcome") =>
            ["done:x", "cancelled:hunt-order", "cancelled:at-lull", "cancelled:other", "expired", "failed:hunt:x:death", "failed:hunt:x:portal", "failed:hunt:x:run-ended", "failed:hunt:x:other"],
        (nameof(AutopilotPlain.BodyBurn), "why") => ["she died again on the way", "her health ran low on the way", "the way there is too dangerous for her now", "she has no way there"],
        (nameof(AutopilotPlain.VillaStepWords), "step") => ["writ-hand-in", "lockpick-buy", "villa-purchase", "rent", "storage-trip", "other"],
        (_, "stop" or "stopname") => [.. Stops],
        (_, "hands") => ["the Academy Dirk and the Round Shield"],
        (_, "bar") => ["health", "stamina", "mana"],
        (_, "material") => ["Reed Shark Hide"],
        (_, "tripargument") => [JourneyPlans.TripErrandStock, JourneyPlans.TripForced, JourneyPlans.TripTopUp],
        (_, "trigger") => ["stock-low", "buff-bot", "lapsed-line"],
        (_, "tripabort") => ["health-under:30", "trip-over:600", "open-refused:3", "gate-shut", "corpse-off-route", "other"],
        (_, "miss") =>
        [
            .. new[] { "refused:not-set", "refused:no-tie", "refused:low-mana", "refused:failed", "absent", "no-answer", "no-gateway", "gate", "no-teleport", "tell-refused", "walk", "other" }.Select(m => "koji-portal:" + m),
        ],
        (_, "line") => ["Come back when she is ready, and her pack is light."],
        (_, "walk" or "where") => ["to the " + name, "back to the " + name],
        (_, "what") => ["the quest " + name, AutopilotPlain.SwitchJob, AutopilotPlain.SackSwapWords],
        (_, "writgoal") => ["purchase+rent", "rent", "next-rent"],
        (_, "plain") => ["the Atlan wand", "the villa", "her hand-ins"],
        (_, "school") => ["Creature Enchantment"],
        (_, "from" or "to" or "now") when owner is nameof(AutopilotPlain.DowngradesSkill) or nameof(AutopilotPlain.SkillDowngraded) => ["specialized", "trained"],
        (_, "why") => ["she is still on her way"],
        _ => [name],
    };
}
