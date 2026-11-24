using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Screens;

// Re-expressed from gmCreditsUI (11.6096 0x004E7AD0 to 0x004E8660): the constructor 0x004E7FA0, ~gmCreditsUI 0x004E7C50, Initialize 0x004E7D30, ListenToGlobalMessage 0x004E7AD0,
// GetNextPictureID 0x004E7B00, CreateAndAddPicture 0x004E81B0, ScrollPictures 0x004E82A0, MakePleaseWaitDialog 0x004E8380, ScrollText 0x004E84E0, OnAction 0x004E8630, Update 0x004E8660.
/// <summary>
/// The credits (UI mode 0x10000005, <c>gmCreditsUI</c>; docs/retail-ui.md section 18.1): the dats' credit strings roll up the right half and the credit pictures scroll up the left half; Enter or
/// Escape, or the roll's end, returns to character management through retail's Please Wait. Ctrl and Alt held when it opens give retail's alternate roll. The rules without elements are
/// <see cref="CreditsRules"/>.
/// </summary>
/// <remarks>
/// The screen has two roots (the picture field and the text field), so it is not a <see cref="UiLoginScreen"/>. Positions are in display coordinates (the boxes relative to the forced
/// display's root), which is retail's screen while the display is forced. Retail lays the glyphs out again every frame; the text never changes after it is filled, so it is laid out once.
/// </remarks>
public sealed class CreditsScreen : IUiScreen, IInputActionSink
{
    private readonly UiLoginContext _context;
    private readonly UiElement? _pictureField;
    private readonly UiElement? _textField;
    private readonly UiTextElement? _text;
    private readonly bool _retailPictures;
    private readonly List<UiElement> _pictures = [];
    private readonly List<uint> _pictureIds = [];
    private readonly Dictionary<UiElement, uint> _unsized = [];
    private readonly List<uint> _shownIds = [];
    private int _nextPicture;
    private double _duration;
    private double _end;
    private bool _registered;
    private bool _frames;
    private uint _waitContext;
    private bool _disposed;

    /// <summary>The credits over <paramref name="context"/>.</summary>
    public CreditsScreen(UiLoginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        Manager.ForceDisplayResolution(true); // retail's display is still forced here (gmClient::Init 0x004049A0; only the game screen releases it)
        IsAlternate = CreditsRules.IsAlternate(Manager.Input.MetaMode);
        _retailPictures = (Manager.Services.RetailGlitches & UiRetailGlitches.CreditsPictures) != 0;
        _pictureField = Root(IsAlternate ? CreditsRules.AlternatePictureField : CreditsRules.PictureField);
        _textField = Root(IsAlternate ? CreditsRules.AlternateTextField : CreditsRules.TextField);
        if (_textField is not null)
        {
            if (_textField.TryGetEnumProperty(CreditsRules.TextElementProperty, out var textId) && _textField.GetChildRecursive(textId) is UiTextElement text)
            {
                _text = text;
            }
            else
            {
                Log.Error(UiElementManager.Category, $"gmCreditsUI: the text field 0x{_textField.ElementId:X8} names no text element (property 0x{CreditsRules.TextElementProperty:X8}); the credits do not roll");
            }
        }

        Initialize();
        _registered = Manager.Input.RegisterInputMap(CreditsRules.InputMap, this, CreditsRules.InputMapPriority);
    }

    /// <summary>True for the alternate roll (Ctrl and Alt held when the screen opened).</summary>
    public bool IsAlternate { get; }

    /// <summary>How many credit strings the text holds.</summary>
    public int StringCount { get; private set; }

    /// <summary>The text's height (its laid-out paper), in pixels.</summary>
    public int TextHeight { get; private set; }

    /// <summary>The field's height the text rolls through.</summary>
    public int FieldHeight => _textField?.Box.Height ?? 0;

    /// <summary>The roll's length in seconds (0 without text).</summary>
    public double Duration => _duration;

