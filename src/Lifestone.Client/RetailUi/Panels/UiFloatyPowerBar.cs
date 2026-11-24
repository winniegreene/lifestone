using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The floaty power bar (<c>gmFloatyPowerBarUI</c>, class 0x10000053, window 0x10000613 of the gameplay layout, window kind 13; <c>Register</c> 11.6096 0x004D1D10): the only power bar retail ever shows. It is
/// <see cref="GamePowerBar"/> with a frame: the advanced combat UI's attack bar (mode 2) and every jump bar (mode 3) charge here (docs/retail-ui.md section 23.8.1).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this one.</b> The Begin and Finish notices (<c>CM_Character::SendNotice_BeginPowerbar</c> 0x006A3440, <c>SendNotice_FinishPowerbar</c> 0x006A3540) reach the handlers registered for their ids, and only
/// <c>gmFloatyPowerBarUI::PostInit</c> (0x004D1D30) registers them (read in the 11.4186 decompile). <c>gmPowerbarUI::PostInit</c> (0x004DB140) registers nothing, so the SmartBox strip 0x10000044 keeps its class and stays hidden.
/// </para>
/// <para>
/// <b>Built.</b> <c>PostInit</c> reads the window kind (property 0x1000007E) and takes the two border sets; <c>UpdateLockedStatus</c> (0x004D1B10) shows the bars while unlocked and the plain fields while locked; <c>MoveTo</c>
/// (0x004D2400) keeps the window inside its parent. <see cref="Screens.GameWindowLocks"/> calls <see cref="UpdateLockedStatus"/> with the UI lock; until then the window is unlocked.
/// </para>
/// <para>
/// <b>Not built.</b> Retail writes the place, size and visibility to the per-window options 0x10000086 to 0x1000008A (<c>MoveTo</c>, <c>ResizeTo</c> 0x004D2290, <c>SetVisible</c> 0x004D2600) and reads them back at each player
/// description (<c>UpdateFromPlayerModule</c> 0x004D2030). Lifestone keeps the place in the screen layout file (tag <c>&lt;PBAR&gt;</c>), so those options are not written and a bar saved visible at log-off is not restored.
/// </para>
/// </remarks>
public sealed class UiFloatyPowerBar : GamePowerBar
{
    /// <summary>The class id (<c>gmFloatyPowerBarUI::GetUIElementType</c>, 11.6096 0x004D1AD0).</summary>
    public new const uint RetailClassId = 0x10000053;

    /// <summary>The window's element id in the gameplay layout.</summary>
    public const uint FloatyWindowId = 0x10000613;

    /// <summary>The master property that says which floaty window this is (<c>m_eWindowID</c>, read in <c>PostInit</c>).</summary>
    public const uint WindowIdProperty = 0x1000007E;

    /// <summary>The borders shown while the UI is not locked, in <c>PostInit</c>'s order: top drag bar, left, bottom drag bar, right, then the corners (top left, top right, bottom left, bottom right).</summary>
    public static readonly uint[] BorderIds = [0x1000068C, 0x1000068E, 0x10000690, 0x10000692, 0x1000068B, 0x1000068D, 0x1000068F, 0x10000691];

    /// <summary>The plain borders shown while the UI is locked, in the same order.</summary>
    public static readonly uint[] LockedBorderIds = [0x10000684, 0x10000686, 0x10000688, 0x1000068A, 0x10000683, 0x10000685, 0x10000687, 0x10000689];

    private readonly UiElement?[] _borders = new UiElement?[8];
    private readonly UiElement?[] _lockedBorders = new UiElement?[8];

    /// <summary>A floaty power bar of <paramref name="init"/>.</summary>
    public UiFloatyPowerBar(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>Which floaty window this is (master property 0x1000007E; 0 when the layout gives none).</summary>
    public uint WindowKind { get; private set; }

    /// <summary>True when the locked borders show.</summary>
    public bool Locked { get; private set; }

    /// <summary><c>gmFloatyPowerBarUI::PostInit</c> (11.6096 0x004D1D30): the base's (the recklessness field hidden), then the window kind and the two border sets, then the lock's look.</summary>
    protected internal override void PostInit()
    {
        base.PostInit();
        WindowKind = TryGetEnumProperty(WindowIdProperty, out var kind) ? kind : 0;
        for (var i = 0; i < BorderIds.Length; i++)
        {
            _borders[i] = GetChildRecursive(BorderIds[i]);
            _lockedBorders[i] = GetChildRecursive(LockedBorderIds[i]);
        }

        UpdateLockedStatus(locked: false); // GameWindowLocks applies the character's lock once the description is known
    }

    /// <summary><c>gmFloatyPowerBarUI::UpdateLockedStatus</c> (11.6096 0x004D1B10): the bars show while unlocked, the plain fields while locked.</summary>
    public void UpdateLockedStatus(bool locked)
    {
        Locked = locked;
        for (var i = 0; i < _borders.Length; i++)
        {
            _borders[i]?.SetVisible(!locked);
            _lockedBorders[i]?.SetVisible(locked);
        }
    }

    /// <summary><c>gmFloatyPowerBarUI::MoveTo</c> (11.6096 0x004D2400): the place is kept inside the parent (the right and bottom edges first, then not left of or above it).</summary>
    public override void MoveTo(int x, int y)
    {
        if (Parent is { } parent)
        {
            if (x > parent.Box.Width - Box.Width)
            {
                x = parent.Box.Width - Box.Width;
            }

            if (y > parent.Box.Height - Box.Height)
            {
                y = parent.Box.Height - Box.Height;
            }

            x = Math.Max(x, 0);
            y = Math.Max(y, 0);
        }

        base.MoveTo(x, y);
    }
}
