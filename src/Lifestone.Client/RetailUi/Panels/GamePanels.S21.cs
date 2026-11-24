using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// Retail-gap slice S21 (support-pages): the link status page (8), the abuse report page (1), the urgent assistance page (14), the portal storm indicator and the admin window
// (docs/retail-ui.md section 23.23). This file is the slice's seam: fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterS21Classes(UiClassRegistry registry)
    {
        // gmAbuseUI::Register (11.6096 0x004BCCE0), gmLinkStatusUI::Register (0x004AB200) and gmUrgentAssistanceUI::Register (0x004A7CA0): UIElement_Field windows the controllers drive.
        registry.Register(SupportPageRules.AbuseClassId, static (in UiElementInit init) => new UiField(init));
        registry.Register(GameLinkStatusPage.ClassId, static (in UiElementInit init) => new UiField(init));
        registry.Register(SupportPageRules.AssistanceClassId, static (in UiElementInit init) => new UiField(init));

        // gmAdminQualitiesUI::Register (0x004CD910): a plain field with no behaviour; nothing in 11.6096 opens its layout 0x21000058, so retail never shows it.
        registry.Register(AdminQualitiesClassId, static (in UiElementInit init) => new UiField(init));

        // gmUIElement_PortalStormIndicator::Register (0x004E6F70).
        registry.Register(UiPortalStormIndicator.RetailClassId, static (in UiElementInit init) => new UiPortalStormIndicator(init));
    }

    // One Queue call per controller; each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueS21()
    {
        Queue(static p => GameLinkStatusPage.Create(p)); // owns the shell's PortalStormNotices
        Queue(static p => GameAbusePage.Create(p));

        // gmUrgentAssistanceUI::ListenToElementMessage (11.6096 0x004A7CC0) sends the request as a ChatChannel on the Help channel; the page counts it sent unless the Action API
        // refuses it at once (ACE answers only with a server line, StandInWorld.HelpChannelAnswer).
        Queue(static p =>
        {
            var actions = p.Context.Session.Actions;
            return GameUrgentAssistancePage.Create(p, text =>
                actions.ChatChannel(SupportPageRules.HelpChannel, text, ActionSource.Ui).Outcome?.Kind is not (ActionOutcomeKind.Refused or ActionOutcomeKind.NotImplemented));
        });
    }

    /// <summary><c>gmAdminQualitiesUI</c>'s UI class.</summary>
    internal const uint AdminQualitiesClassId = 0x1000003F;
}
