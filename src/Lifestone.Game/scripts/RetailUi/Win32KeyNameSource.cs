using System.Runtime.InteropServices;
using Lifestone.Client.RetailUi.Input;

namespace Lifestone.Game.RetailUi;

/// <summary>
/// The operating system's key and mouse control names for the keyboard configuration window (docs/retail-ui.md section 21.8.2). Retail asked DirectInput for each control's object name
/// (<c>CInputManager_WIN32::GetNameFromKey_Internal</c>, 11.6096 0x00688890: <c>IDirectInputDevice8::GetObjectInfo</c> by data offset). For a key, <c>user32!GetKeyNameTextW</c> gives the
/// keyboard layout's own name from the scan code (bits 16 to 23) and the extended-key bit (24), which a DirectInput scan code carries as its 0x80 bit, as DirectInput's keyboard does.
/// For the mouse, the system mouse device of DirectInput 8 itself is asked, once, with the mouse data format and <c>GetObjectInfo</c> by offset, as retail asked it. Read-only queries:
/// the device is never acquired and nothing on the machine changes. Windows only: other hosts set no source and the window shows its placeholder names.
/// </summary>
public sealed class Win32KeyNameSource : IUiKeyNameSource
{
    private readonly Dictionary<int, string?> _cache = [];
    private Dictionary<int, string>? _mouse;

    /// <summary>A source when the host is Windows, else null.</summary>
    public static IUiKeyNameSource? ForThisHost() => OperatingSystem.IsWindows() ? new Win32KeyNameSource() : null;

    /// <inheritdoc/>
    /// <remarks>Null before the first read too.</remarks>
    public string? MouseProblem { get; private set; }

    /// <inheritdoc/>
    public string? KeyName(int dik)
    {
        if (_cache.TryGetValue(dik, out var cached))
        {
            return cached;
        }

        var lParam = ((dik & 0x7F) << 16) | ((dik & 0x80) != 0 ? 1 << 24 : 0);
        var buffer = new char[64];
        var length = GetKeyNameTextW(lParam, buffer, buffer.Length);
        var name = length > 0 ? new string(buffer, 0, length) : null;
        _cache[dik] = name;
        return name;
    }

