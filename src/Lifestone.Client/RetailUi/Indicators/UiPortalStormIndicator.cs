using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Indicators;

/// <summary>
/// The portal storm indicator (<c>gmUIElement_PortalStormIndicator</c>, UI class 0x10000005; docs/retail-ui.md section 23.23): a button that is lit while a storm brews
/// or is imminent and ghosted otherwise. The extent is not drawn. Its only instance in the dats is element 0x100000F1 of layout 0x21000015, which the end-of-retail gameplay
/// root does not reach, so retail shows no storm indicator on screen; the storm shows as its chat lines and the player's script.
/// </summary>
/// <remarks>
/// Retail's indicator registers for the level notice itself (<c>PostInit</c>, 11.6096 0x004E6E20); an element here has no session, so <see cref="PortalStormNotices"/> calls
/// <see cref="Update"/> for it.
/// </remarks>
public sealed class UiPortalStormIndicator : UiButton
{
    /// <summary>The UI class.</summary>
    public const uint RetailClassId = 0x10000005;

    /// <summary>The indicator's element id in layout 0x21000015.</summary>
    public const uint RetailInstanceId = 0x100000F1;

    /// <summary>A lit indicator goes out this long after its last level above 0: the double at 0x007C17B0 that <c>ListenToGlobalMessage</c> (11.6096 0x004E6F90) compares with, read from the exe.</summary>
    public const double TimeoutSeconds = 120.0;

    private double _warningTime;
    private bool _listening;

    /// <summary>The indicator of <paramref name="init"/>.</summary>
    public UiPortalStormIndicator(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>True while a storm level above 0 lit it, within <see cref="TimeoutSeconds"/>.</summary>
    public bool Lit { get; private set; }

    /// <summary>
    /// <c>Update</c> (11.6096 0x004E6EE0): an extent not above 0 ghosts the indicator and stops the clock; above 0 lights it, starts the clock now and listens for the frame.
    /// </summary>
    public void Update(float extent)
    {
        if (extent <= 0f)
        {
            Lit = false;
            _warningTime = 0;
            SetState(UiStateIds.Ghosted);
            Listen(false);
            return;
        }

        Lit = true;
        _warningTime = Manager.Now;
        SetState(UiStateIds.Normal);
        Listen(true);
    }

    /// <inheritdoc/>
    protected internal override void ListenToGlobalMessage(uint messageId, int data)
    {
        if (messageId == UiGlobalMessageIds.Frame && Manager.Now - _warningTime >= TimeoutSeconds)
        {
            Update(0f);
        }

        base.ListenToGlobalMessage(messageId, data);
    }

    /// <inheritdoc/>
    protected internal override void OnDeleting()
    {
        Listen(false);
        base.OnDeleting();
    }

    private void Listen(bool on)
    {
        if (on == _listening)
        {
            return;
        }

        _listening = on;
        if (on)
        {
            Manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        }
        else
        {
            Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        }
    }
}
