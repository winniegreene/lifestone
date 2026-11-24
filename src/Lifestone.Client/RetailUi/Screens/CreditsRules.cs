namespace Lifestone.Client.RetailUi.Screens;

// Re-expressed from gmCreditsUI (11.6096 0x004E7AD0 to 0x004E8660): the constructor 0x004E7FA0, Initialize 0x004E7D30, GetNextPictureID 0x004E7B00, CreateAndAddPicture 0x004E81B0,
// ScrollPictures 0x004E82A0, ScrollText 0x004E84E0.
/// <summary>
/// The credits' rules with no element in them (docs/retail-ui.md section 18.1): the ids the screen reads, the alternate keys, the roll's duration, progress and text top, the picture order
/// and the removal of a picture that left the top. No game number is typed here: the field sizes, the string table, the speed and the pictures are the layout's.
/// </summary>
public static class CreditsRules
{
    /// <summary>The credits' layout enum (layout 0x21000003 in the dats).</summary>
    public const uint LayoutEnum = 0x10000004;

    /// <summary>The text field of the normal roll.</summary>
    public const uint TextField = 0x10000410;

    /// <summary>The text field of the alternate roll.</summary>
    public const uint AlternateTextField = 0x10000412;

    /// <summary>The picture field of the normal roll.</summary>
    public const uint PictureField = 0x10000413;

    /// <summary>The picture field of the alternate roll.</summary>
    public const uint AlternatePictureField = 0x10000414;

    /// <summary>The element id of each picture made (<c>CreateAndAddPicture</c>).</summary>
    public const uint PictureElement = 0x10000415;

    /// <summary>The text field's enum property naming its text element.</summary>
    public const uint TextElementProperty = 0x10000002;

    /// <summary>The text field's DataId property: the credits string table.</summary>
    public const uint StringTableProperty = 0x10000003;

    /// <summary>The text field's float property: the roll's speed.</summary>
    public const uint SpeedProperty = 0x10000004;

    /// <summary>The picture field's array property: the pictures' DataIds.</summary>
    public const uint PicturesProperty = 0x10000005;

    /// <summary>The input map of Enter and Escape, which leave the credits.</summary>
    public const uint InputMap = 9;

    /// <summary>The input map's priority (the constructor's).</summary>
    public const int InputMapPriority = 3000;

    /// <summary>The credit strings' token stem: <c>ID_Credits1</c>, <c>ID_Credits2</c>, ...</summary>
    public const string StringToken = "ID_Credits";

    /// <summary>The leave's wait dialog string (<c>MakePleaseWaitDialog</c> 0x004E8380).</summary>
    public const string WaitToken = "ID_Wait_PleaseWait";

    /// <summary>The wait string's table enum.</summary>
    public const uint WaitTableEnum = 0x10000001;

    /// <summary>The speed when the text field has none (the constructor's value).</summary>
    public const float DefaultSpeed = 1.0f;

    private const uint Shift = 0x80000000;
    private const uint Ctrl = 0x40000000;
    private const uint Alt = 0x20000000;

    /// <summary>The alternate roll: Ctrl and Alt held and Shift not (the constructor reads the input manager's three meta keys).</summary>
    public static bool IsAlternate(uint metaMode) => (metaMode & Ctrl) != 0 && (metaMode & Alt) != 0 && (metaMode & Shift) == 0;

    /// <summary>
    /// The roll's length in seconds (<c>Initialize</c>): the distance the text travels, the field's height and the text's, over a speed scaled by the field's height plus the mean line height
    /// (<paramref name="textHeight"/> over <paramref name="firstMissing"/>, the first credit index the table lacks).
    /// </summary>
    public static double Duration(int fieldHeight, int textHeight, int firstMissing, float speed)
    {
        var rate = (((double)textHeight / Math.Max(1, firstMissing)) + fieldHeight) / speed;
        return rate <= 0 ? 0 : (fieldHeight + textHeight) / rate;
    }

    /// <summary>How far the roll is, 0 to 1 (<c>ScrollText</c>): 1 when the duration is 0.</summary>
    public static float Progress(double now, double end, double duration) =>
        duration <= 0 ? 1f : (float)Math.Clamp(1 - ((end - now) / duration), 0, 1);

    /// <summary>The text's top in the field at <paramref name="progress"/>: just under the field at 0, its last line gone off the top at 1 (the product is truncated, as retail's cast).</summary>
    public static int TextTop(int fieldHeight, int textHeight, float progress) =>
        fieldHeight - (int)Math.Floor((textHeight + fieldHeight) * (double)Math.Max(0, progress));

    /// <summary>The picture to show next (<c>GetNextPictureID</c>): the index <paramref name="next"/> holds, which then moves on; -1 when there is none.</summary>
    public static int NextPicture(ref int next, int count)
    {
        if (count <= 0)
        {
            return -1;
        }

        var index = ((next % count) + count) % count;
        next = (index + 1) % count;
        return index;
    }

    /// <summary>The first picture's top: one pixel under the field.</summary>
    public static int FirstPictureTop(int fieldHeight) => fieldHeight + 1;

    /// <summary>A later picture's top: one under the last picture's inclusive bottom, so the pictures touch.</summary>
    public static int NextPictureTop(int lastBottomInclusive) => lastBottomInclusive + 1;

    /// <summary>
    /// Takes the first picture out of <paramref name="pictures"/>. Retail (<paramref name="retail"/>) moves the last into its slot (<c>ScrollPictures</c>), so the list's last is no longer the lowest
    /// picture: the next one is placed on the one before it, and the pictures that leave the top after the first are never removed. Lifestone keeps the order.
    /// </summary>
    public static void RemoveFirst<T>(List<T> pictures, bool retail)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        if (pictures.Count == 0)
        {
            return;
        }

        if (retail)
        {
            pictures[0] = pictures[^1];
            pictures.RemoveAt(pictures.Count - 1);
        }
        else
        {
            pictures.RemoveAt(0);
        }
    }
}