    /// <summary>How far the roll is now, 0 to 1.</summary>
    public float Progress => CreditsRules.Progress(Manager.Now, _end, _duration);

    /// <summary>The text element's top in its field now, or null without one.</summary>
    public int? TextTop => _text?.Box.Y0;

    /// <summary>The roll's speed (the text field's property, or <see cref="CreditsRules.DefaultSpeed"/>).</summary>
    public float Speed { get; private set; } = CreditsRules.DefaultSpeed;

    /// <summary>The pictures on screen now, oldest first in the screen's own list.</summary>
    public IReadOnlyList<UiElement> Pictures => _pictures;

    /// <summary>The picture DataIds the layout gives, in its order.</summary>
    public IReadOnlyList<uint> PictureSet => _pictureIds;

    /// <summary>The DataIds of the pictures made, in the order they were made.</summary>
    public IReadOnlyList<uint> PictureIds => _shownIds;

    /// <summary>True once Enter, Escape or the roll's end asked to leave.</summary>
    public bool Leaving { get; private set; }

    /// <summary>The Please Wait dialog's context, or 0.</summary>
    public uint WaitDialog => _waitContext;

    private UiElementManager Manager => _context.Manager;

    private ILogSink Log => Manager.Services.Log;

    /// <inheritdoc/>
    public void DisplayError(in UiStringRef text) =>
        Manager.LogOnce("screen:gmCreditsUI:error", LogSeverity.Info, $"gmCreditsUI was queued with an error ({text}) but shows none");

    /// <inheritdoc/>
    public void Update()
    {
        if (_disposed || !_frames)
        {
            return;
        }

        SizePendingPictures();
        ScrollPictures(ScrollText());
    }

    /// <inheritdoc/>
    public void Show(bool visible)
    {
        _pictureField?.SetVisible(visible);
        _textField?.SetVisible(visible);
    }

    /// <inheritdoc/>
    public bool OnInputAction(uint inputMapId, uint actionId, RetailActivation activation)
    {
        if (inputMapId != CreditsRules.InputMap || _disposed)
        {
            return false;
        }

        if (activation.Start)
        {
            Leave("a key of map 9");
        }

        return true; // retail's OnAction takes every event of the map
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_registered)
        {
            Manager.Input.UnregisterInputMap(CreditsRules.InputMap, this);
        }

        if (_waitContext != 0)
        {
            Manager.Dialogs.CloseDialog(_waitContext);
            _waitContext = 0;
        }

        foreach (var root in new[] { _pictureField, _textField })
        {
            if (root is not null)
            {
                Manager.DeleteElement(root); // the pictures go with the picture field
            }
        }

