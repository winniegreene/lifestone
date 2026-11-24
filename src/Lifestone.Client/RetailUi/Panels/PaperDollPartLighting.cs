using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The paperdoll's part selection lighting (retail-gap slice S16, closes <c>TODO(m3-paperdoll-part-lighting)</c>; docs/retail-ui.md section 23.5): when an object becomes the selected one, the body parts of the figure it covers
/// flash bright, then dark, then return to their own light. Engine-agnostic: the rules and the flash's state; <see cref="GamePaperDoll"/> runs it and <see cref="PaperDollFigure"/> carries the result to the drawing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Retail.</b> <c>gmPaperDollUI::RecvNotice_SetSelectedItem</c> (11.6096 0x004A51E0) calls <c>BeginPartSelectionLighting</c> (0x004A4FC0) for a new selection that is not 0, with the mask
/// <c>GetSelectionMaskFromObject</c> (0x004A4EC0) makes (<see cref="SelectionMask"/>). A mask of 0 does nothing (a ring, a weapon: no flash, and a running flash runs out). Otherwise the flip count is 1, the next flip
/// now, the figure's lighting restored (<c>CPhysicsObj::RestoreLighting</c> 0x00512580) and the per-frame tick registered. <c>UpdatePartSelectionLighting</c> (0x004A46D0) on each tick once the time is reached: count 1
/// applies the high light (luminosity <c>LIGHT_HIGH_MIN</c> 0.99, diffuse <c>LIGHT_HIGH_MAX</c> 1.0), count 2 the low light (<c>LIGHT_LOW_MIN</c> 0.0, <c>LIGHT_LOW_MAX</c> 0.35), each followed by the next flip 0.2 s later;
/// count 3 ends it (<c>EndPartSelectionLighting</c>, 11.4186 0x004A3C70: count and mask 0, lighting restored, tick unregistered). So the parts are bright at once, dark 0.2 s later and their own 0.4 s after the selection.
/// <c>ApplyPartSelectionLighting</c> (0x004A4010) lights every part for the whole-body mask, else the Setup parts of each region (<see cref="PartsOf"/>).
/// </para>
/// </remarks>
public sealed class PaperDollPartLighting
{
    /// <summary>The mask <c>GetSelectionMaskFromObject</c> gives the player itself: the whole body (<c>CPhysicsObj::SetLighting</c> on every part).</summary>
    public const uint WholeBody = 0x7FFFFFFF;

    /// <summary>The time between two flips, seconds (<c>UpdatePartSelectionLighting</c> 0x004A46D0).</summary>
    public const double FlipSeconds = 0.2;

    /// <summary>The high light's emissive (<c>LIGHT_HIGH_MIN</c>).</summary>
    public const float HighLuminosity = 0.99f;

    /// <summary>The high light's diffuse (<c>LIGHT_HIGH_MAX</c>).</summary>
    public const float HighDiffuse = 1.0f;

    /// <summary>The low light's emissive (<c>LIGHT_LOW_MIN</c>).</summary>
    public const float LowLuminosity = 0f;

    /// <summary>The low light's diffuse (<c>LIGHT_LOW_MAX</c>).</summary>
    public const float LowDiffuse = 0.35f;

    /// <summary>The most parts one mask lights (<see cref="PartsOf"/>'s buffer size; the foot region has four).</summary>
    public const int MaxParts = 17;

    /// <summary>The body groups <c>GetSelectionMaskFromObject</c> asks <c>GetUpperInvObj</c> about, with the bit each sets: abdomen, upper leg, lower leg, foot, chest, upper arm, lower arm, hand, head.</summary>
    private static readonly (uint Group, uint Bit)[] Groups =
    [
        (0x404, 0x4), (0x2040, 0x40), (0x4080, 0x80), (0x100, 0x100), (0x202, 0x2), (0x808, 0x8), (0x1010, 0x10), (0x20, 0x20), (0x1, 0x1),
    ];

    private int _flipCount;
    private double _nextFlip;
    private uint _mask;
    private bool _on;
    private float _luminosity;
    private float _diffuse = 1f;

    /// <summary>The flip count: 0 while no flash runs, else 1 (high next), 2 (low next) or 3 (the end next).</summary>
    public int FlipCount => _flipCount;

    /// <summary>The mask the flash lights (0 while none runs).</summary>
    public uint Mask => _mask;

    /// <summary>True while a flash runs.</summary>
    public bool Running => _flipCount != 0;

