using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>What a chat window's element hands its controller: the input actions of the maps it registered (<c>ChatInterface::OnAction</c>) and its descendants' actions (<c>OnChildAction</c>).</summary>
public interface IChatWindowHandler
{
    /// <summary><c>ChatInterface::OnAction</c> (11.6096 0x004F62F0): an action of a map the window registered; true when taken.</summary>
    bool OnAction(in UiInputAction action);

    /// <summary><c>ChatInterface::OnChildAction</c> (11.6096 0x004F61F0): a descendant's action (the entry's text keys), before the descendant edits; true when taken.</summary>
    bool OnChildAction(UiElement child, in UiInputAction action);
}

/// <summary>
/// The element of retail's chat window classes 0x10000040 (<c>gmFloatyChatUI</c>) and 0x10000050 (<c>gmFloatyMainChatUI</c>), both <c>ChatInterface</c>s: a plain element whose input actions go to its
/// <see cref="Handler"/> (the <see cref="GameChatWindow"/> over it) first (docs/retail-ui.md section 21.2.1).
/// </summary>
public sealed class UiChatWindowElement : UiElement
{
    /// <summary>The floating chat class.</summary>
    public const uint FloatyChatClass = 0x10000040;

    /// <summary>The main chat class.</summary>
    public const uint MainChatClass = 0x10000050;

    /// <summary>The element of a chat window.</summary>
    public UiChatWindowElement(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The window's controller, or null.</summary>
    public IChatWindowHandler? Handler { get; set; }

    /// <inheritdoc/>
    protected internal override bool OnAction(in UiInputAction action) => (Handler?.OnAction(action) ?? false) || base.OnAction(action);

    /// <inheritdoc/>
    protected internal override bool OnChildAction(UiElement child, in UiInputAction action) => (Handler?.OnChildAction(child, action) ?? false) || base.OnChildAction(child, action);
}
