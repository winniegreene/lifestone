using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Dat;
using Lifestone.Data.Textures;
using Lifestone.Data.Ui;

namespace Lifestone.Mcp.Web;

/// <summary>
/// The gear page's item icons and UI pictures (docs/gear-page.md, "Icons and UI pictures"): the game's own picture of an item, composed by
/// <see cref="UiItemIcons.Compose"/>, and a UI picture by its id, both over the dats (<see cref="DatUiImageSource"/>, no engine) and encoded as PNG
/// by <see cref="PngWriter"/>. Each picture is kept in memory and in <c>cache/gear-page/icons/</c> or <c>cache/gear-page/ui/</c> (derived from
/// the dats, so gitignored and never committed). With no dats every picture is a plain placeholder, said once.
/// </summary>
public sealed class GearIcons : IDisposable
{
    /// <summary>The icons' size in pixels: the game's 32 by 32 cell.</summary>
    public const int Size = 32;

    /// <summary>Pictures kept in memory at most; past it the memory copy is cleared (the disk copy stays).</summary>
    public const int MemoryCap = 2048;

    private readonly string? _cacheDirectory;
    private readonly string? _uiCacheDirectory;
    private readonly ConcurrentDictionary<uint, byte[]> _uiMemory = new();
    private DatUiImageSource? _images;
    private readonly string? _datDirectory;
    private readonly TextWriter _note;
    private readonly Lock _gate = new();
    private readonly ConcurrentDictionary<UiItemIcon, byte[]> _memory = new();
    private bool _opened;
    private int _cacheFailed; // 1 once a failed cache write was said: the picture is still served, from memory
    private DatSet? _dats;
    private UiElementManager? _manager;
    private byte[]? _placeholder;

    /// <summary>Creates the icons.</summary>
    /// <param name="cacheDirectory">Where pictures are kept on disk, or null for memory only.</param>
    /// <param name="note">Where a missing dat set is said, once (the server's stderr).</param>
    /// <param name="datDirectory">The dats' folder, or null for the default one (<see cref="DatSet.ResolveDirectory(string?)"/>).</param>
    /// <param name="uiCacheDirectory">Where UI pictures are kept on disk, or null for memory only.</param>
    public GearIcons(string? cacheDirectory, TextWriter note, string? datDirectory = null, string? uiCacheDirectory = null)
    {
        _cacheDirectory = cacheDirectory;
        _uiCacheDirectory = uiCacheDirectory;
        _note = note ?? throw new ArgumentNullException(nameof(note));
        _datDirectory = datDirectory;
    }

    /// <summary>True once the dats were opened; false before the first icon, or when there are none.</summary>
    public bool HasDats => _manager is not null;

    /// <summary>The plain placeholder: a grey square with a darker edge, the same for every item.</summary>
    public byte[] Placeholder => _placeholder ??= PlaceholderPng();

    /// <summary>Reads an icon's fields from a request's path and query: <c>/icon/&lt;id&gt;?u=&amp;o=&amp;t=&amp;e=</c>, each in hex (0x...) or decimal.</summary>
    /// <param name="id">The path's id.</param>
    /// <param name="query">The query.</param>
    /// <param name="icon">The fields, when read.</param>
    public static bool TryParse(string id, IReadOnlyDictionary<string, string> query, out UiItemIcon icon)
    {
        ArgumentNullException.ThrowIfNull(query);
        icon = default;
        if (!TryNumber(id, out var iconId) || !Field("u", out var underlay) || !Field("o", out var overlay) || !Field("t", out var type) || !Field("e", out var effects))
        {
            return false;
        }

        icon = new UiItemIcon(iconId, underlay, overlay, type, effects);
        return true;

        bool Field(string name, out uint value)
        {
            value = 0;
            return !query.TryGetValue(name, out var text) || text.Length == 0 || TryNumber(text, out value);
        }
    }

    /// <summary>Reads a UI picture's id from a request's path: <c>0x06</c> and six more hex digits, then <c>.png</c> (a RenderSurface's id).</summary>
    /// <param name="name">The path after <c>/ui/</c>.</param>
    /// <param name="did">The id, when read.</param>
    public static bool TryParseUi(string name, out uint did)
    {
        ArgumentNullException.ThrowIfNull(name);
        did = 0;
        return name.Length == 14
            && name.StartsWith("0x06", StringComparison.OrdinalIgnoreCase)
            && name.EndsWith(".png", StringComparison.Ordinal)
            && name.AsSpan(2, 8).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0
            && uint.TryParse(name.AsSpan(2, 8), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out did);
    }

    /// <summary>A UI picture's PNG: from memory, else the disk cache, else decoded now; the placeholder with no dats; null when the dats hold no such picture.</summary>
    /// <param name="did">The picture's id.</param>
    public byte[]? UiPng(uint did)
    {
        if (_uiMemory.TryGetValue(did, out var kept))
        {
            return kept;
        }

        var file = _uiCacheDirectory is null ? null : Path.Combine(_uiCacheDirectory, string.Create(CultureInfo.InvariantCulture, $"{did:X8}.png"));
        if (file is not null && File.Exists(file))
        {
            var saved = File.ReadAllBytes(file);
            KeepUi(did, saved);
            return saved;
        }

        byte[] png;
        lock (_gate)
        {
            if (Manager() is null || _images is null)
            {
                return Placeholder; // never cached: the dats may be put in place later
            }

            if (_images.TryGetImage(did, out var image) != UiImageLookup.Ready || image is null || image.Width == 0 || image.Height == 0)
            {
                return null;
            }

            png = PngWriter.Encode(image.Width, image.Height, Opaque(image));
        }

        if (file is not null)
        {
            Save(file, png);
        }

        KeepUi(did, png);
        return png;
    }