    /// <summary>
    /// <c>gmPaperDollUI::GetSelectionMaskFromObject</c> (11.6096 0x004A4EC0): the player is the whole body; any other object the OR of the regions whose upper worn item (<see cref="GamePaperDoll.UpperItemAt"/>,
    /// <c>GetUpperInvObj</c> 0x004A4AC0) it is. 0 for an object that is the upper item of no region (a ring, a weapon, an item in a pack).
    /// </summary>
    public static uint SelectionMask(IReadOnlyList<EquippedItem> equipped, uint objectId, uint playerGuid)
    {
        ArgumentNullException.ThrowIfNull(equipped);
        if (objectId == 0)
        {
            return 0;
        }

        if (objectId == playerGuid)
        {
            return WholeBody;
        }

        uint mask = 0;
        foreach (var (group, bit) in Groups)
        {
            if (GamePaperDoll.UpperItemAt(equipped, group, playerGuid) == objectId)
            {
                mask |= bit;
            }
        }

        return mask;
    }

    /// <summary>
    /// <c>gmPaperDollUI::ApplyPartSelectionLighting</c> (11.6096 0x004A4010): the Setup part indices the regions of <paramref name="mask"/> light, written to <paramref name="parts"/> (at least <see cref="MaxParts"/> long);
    /// returns the count. Head 1 → part 16; chest 2 (or 0x200) → 9; abdomen 4 (or 0x400) → 0; upper arm 8 (or 0x800) → 10, 13; lower arm 0x10 (or 0x1000) → 11, 14; upper leg 0x40 (or 0x2000) → 1, 5;
    /// lower leg 0x80 (or 0x4000) → 2, 6; hand 0x20 → 12, 15; foot 0x100 → 3, 7, 4, 8. The whole-body mask is every part (the caller lights them all), and gives 0 here.
    /// </summary>
    public static int PartsOf(uint mask, Span<int> parts)
    {
        if (mask == WholeBody)
        {
            return 0;
        }

        var n = 0;
        if ((mask & 0x1) != 0)
        {
            parts[n++] = 16;
        }

        if ((mask & (0x2 | 0x200)) != 0)
        {
            parts[n++] = 9;
        }

        if ((mask & (0x4 | 0x400)) != 0)
        {
            parts[n++] = 0;
        }

        if ((mask & (0x8 | 0x800)) != 0)
        {
            parts[n++] = 10;
            parts[n++] = 13;
        }

        if ((mask & (0x10 | 0x1000)) != 0)
        {
            parts[n++] = 11;
            parts[n++] = 14;
        }

        if ((mask & (0x40 | 0x2000)) != 0)
        {
            parts[n++] = 1;
            parts[n++] = 5;
        }

        if ((mask & (0x80 | 0x4000)) != 0)
        {
            parts[n++] = 2;
            parts[n++] = 6;
        }

        if ((mask & 0x20) != 0)
        {
            parts[n++] = 12;
            parts[n++] = 15;
        }

        if ((mask & 0x100) != 0)
        {
            parts[n++] = 3;
            parts[n++] = 7;
            parts[n++] = 4;
            parts[n++] = 8;
        }

        return n;
    }

    /// <summary>
    /// <c>BeginPartSelectionLighting</c> (11.6096 0x004A4FC0): a mask of 0 does nothing (a flash that runs runs on); any other starts the flash at <paramref name="now"/>, restoring the figure first. True when it started (the
    /// caller restores the figure's lighting).
    /// </summary>
    public bool Begin(uint mask, double now)
    {
        if (mask == 0)
        {
            return false;
        }

        _flipCount = 1;
        _nextFlip = now;
        _mask = mask;
        _on = false;
        return true;
    }

    /// <summary>
    /// <c>UpdatePartSelectionLighting</c> (11.6096 0x004A46D0), once per frame: at the flip time count 1 applies the high light, count 2 the low light (each sets the next flip 0.2 s on) and count 3 ends the flash. True when the
    /// light changed (the caller applies <see cref="TryGetCurrent"/> to the figure).
    /// </summary>
    public bool Update(double now)
    {
        if (_flipCount == 0 || now < _nextFlip)
        {
            return false;
        }

        switch (_flipCount)
        {
            case 1:
                (_on, _luminosity, _diffuse) = (true, HighLuminosity, HighDiffuse);
                break;
            case 2:
                (_on, _luminosity, _diffuse) = (true, LowLuminosity, LowDiffuse);
                break;
            default:
                End();
                return true;
        }

        _flipCount++;
        _nextFlip = now + FlipSeconds;
        return true;
    }

    /// <summary><c>EndPartSelectionLighting</c> (11.4186 0x004A3C70): the count and the mask 0, the figure's own light back.</summary>
    public void End()
    {
        _flipCount = 0;
        _mask = 0;
        _on = false;
        _luminosity = 0f;
        _diffuse = 1f;
    }

    /// <summary>The light the flash's parts draw with now, or false while they draw with their own (before the first flip and after the end).</summary>
    public bool TryGetCurrent(out float luminosity, out float diffuse)
    {
        luminosity = _luminosity;
        diffuse = _diffuse;
        return _on;
    }
}