        _pictures.Clear();
        _unsized.Clear();
    }

    private UiElement? Root(uint elementId)
    {
        var root = Manager.CreateRootElement(CreditsRules.LayoutEnum, elementId);
        if (root is null)
        {
            Log.Error(UiElementManager.Category, $"gmCreditsUI: root 0x{elementId:X8} of layout enum 0x{CreditsRules.LayoutEnum:X8} does not exist in the layouts; it shows nothing");
        }

        return root;
    }

    // Initialize 0x004E7D30: the frame message, then the strings, the placement, the duration and the pictures.
    private void Initialize()
    {
        if (_textField is null || _text is null)
        {
            return; // nothing registered: the screen sits until Enter or Escape, as retail's
        }

        _frames = true;
        var fieldWidth = _textField.Box.Width;
        var fieldHeight = _textField.Box.Height;
        if (!_textField.TryGetDataIdProperty(CreditsRules.StringTableProperty, out var table))
        {
            Log.Error(UiElementManager.Category, $"gmCreditsUI: the text field 0x{_textField.ElementId:X8} names no string table (property 0x{CreditsRules.StringTableProperty:X8}); the roll ends at once, as retail's");
            return; // the duration stays 0: the first frame leaves
        }

        var strings = Manager.Services.Strings;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var index = 1;
        var all = new System.Text.StringBuilder();
        while (strings is not null && strings.TryGetString(new UiStringRef(StringHash.Tokenize(CreditsRules.StringToken + index.ToString(CultureInfo.InvariantCulture)), table), out var line))
        {
            all.Append(line); // AppendStringInfo 0x00469FA0 appends with no separator; one append of the whole run shows the same text
            index++;
        }

        StringCount = index - 1;
        var gatherMs = watch.Elapsed.TotalMilliseconds;
        _text.AppendText(all.ToString());
        var appendMs = watch.Elapsed.TotalMilliseconds - gatherMs;
        _text.MoveTo(0, fieldHeight);
        _text.ResizeTo(fieldWidth, 0);
        _text.RecalculateGlyphList();
        TextHeight = _text.PaperHeight;
        var layoutMs = watch.Elapsed.TotalMilliseconds - gatherMs - appendMs;
        _text.ResizeTo(fieldWidth, TextHeight);
        if (_textField.TryGetFloatProperty(CreditsRules.SpeedProperty, out var speed))
        {
            Speed = speed;
        }

        _duration = CreditsRules.Duration(fieldHeight, TextHeight, index, Speed);
        _end = Manager.Now + _duration;
        if (_pictureField is not null && _pictureField.InqProperty(CreditsRules.PicturesProperty, out var property) && property is UiArrayProperty array)
        {
            _pictureIds.AddRange(array.Items.OfType<UiDataIdProperty>().Select(static p => p.Value));
        }

        if (strings is null)
        {
            Log.Error(UiElementManager.Category, "gmCreditsUI: no string source is wired; the credits have no text");
        }

        Log.Info(
            UiElementManager.Category,
            "gmCreditsUI: the credits roll",
            new LogField("alternate", IsAlternate ? "yes" : "no"),
            new LogField("table", "0x" + table.ToString("X8", CultureInfo.InvariantCulture)),
            new LogField("strings", StringCount.ToString(CultureInfo.InvariantCulture)),
            new LogField("text_height", TextHeight.ToString(CultureInfo.InvariantCulture)),
            new LogField("speed", Speed.ToString("0.###", CultureInfo.InvariantCulture)),
            new LogField("duration_s", _duration.ToString("0.###", CultureInfo.InvariantCulture)),
            new LogField("pictures", _pictureIds.Count.ToString(CultureInfo.InvariantCulture)),
            new LogField("build_ms", watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)),
            new LogField("gather_ms", gatherMs.ToString("0.#", CultureInfo.InvariantCulture)),
            new LogField("append_ms", appendMs.ToString("0.#", CultureInfo.InvariantCulture)),
            new LogField("layout_ms", layoutMs.ToString("0.#", CultureInfo.InvariantCulture)));
    }

    // ScrollText 0x004E84E0: the text's new top for the progress; returns how far it rose. At the end it leaves (after the move).
    private int ScrollText()
    {
        if (_text is null || _textField is null)
        {
            return 0;
        }

        var progress = CreditsRules.Progress(Manager.Now, _end, _duration);
        var oldTop = _text.Box.Y0;
        var top = CreditsRules.TextTop(_textField.Box.Height, TextHeight, progress);
        _text.MoveTo(_text.Box.X0, top);
        if (progress >= 1f)
        {
            Leave("the roll's end");
            return 0;
        }

        return oldTop - top;
    }

    // ScrollPictures 0x004E82A0: each picture rises; the first is removed once it is above the top; then one more is made while the last's top is inside the field.
    private void ScrollPictures(int pixels)
    {
        if (_pictureField is null)
        {
            return;
        }

        if (_pictures.Count > 0)
        {
            foreach (var picture in _pictures)
            {
                picture.MoveTo(0, picture.Box.Y0 - pixels);
            }

            if (_pictures[0].Box.Y1 < 0)
            {
                var gone = _pictures[0];
                CreditsRules.RemoveFirst(_pictures, _retailPictures);
                _unsized.Remove(gone);
                Manager.DeleteElement(gone);
            }
        }
        else
        {
            CreateAndAddPicture();
        }

        if (_pictures.Count > 0 && _pictures[^1].Box.Y0 < _pictureField.Box.Height)
        {
            CreateAndAddPicture();
        }
    }

    // CreateAndAddPicture 0x004E81B0 with GetNextPictureID 0x004E7B00.
    private void CreateAndAddPicture()
    {
        if (_pictureField is null)
        {
            return;
        }

        var index = CreditsRules.NextPicture(ref _nextPicture, _pictureIds.Count);
        if (index < 0)
        {
            return;
        }

        var did = _pictureIds[index];
        var top = _pictures.Count == 0 ? CreditsRules.FirstPictureTop(_pictureField.Box.Height) : CreditsRules.NextPictureTop(_pictures[^1].Box.Y1);

        // Retail makes a bare Field desc with this id and sizes it by its image; the layout's own 0x10000415 is the same Field at the images' size.
        var picture = Manager.CreateChildElement(_pictureField, _pictureField.Desc.SourceLayout, CreditsRules.PictureElement);
        if (picture is null)
        {
            Manager.LogOnce("credits:picture-desc", LogSeverity.Error, $"gmCreditsUI: the picture element 0x{CreditsRules.PictureElement:X8} could not be made; no picture shows");
            return;
        }

        picture.MoveTo(0, top);
        picture.SetImageByDid(did, UiDrawMode.Normal);
        _pictures.Add(picture);
        _shownIds.Add(did);
        if (!SizeByImage(picture, did))
        {
            _unsized[picture] = did;
        }
    }

    private void SizePendingPictures()
    {
        if (_unsized.Count == 0)
        {
            return; // the usual frame: no copy of the empty set
        }

        foreach (var (picture, did) in _unsized.ToList())
        {
            if (picture.IsDeleted || SizeByImage(picture, did))
            {
                _unsized.Remove(picture);
            }
        }
    }

    // InqImageSize 0x00460090: the picture takes its image's size.
    private bool SizeByImage(UiElement picture, uint did)
    {
        if (Manager.Services.Images is not { } images)
        {
            Manager.LogOnce("credits:no-images", LogSeverity.Warning, "gmCreditsUI: no image source is wired; the pictures keep the layout's size");
            return true;
        }

        switch (images.TryGetImage(did, out var image))
        {
            case UiImageLookup.Ready:
                picture.ResizeTo(image!.Width, image.Height);
                return true;
            case UiImageLookup.Pending:
                Manager.LogOnce("credits:picture-pending", LogSeverity.Info, "gmCreditsUI: a picture's image is still decoding; it keeps the layout's size until it is ready");
                return false;
            default:
                Manager.LogOnce($"credits:picture-missing:{did:X8}", LogSeverity.Warning, $"gmCreditsUI: picture 0x{did:X8} is missing; it keeps the layout's size (retail draws its default graphic)");
                return true;
        }
    }

    // OnAction 0x004E8630 and the roll's end: the wait dialog, then character management.
    private void Leave(string why)
    {
        if (Leaving)
        {
            return;
        }

        Leaving = true;
        _frames = false;
        MakePleaseWaitDialog();
        Log.Info(UiElementManager.Category, "gmCreditsUI: the credits end (" + why + "); back to character management");
        _context.Flow.QueueUIMode(UiModes.CharacterManagement);
    }

    // MakePleaseWaitDialog 0x004E8380: type 2, not modal, the default queue.
    private void MakePleaseWaitDialog()
    {
        if (Manager.Services.Strings is not { } strings || !strings.TryReference(CreditsRules.WaitTableEnum, CreditsRules.WaitToken, out var text))
        {
            Log.Error(UiElementManager.Category, $"gmCreditsUI: {CreditsRules.WaitToken} is not in the string tables; no wait dialog shows");
            return;
        }

        _waitContext = Manager.Dialogs.MakeCallbackDialog(UiDialogData.Of(UiDialogType.Wait, text), _ => _waitContext = 0);
    }
}
