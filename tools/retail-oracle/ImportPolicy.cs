using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Lifestone.RetailOracle;

/// <summary>
/// How the mapped client's imports are bound: an allow-list. A function the collision code may need (memory, the C runtime's maths and strings, locks,
/// counters) is bound to the real export of a system DLL (the client's MSVCR70.dll is not on this machine; the C functions bind to the system's msvcrt.dll,
/// whose C ABI is the same). Everything else, and every function of every other DLL (the registry, files, the network, windows, Direct3D, sound, COM,
/// zlib), is bound to a trap: a stub that names the import and stops the process the moment it is called. So nothing the oracle runs can change this machine.
/// </summary>
internal sealed unsafe class ImportPolicy
{
    private static readonly HashSet<string> Kernel32Allowed = new(StringComparer.Ordinal)
    {
        "GetLastError", "SetLastError", "GetCurrentThreadId", "GetCurrentProcessId", "GetTickCount", "QueryPerformanceCounter", "QueryPerformanceFrequency",
        "InitializeCriticalSection", "EnterCriticalSection", "LeaveCriticalSection", "DeleteCriticalSection", "InterlockedIncrement", "InterlockedDecrement",
        "InterlockedExchange", "InterlockedCompareExchange", "TlsAlloc", "TlsGetValue", "TlsSetValue", "TlsFree", "GetProcessHeap", "HeapAlloc", "HeapFree",
        "HeapReAlloc", "HeapSize", "VirtualAlloc", "VirtualFree", "MultiByteToWideChar", "WideCharToMultiByte", "lstrlenA", "lstrlenW", "OutputDebugStringA",
        "OutputDebugStringW", "RaiseException", "GetSystemTimeAsFileTime",
    };

    private static readonly HashSet<string> CrtAllowed = new(StringComparer.Ordinal)
    {
        // maths
        "_CIacos", "_CIasin", "_CIfmod", "_CIpow", "ceil", "floor", "_finite", "_isnan", "_clearfp", "_control87", "_controlfp", "_adjust_fdiv",

        // memory
        "malloc", "free", "??3@YAXPAX@Z", "??_V@YAXPAX@Z", "memmove", "_callnewh", "?_set_new_handler@@YAP6AHI@ZP6AHI@Z@Z",

        // strings and characters
        "strchr", "strncpy", "strstr", "_stricmp", "_strnicmp", "_strlwr", "tolower", "toupper", "isalpha", "isdigit", "isspace", "atoi", "strtol", "strtoul",
        "strtod", "strtok", "sprintf", "_snprintf", "_vsnprintf", "_vscprintf", "sscanf", "wcschr", "wcscmp", "wcscpy", "wcslen", "wcsncpy", "wcsstr", "wcstod",
        "wcstol", "wcstoul", "_wcsicmp", "_wcslwr", "_snwprintf", "_vsnwprintf", "_vscwprintf", "towlower", "towupper", "iswalpha", "iswdigit", "iswpunct",
        "iswspace", "qsort", "rand", "srand",

        // C++ and exceptions (a throw inside a tested function unwinds within the client's own frames)
        "_purecall", "_errno", "_CxxThrowException", "__CxxFrameHandler", "_except_handler3", "??1type_info@@UAE@XZ", "?terminate@@YAXXZ",
    };

    private static readonly List<string> TrapNames = [];
    private nint _stubs;
    private int _stubUsed;
    private readonly Dictionary<string, nint> _libraries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The imports bound to a real export.</summary>
    public List<string> RealImports { get; } = [];

    /// <summary>The imports bound to a trap.</summary>
    public IReadOnlyList<string> TrappedImports => TrapNames;

    /// <summary>Binds every import of the mapped image; returns the counts.</summary>
    /// <param name="image">The mapped image.</param>
    /// <param name="importDir">The import directory's RVA.</param>
    public (int Real, int Trapped) Bind(Span<byte> image, uint importDir)
    {
        _stubs = RetailImage.AllocateCode(4096 * 4);
        for (var d = (int)importDir; ; d += 20)
        {
            var lookup = BinaryPrimitives.ReadUInt32LittleEndian(image[d..]);
            var nameRva = BinaryPrimitives.ReadUInt32LittleEndian(image[(d + 12)..]);
            var iat = BinaryPrimitives.ReadUInt32LittleEndian(image[(d + 16)..]);
            if (nameRva == 0)
            {
                break;
            }

            var dll = CString(image, (int)nameRva);
            var thunks = (int)(lookup != 0 ? lookup : iat);
            for (var i = 0; ; i++)
            {
                var entry = BinaryPrimitives.ReadUInt32LittleEndian(image[(thunks + (4 * i))..]);
                if (entry == 0)
                {
                    break;
                }

                var name = (entry & 0x80000000) != 0 ? $"#{entry & 0xFFFF}" : CString(image, (int)entry + 2);
                var target = Resolve(dll, name);
                BinaryPrimitives.WriteUInt32LittleEndian(image[((int)iat + (4 * i))..], (uint)target);
            }
        }

        return (RealImports.Count, TrapNames.Count);
    }

