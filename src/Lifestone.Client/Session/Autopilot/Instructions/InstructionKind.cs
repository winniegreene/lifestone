using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>Where an instruction goes in the runner (docs/instructions.md section 4, Lanes).</summary>
public enum InstructionLane
{
    /// <summary>One piece of work: FIFO with one active item.</summary>
    Job,

    /// <summary>A standing rule, stored at once.</summary>
    Policy,

    /// <summary>Acts at the frame and never queues (the queue's edits, a stop, a pause, a resume).</summary>
    Control,
}

/// <summary>The roles that may give an instruction (the MCP's <c>--role</c>; docs/instructions.md section 7, Roles).</summary>
[Flags]
public enum InstructionRoles
{
    /// <summary>No role.</summary>
    None = 0,

    /// <summary>Reads only.</summary>
    Observer = 1,

    /// <summary>Queues jobs and edits its own items.</summary>
    Director = 2,

    /// <summary>Everything a director may, plus the front of the queue, pins and keeps.</summary>
    Owner = 4,
}

/// <summary>What an item does after a restart (docs/instructions.md section 5, Idempotence).</summary>
public enum ResumeKind
{
    /// <summary>A goal: it re-checks, and a goal already true ends <c>done:already</c>.</summary>
    Goal,

    /// <summary>Proved only by doing it (a trip): it may repeat once.</summary>
    Proof,

    /// <summary>Neither (a use or a give with no expected reply): it resumes as <c>failed:resume-uncertain</c>.</summary>
    Uncertain,
}

/// <summary>An argument's type, as the item's JSON carries it and the MCP's schema shows it.</summary>
public enum ArgType
{
    /// <summary>A non-empty string.</summary>
    Text,

    /// <summary>A whole JSON number.</summary>
    Integer,

    /// <summary>A JSON number, whole or not.</summary>
    Number,

    /// <summary>A catalog key: 1 to 64 letters, digits, <c>_</c>, <c>.</c> or <c>-</c> (no space, so the chat line keeps it whole).</summary>
    Key,

    /// <summary>A weenie class id: a whole JSON number from 1.</summary>
    Wcid,

    /// <summary>An object's guid as the steer files write it: <c>0x50000A12</c>.</summary>
    Guid,

    /// <summary>One of <see cref="ArgSpec.Choices"/>, exactly.</summary>
    Choice,
}

/// <summary>One argument of an instruction kind.</summary>
/// <param name="Name">Its name in the item's object.</param>
/// <param name="Type">Its type.</param>
/// <param name="Required">True when the item must carry it.</param>
/// <param name="Help">What it means, in plain words.</param>
/// <param name="Choices">For <see cref="ArgType.Choice"/>: the values it takes; null otherwise.</param>
public sealed record ArgSpec(string Name, ArgType Type, bool Required, string Help, IReadOnlyList<string>? Choices = null);

/// <summary>What a kind's <see cref="InstructionKind.Bind"/> made of one item: the chat line the runner takes, or a refusal by name.</summary>
/// <param name="Line">The chat line the runner takes (<c>quest-step atlan-wand 3</c>); null when refused.</param>
/// <param name="Refusal">The refusal's name; null when bound.</param>
/// <param name="Detail">The same in words, or what the line does.</param>
public sealed record InstructionBind(string? Line, string? Refusal, string Detail);

/// <summary>
/// One instruction kind: the one row that declares it (docs/instructions.md section 3, The registry row): its arguments, help, refusals, roles, what it does after a restart, and how one item binds to the chat line the runner takes.
/// The errand kinds carry their live checks on the row (<see cref="Errand"/>, read at the order's take) and their catalog check (<see cref="LineRefusal"/>); the older kinds' live checks stay in <c>CommandRunner</c>'s <c>Before</c> and
/// <c>Act</c>, keyed by the chat command each binds to. A kind whose work has no station yet is a loud stub: listed, with the design's arguments, and refused <c>not-built</c> with its TODO.
/// </summary>
/// <param name="Name">What an item's <c>do</c> names.</param>
/// <param name="Lane">Where it goes in the runner.</param>
/// <param name="Group">Its group in the help: one of the command registry's groups.</param>
/// <param name="Args">Its arguments; an item may carry no other (beside <c>do</c>).</param>
/// <param name="Help">What it does, in plain words.</param>
/// <param name="Refusals">Every name it may be refused or end with before it acts, the runner's and the desk's included.</param>
/// <param name="Roles">Who may give it.</param>
/// <param name="Resume">What it does after a restart.</param>
/// <param name="Command">The chat command it binds to (the command registry's name), whose live checks act on it.</param>
/// <param name="Bind">Reads the item's object (it holds <c>do</c> and the args) into the chat line, checking only the catalogs (<c>QuestCatalog.All</c> and the like), never live state.</param>
/// <param name="Todo">For a stub: its TODO key; null when built.</param>
/// <param name="LineRefusal">
/// M7 S5: the kind's catalog check over a chat line's arguments (the words after the command), or null for a kind with none; it reads the catalogs only, never live state, and answers the refusal or null. <see cref="Bind"/> runs it on
/// the line it builds, so the chat and the instruct share one check (docs/instructions.md section 3).
/// </param>
/// <param name="Errand">M7 S5: the kind's live halves at an errand order's take (<see cref="IErrandKind"/>), or null; non-null on go, get, buy, equip, use and give.</param>
public sealed record InstructionKind(
    string Name,
    InstructionLane Lane,
    string Group,
    IReadOnlyList<ArgSpec> Args,
    string Help,
    IReadOnlyList<string> Refusals,
    InstructionRoles Roles,
    ResumeKind Resume,
    string Command,
    Func<JsonElement, InstructionBind> Bind,
    string? Todo = null,
    Func<IReadOnlyList<string>, InstructionBind?>? LineRefusal = null,
    IErrandKind? Errand = null)
{
    /// <summary>True when an item of this kind is taken; false for a loud stub.</summary>
    public bool Built => Todo is null;
}