    /// <summary>The icon's PNG: from memory, else the disk cache, else composed now.</summary>
    /// <param name="icon">The item's icon fields.</param>
    public byte[] Png(UiItemIcon icon)
    {
        var key = icon with { StackSize = 1, Name = null, PluralName = null };
        if (_memory.TryGetValue(key, out var kept))
        {
            return kept;
        }

        var file = _cacheDirectory is null ? null : Path.Combine(_cacheDirectory, FileName(key));
        if (file is not null && File.Exists(file))
        {
            var saved = File.ReadAllBytes(file);
            Keep(key, saved);
            return saved;
        }

        if (!TryCompose(key, out var png))
        {
            return Placeholder; // never cached: the dats may be put in place later
        }

        if (file is not null)
        {
            Save(file, png);
        }

        Keep(key, png);
        return png;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _dats?.Dispose();
            _dats = null;
            _manager = null;
            _images = null;
        }
    }

    // A picture written to the disk cache whole (a temp file moved into its name); a failed write is said once, and the picture is still served.
    private void Save(string file, byte[] png)
    {
        var temporary = file + "." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temporary, png);
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
            {
            }

            if (Interlocked.Exchange(ref _cacheFailed, 1) == 0)
            {
                _note.WriteLine("lifestone-mcp: the gear page cannot write its picture cache (" + e.GetType().Name + "): pictures are kept in memory only");
            }
        }
    }

    private void KeepUi(uint did, byte[] png)
    {
        if (_uiMemory.Count >= MemoryCap)
        {
            _uiMemory.Clear();
        }

        _uiMemory[did] = png;
    }

    // The picture's pixels as the game blits them: an X8R8G8B8, R8G8B8 or JPEG picture is opaque whatever its fourth byte holds (UiPixelFormat).
    private static byte[] Opaque(UiImage image)
    {
        if (image.Format is not (UiPixelFormat.Xrgb or UiPixelFormat.Rgb))
        {
            return image.Pixels;
        }

        var pixels = (byte[])image.Pixels.Clone();
        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = 0xFF;
        }

        return pixels;
    }

    private void Keep(UiItemIcon key, byte[] png)
    {
        if (_memory.Count >= MemoryCap)
        {
            _memory.Clear();
        }

        _memory[key] = png;
    }

    private bool TryCompose(UiItemIcon icon, [NotNullWhen(true)] out byte[]? png)
    {
        png = null;
        if (icon.IconId == 0)
        {
            return false;
        }

        lock (_gate)
        {
            if (Manager() is not { } manager)
            {
                return false;
            }

            var image = UiItemIcons.Compose(manager, icon, out var pending);
            if (pending || image is null || image.Width != Size || image.Height != Size)
            {
                return false;
            }

            png = PngWriter.Encode(image.Width, image.Height, image.Pixels);
            return true;
        }
    }

    // The element manager Compose reads its images and enum maps from, over the dats opened at the first icon; null with no dats.
    private UiElementManager? Manager()
    {
        if (_opened)
        {
            return _manager;
        }

        _opened = true;
        if (!DatSet.Exists(_datDirectory))
        {
            _note.WriteLine("lifestone-mcp: the gear page found no dats (" + DatSet.DirectoryEnvironmentVariable + " or the checkout's dats folder): every icon is a plain placeholder");
            return null;
        }

        try
        {
            _dats = DatSet.Open(_datDirectory);
            var log = new NoteLog(_note);
            _images = new DatUiImageSource(new TextureLoader(_dats), log);
            _manager = new UiElementManager(new UiServices
            {
                Descs = NoLayouts.Instance,
                Log = log,
                Images = _images,
                EnumMaps = _dats.EnumMaps,
            });
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _note.WriteLine("lifestone-mcp: the gear page cannot open the dats (" + e.GetType().Name + "): every icon is a plain placeholder");
            _dats?.Dispose();
            _dats = null;
            _manager = null;
            _images = null;
        }

        return _manager;
    }

    private static string FileName(UiItemIcon icon) =>
        string.Create(CultureInfo.InvariantCulture, $"{icon.IconId:X8}-{icon.UnderlayId:X8}-{icon.OverlayId:X8}-{icon.ItemType:X8}-{icon.UiEffects:X8}.png");

    private static bool TryNumber(string text, out uint value) =>
        text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)
            : uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static byte[] PlaceholderPng()
    {
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var edge = x == 0 || y == 0 || x == Size - 1 || y == Size - 1;
                var i = ((y * Size) + x) * 4;
                var shade = (byte)(edge ? 0x55 : 0x99);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = shade;
                pixels[i + 3] = 0xFF;
            }
        }

        return PngWriter.Encode(Size, Size, pixels);
    }

    // The element manager needs a layout source; composing an icon reads none.
    private sealed class NoLayouts : IUiDescSource
    {
        public static readonly NoLayouts Instance = new();

        public bool TryResolveLayoutEnum(uint layoutEnum, out uint layoutId)
        {
            layoutId = 0;
            return false;
        }

        public bool TryGetLayout(uint layoutId, [NotNullWhen(true)] out UiLayout? layout)
        {
            layout = null;
            return false;
        }

        public UiResolveResult InqFullDesc(UiElementDesc local) => new(null, "the gear page reads no layouts");
    }

    // The composer's missing-image lines, to the server's stderr.
    private sealed class NoteLog(TextWriter note) : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => severity >= LogSeverity.Warning;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields)
        {
            if (IsEnabled(severity))
            {
                note.WriteLine("lifestone-mcp: gear page icons: " + message);
            }
        }
    }
}
