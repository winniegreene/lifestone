using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Lifestone.RetailOracle;

/// <summary>
/// Entry hooks on the client's own functions, in the oracle's copy of its code (never the file), for tracing a step: the first whole instructions
/// of the function (at least 5 bytes, read with the scratch disassembler and position-independent) move to a stub that saves every register,
/// calls <see cref="OnEntry"/> with the hook's number and the saved registers, restores them, runs the moved instructions and jumps back.
/// A hook only reads; while <see cref="Enabled"/> is false it does nothing.
/// </summary>
internal static unsafe class Hooks
{
    /// <summary>The saved registers a hook's action sees: <c>pushad</c> then <c>pushfd</c>.</summary>
    public readonly struct Registers(uint* saved)
    {
        public uint Edi => saved[1];
        public uint Esi => saved[2];
        public uint Ebp => saved[3];

        /// <summary>The stack pointer at the function's entry: [Esp] is the return address, [Esp + 4] the first stack argument.</summary>
        public uint Esp => saved[4];
        public uint Ebx => saved[5];
        public uint Edx => saved[6];

        /// <summary><c>this</c> of a thiscall.</summary>
        public uint Ecx => saved[7];
        public uint Eax => saved[8];

        /// <summary>The n-th 32-bit stack argument (0 is the first).</summary>
        public uint Arg(int n) => *(uint*)(Esp + 4 + (4 * n));

        public uint ReturnAddress => *(uint*)Esp;
    }

    private static readonly List<Action<Registers>> Actions = [];

    /// <summary>Whether the hooks act; they cost a call each either way.</summary>
    public static bool Enabled { get; set; }

    /// <summary>Hooks the function at <paramref name="linked"/>, whose first <paramref name="prologue"/> bytes are whole position-independent instructions.</summary>
    public static void Install(RetailImage image, uint linked, int prologue, Action<Registers> action)
    {
        if (prologue < 5)
        {
            throw new ArgumentOutOfRangeException(nameof(prologue), "a hook needs at least 5 bytes of whole instructions");
        }

        var id = Actions.Count;
        Actions.Add(action);
        var target = (byte*)image.At(linked);
        var stub = (byte*)RetailImage.AllocateCode(64);
        var code = new List<byte> { 0x60, 0x9C, 0x54, 0x68 }; // pushad; pushfd; push esp; push id
        code.AddRange(BitConverter.GetBytes(id));
        code.Add(0xB8); // mov eax, OnEntry
        code.AddRange(BitConverter.GetBytes((uint)(nint)(delegate* unmanaged[Cdecl]<int, uint*, void>)&OnEntry));
        code.AddRange([0xFF, 0xD0, 0x83, 0xC4, 0x08, 0x9D, 0x61]); // call eax; add esp, 8; popfd; popad
        for (var i = 0; i < prologue; i++)
        {
            code.Add(target[i]);
        }

        code.Add(0xE9); // jmp back past the moved instructions
        var back = (int)((nint)(target + prologue) - ((nint)stub + code.Count + 4));
        code.AddRange(BitConverter.GetBytes(back));
        for (var i = 0; i < code.Count; i++)
        {
            stub[i] = code[i];
        }

        var jump = (int)((nint)stub - ((nint)target + 5));
        target[0] = 0xE9;
        *(int*)(target + 1) = jump;
        for (var i = 5; i < prologue; i++)
        {
            target[i] = 0xCC;
        }

        ClientWorld.Patches.Add($"0x{linked:X8}: an entry hook ({prologue} bytes moved)");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEntry(int id, uint* saved)
    {
        if (Enabled)
        {
            Actions[id](new Registers(saved));
        }
    }
}
