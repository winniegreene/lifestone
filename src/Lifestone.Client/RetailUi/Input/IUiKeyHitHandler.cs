using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Input;

/// <summary>
/// Something that takes every key and button event before any input map is searched (retail's key-hit handler, <c>CInputManager::RegisterInputHandler</c> 11.6096 0x00432140 with mode 32,
/// called by <c>CInputManager::CallKeyHitHandler</c> 0x00430EA0 from <c>CInputManager_WIN32::FireInputEvent</c> 0x00689890). The keyboard configuration window's row is one while it
/// waits for the key to bind (docs/retail-ui.md section 21.8.2).
/// </summary>
public interface IUiKeyHitHandler
{
    /// <summary>
    /// One event: the control, the meta keys held (those of its press for a release) and the activation (1 Down, 2 Up, with the double-click bits; 0x80 for an axis such as the wheel).
    /// True eats the event (no input map hears it); false lets it go on to the input maps.
    /// </summary>
    bool KeyHit(RetailControl control, uint metaMode, uint activation);
}