    /// <inheritdoc/>
    public string? MouseName(int offset)
    {
        if (_mouse is null)
        {
            (_mouse, MouseProblem) = DirectInputMouse.ReadNames();
        }

        if (MouseProblem is not null)
        {
            return null;
        }

        return _mouse.GetValueOrDefault(offset) ?? string.Empty; // read, with no object at that offset: retail's empty name
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameTextW(int lParam, [Out] char[] buffer, int size);

    /// <summary>The system mouse's object names from DirectInput 8 (dinput.h's interfaces called through their tables).</summary>
    private static class DirectInputMouse
    {
        private const int DirectInputVersion = 0x0800;
        private const int RelativeAxes = 2; // DIDF_RELAXIS
        private const int ByOffset = 1; // DIPH_BYOFFSET
        private const uint Axis = 0x00FFFF03; // DIDFT_AXIS | DIDFT_ANYINSTANCE
        private const uint Button = 0x00FFFF0C; // DIDFT_BUTTON | DIDFT_ANYINSTANCE
        private const uint Optional = 0x80000000; // DIDFT_OPTIONAL
        private const int DataSize = 20; // DIMOUSESTATE2: three axes and eight buttons

        // The vtable slots (dinput.h): IUnknown's three, then IDirectInput8W::CreateDevice; IDirectInputDevice8W::SetDataFormat and GetObjectInfo.
        private const int ReleaseSlot = 2;
        private const int CreateDeviceSlot = 3;
        private const int SetDataFormatSlot = 11;
        private const int GetObjectInfoSlot = 14;

        private static readonly Guid DirectInput8W = new("BF798031-483A-4DA2-AA99-5D64ED369700");
        private static readonly Guid SysMouse = new("6F1D2B60-D5A0-11CF-BFC7-444553540000");
        private static readonly Guid XAxis = new("A36D02E0-C9F3-11CF-BFC7-444553540000");
        private static readonly Guid YAxis = new("A36D02E1-C9F3-11CF-BFC7-444553540000");
        private static readonly Guid ZAxis = new("A36D02E2-C9F3-11CF-BFC7-444553540000");

        private delegate int CreateDeviceFn(IntPtr self, ref Guid device, out IntPtr created, IntPtr outer);

        private delegate int SetDataFormatFn(IntPtr self, IntPtr format);

        private delegate int GetObjectInfoFn(IntPtr self, ref ObjectInstance info, int obj, int how);

        private delegate uint ReleaseFn(IntPtr self);

        // DIDEVICEOBJECTINSTANCEW.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ObjectInstance
        {
            public int Size;
            public Guid Type;
            public int Offset;
            public int ObjectType;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string Name;
            public int MaxForce;
            public int ForceResolution;
            public short CollectionNumber;
            public short DesignatorIndex;
            public short UsagePage;
            public short Usage;
            public int Dimension;
            public short Exponent;
            public short ReportId;
        }

        public static (Dictionary<int, string> Names, string? Problem) ReadNames()
        {
            var names = new Dictionary<int, string>();
            IntPtr input = IntPtr.Zero, device = IntPtr.Zero, format = IntPtr.Zero, guids = IntPtr.Zero;
            try
            {
                var iid = DirectInput8W;
                var hr = DirectInput8Create(GetModuleHandleW(IntPtr.Zero), DirectInputVersion, ref iid, out input, IntPtr.Zero);
                if (hr < 0)
                {
                    return (names, $"DirectInput8Create failed (0x{hr:X8})");
                }

                var mouse = SysMouse;
                hr = Slot<CreateDeviceFn>(input, CreateDeviceSlot)(input, ref mouse, out device, IntPtr.Zero);
                if (hr < 0)
                {
                    return (names, $"no system mouse device (0x{hr:X8})");
                }

                (format, guids) = MouseFormat();
                hr = Slot<SetDataFormatFn>(device, SetDataFormatSlot)(device, format);
                if (hr < 0)
                {
                    return (names, $"the mouse data format was refused (0x{hr:X8})");
                }

                var info = Slot<GetObjectInfoFn>(device, GetObjectInfoSlot);
                for (var offset = 0; offset < DataSize; offset = offset < 12 ? offset + 4 : offset + 1)
                {
                    var instance = new ObjectInstance { Size = Marshal.SizeOf<ObjectInstance>(), Name = string.Empty };
                    if (info(device, ref instance, offset, ByOffset) >= 0 && !string.IsNullOrEmpty(instance.Name))
                    {
                        names[offset] = instance.Name;
                    }
                }

                return (names, null);
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
            {
                return (names, $"DirectInput is not available ({e.GetType().Name})");
            }
            finally
            {
                Release(device);
                Release(input);
                if (format != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(format);
                }

                if (guids != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(guids);
                }
            }
        }

        // dinput's c_dfDIMouse2 (a static of dinput8.lib, not exported), built in memory: three relative axes, the wheel and the last six buttons optional.
        private static (IntPtr Format, IntPtr Guids) MouseFormat()
        {
            var ptr = IntPtr.Size;
            var objectSize = ptr + 12 + (ptr - 4); // const GUID*, three DWORDs, padded to the pointer
            var headerSize = 20 + (ptr - 4) + ptr; // five DWORDs, padded, then the object pointer
            const int objects = 11;
            var guids = Marshal.AllocHGlobal(16 * 3);
            Marshal.Copy(XAxis.ToByteArray(), 0, guids, 16);
            Marshal.Copy(YAxis.ToByteArray(), 0, guids + 16, 16);
            Marshal.Copy(ZAxis.ToByteArray(), 0, guids + 32, 16);
            var format = Marshal.AllocHGlobal(headerSize + (objectSize * objects));
            var table = format + headerSize;
            Marshal.WriteInt32(format, 0, headerSize);
            Marshal.WriteInt32(format, 4, objectSize);
            Marshal.WriteInt32(format, 8, RelativeAxes);
            Marshal.WriteInt32(format, 12, DataSize);
            Marshal.WriteInt32(format, 16, objects);
            Marshal.WriteIntPtr(format, headerSize - ptr, table);
            for (var i = 0; i < objects; i++)
            {
                var entry = table + (i * objectSize);
                var offset = i < 3 ? i * 4 : 12 + (i - 3);
                var type = i < 3 ? Axis : Button;
                if (i == 2 || i >= 5)
                {
                    type |= Optional;
                }

                Marshal.WriteIntPtr(entry, 0, i < 3 ? guids + (16 * i) : IntPtr.Zero);
                Marshal.WriteInt32(entry, ptr, offset);
                Marshal.WriteInt32(entry, ptr + 4, unchecked((int)type));
                Marshal.WriteInt32(entry, ptr + 8, 0);
            }

            return (format, guids);
        }

        private static T Slot<T>(IntPtr instance, int slot)
            where T : Delegate
        {
            var table = Marshal.ReadIntPtr(instance);
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
        }

        private static void Release(IntPtr instance)
        {
            if (instance != IntPtr.Zero)
            {
                Slot<ReleaseFn>(instance, ReleaseSlot)(instance);
            }
        }

        [DllImport("dinput8.dll")]
        private static extern int DirectInput8Create(IntPtr instance, int version, ref Guid iid, out IntPtr created, IntPtr outer);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandleW(IntPtr name);
    }
}
