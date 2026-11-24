using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Lifestone.RetailOracle;

/// <summary>
/// A crash report for the client's code: a vectored exception handler that names a hardware exception raised inside the mapped image (its
/// 11.6096 address, the access) and what the oracle was doing (<see cref="Doing"/>), then ends the process. The client's code is never resumed.
/// </summary>
internal static unsafe class Crash
{
    private static uint _imageStart;
    private static uint _imageEnd;
    private static nint _imageBase;

    /// <summary>What the oracle is doing now, for the report (set by the world loader and the verbs).</summary>
    public static string Doing { get; set; } = "starting";

    public static void Install(RetailImage image)
    {
        _imageBase = image.Base;
        _imageStart = (uint)image.Base;
        _imageEnd = _imageStart + image.Size;
        var kernel32 = NativeLibrary.Load(Path.Combine(Environment.SystemDirectory, "kernel32.dll"));
        var add = (delegate* unmanaged[Stdcall]<uint, nint, nint>)NativeLibrary.GetExport(kernel32, "AddVectoredExceptionHandler");
        _ = add(1, (nint)(delegate* unmanaged[Stdcall]<nint*, int>)&Handler);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Handler(nint* pointers)
    {
        var record = (uint*)pointers[0];
        var code = record[0];
        var at = record[3];
        if (at < _imageStart || at >= _imageEnd || code is 0xE06D7363 or 0x406D1388)
        {
            return 0; // not the client's: continue the search
        }

        var linked = at - (uint)_imageBase + RetailImage.LinkedBase;
        var detail = code == 0xC0000005 && record[4] >= 2 ? $" ({(record[5] == 0 ? "read" : record[5] == 1 ? "write" : "execute")} of 0x{record[6]:X8})" : string.Empty;
        Console.Out.Flush();
        Console.Error.WriteLine($"the client's code raised 0x{code:X8} at 11.6096 0x{linked:X8}{detail} while {Doing}");

        // The registers (an address inside the image shown as its 11.6096 address) and a rough backtrace: the image's code addresses found on the
        // stack, newest first (x86 CONTEXT: edi 0x9C, esi 0xA0, ebx 0xA4, edx 0xA8, ecx 0xAC, eax 0xB0, ebp 0xB4, esp 0xC4).
        var context = (byte*)pointers[1];
        string R(int at)
        {
            var v = *(uint*)(context + at);
            return v >= _imageStart && v < _imageEnd ? $"0x{v - (uint)_imageBase + RetailImage.LinkedBase:X8} (in image)" : $"0x{v:X8}";
        }

        Console.Error.WriteLine($"  eax {R(0xB0)} ecx {R(0xAC)} edx {R(0xA8)} ebx {R(0xA4)} esi {R(0xA0)} edi {R(0x9C)} ebp {R(0xB4)}");
        var esp = *(uint**)(context + 0xC4);
        var frames = new List<string>();
        for (var k = 0; k < 400 && frames.Count < 14; k++)
        {
            var v = esp[k];
            if (v >= _imageStart && v < _imageStart + 0x3F0000)
            {
                frames.Add($"0x{v - (uint)_imageBase + RetailImage.LinkedBase:X8}");
            }
        }

        Console.Error.WriteLine($"  stack (code addresses, newest first): {string.Join(" ", frames)}");
        Console.Error.Flush();
        Environment.Exit(3);
        return 0;
    }
}