    private nint Resolve(string dll, string name)
    {
        var upper = dll.ToUpperInvariant();
        if (upper == "MSVCR70.DLL" && ExitRegistration.Contains(name))
        {
            // A function-local static's destructor registered for the process's exit (the first use of the static): the oracle never runs the
            // client's exit code, so the registration is accepted (the function pointer returned, as on success) and not kept.
            RealImports.Add($"{dll}!{name} -> inert (accepted, never run)");
            return InertReturnFirstArgument();
        }

        string? system = upper switch
        {
            "KERNEL32.DLL" when Kernel32Allowed.Contains(name) => "kernel32.dll",
            "MSVCR70.DLL" when CrtAllowed.Contains(name) => "msvcrt.dll",
            _ => null,
        };

        if (system is not null && Export(system, name) is { } real and not 0)
        {
            RealImports.Add($"{dll}!{name} -> {system}");
            return real;
        }

        return Trap($"{dll}!{name}");
    }

    /// <summary>The C runtime's exit registrations, inert in the oracle (see <see cref="Resolve"/>).</summary>
    private static readonly HashSet<string> ExitRegistration = ["__dllonexit", "_onexit", "atexit"];

    /// <summary>A cdecl stub that returns its first argument: <c>mov eax, [esp+4]</c>; <c>ret</c>.</summary>
    private nint InertReturnFirstArgument()
    {
        var at = _stubs + _stubUsed;
        _stubUsed += 16;
        var code = new Span<byte>((void*)at, 16);
        code.Fill(0xCC);
        code[0] = 0x8B;
        code[1] = 0x44;
        code[2] = 0x24;
        code[3] = 0x04;
        code[4] = 0xC3;
        return at;
    }

    private nint? Export(string library, string name)
    {
        if (!_libraries.TryGetValue(library, out var handle))
        {
            handle = NativeLibrary.Load(Path.Combine(Environment.SystemDirectory, library)); // the system's own copy (a 32-bit process reads SysWOW64), never one beside this tool
            _libraries[library] = handle;
        }

        return NativeLibrary.TryGetExport(handle, name, out var at) ? at : null;
    }

    /// <summary>
    /// A stub for one trapped import: push its index, call <see cref="OnTrap"/> (12 bytes: <c>68 imm32</c>, <c>B8 imm32</c>, <c>FF D0</c>, then <c>CC</c>
    /// and padding). The handler never returns.
    /// </summary>
    private nint Trap(string name)
    {
        var index = TrapNames.Count;
        TrapNames.Add(name);
        var at = _stubs + _stubUsed;
        _stubUsed += 16;
        if (_stubUsed > 4096 * 4)
        {
            throw new InvalidOperationException("too many trapped imports for the stub page");
        }

        var code = new Span<byte>((void*)at, 16);
        code.Fill(0xCC);
        code[0] = 0x68;
        BinaryPrimitives.WriteInt32LittleEndian(code[1..], index);
        code[5] = 0xB8;
        BinaryPrimitives.WriteUInt32LittleEndian(code[6..], (uint)(nint)(delegate* unmanaged[Cdecl]<int, void>)&OnTrap);
        code[10] = 0xFF;
        code[11] = 0xD0;
        return at;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTrap(int index)
    {
        var name = index >= 0 && index < TrapNames.Count ? TrapNames[index] : $"trap #{index}";
        Console.Error.WriteLine($"TRAP: the retail code called {name}, which the oracle does not allow; stopped (docs/retail-oracle.md, the import policy)");
        Console.Error.Flush();
        Environment.FailFast($"retail oracle trap: {name}");
    }

    private static string CString(ReadOnlySpan<byte> image, int at)
    {
        var end = image[at..].IndexOf((byte)0);
        return Encoding.ASCII.GetString(image.Slice(at, end));
    }
}
