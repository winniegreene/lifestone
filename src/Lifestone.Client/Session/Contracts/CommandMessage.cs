using System.Collections.Immutable;

namespace Lifestone.Client.Session.Contracts;

/// <summary>S05 chat-commands: one field of a <see cref="CommandMessage"/>, a u32 or a string.</summary>
public readonly record struct CommandField
{
    private CommandField(uint number, string? text)
    {
        Number = number;
        Text = text;
    }

    /// <summary>The u32 value (0 for a string field).</summary>
    public uint Number { get; }

    /// <summary>The string, or null for a u32 field.</summary>
    public string? Text { get; }

    /// <summary>True for a string field.</summary>
    public bool IsText => Text is not null;

    /// <summary>A u32 field.</summary>
    public static CommandField U32(uint value) => new(value, null);

    /// <summary>A u32 field from a flag (1 or 0).</summary>
    public static CommandField Flag(bool value) => new(value ? 1u : 0u, null);

    /// <summary>A string field.</summary>
    public static CommandField Str(string value) => new(0, value ?? string.Empty);
}

/// <summary>
/// S05 chat-commands: one of the chat commands' game actions as the session contract carries it (<see cref="IActionApi.CommandAction"/>): an opcode of the allow-list (the network layer's
/// <c>CommandActions.Table</c>, which the Action API checks) and its fields in order. The retail UI builds these; it never names the network layer.
/// </summary>
/// <param name="Opcode">The GameAction opcode.</param>
/// <param name="Fields">The fields.</param>
public sealed record CommandMessage(uint Opcode, ImmutableArray<CommandField> Fields)
{
    /// <summary>The message from its fields.</summary>
    public static CommandMessage Of(uint opcode, params CommandField[] fields) => new(opcode, [.. fields]);
}

/// <summary>S05: the command messages the chat names by constant (the rest are written by opcode at the command, each with its ACE reader in the network layer's table).</summary>
public static class CommandOpcodes
{
    /// <summary>ModifyCharacterSquelch {u32 add, u32 guid, String16L name, u32 type}.</summary>
    public const uint ModifyCharacterSquelch = 0x0058;

    /// <summary>ModifyAccountSquelch {u32 add, String16L name}.</summary>
    public const uint ModifyAccountSquelch = 0x0059;

    /// <summary>ModifyGlobalSquelch {u32 add, u32 type}.</summary>
    public const uint ModifyGlobalSquelch = 0x005B;

    /// <summary>QueryAge {u32 target 0}.</summary>
    public const uint QueryAge = 0x01C2;

    /// <summary>QueryBirth {u32 target 0}.</summary>
    public const uint QueryBirth = 0x01C4;
}
