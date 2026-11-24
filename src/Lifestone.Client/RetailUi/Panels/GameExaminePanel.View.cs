using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The creature window's 3D view (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"): BasicCreatureExamineUI's viewport 0x10000148 (m_pPaperDoll, taken by its constructor, 11.6096 0x004AD0B0) shows a
// copy of the examined object that BasicCreatureExamineUI::Init (0x004ABD40) makes at each answer; ExamineCreatureView is the copy, the host's binder draws it.
public sealed partial class GameExaminePanel
{
    /// <summary>The creature window's viewport (<c>BasicCreatureExamineUI::m_pPaperDoll</c>, class 0xD in the creature field).</summary>
    public const uint ViewportId = 0x10000148;

    private UiElement? _viewport;
    private IDisposable? _viewAttachment;
    private bool _viewLooked;
    private bool _viewWanted;

    /// <summary>The creature view, or null when the host cannot draw one (no view data or view host: the viewport shows what is behind the UI, a named TODO).</summary>
    public ExamineCreatureView? View { get; private set; }

    /// <summary>How many times the view's copy was made.</summary>
    public int ViewBuilds { get; private set; }

    /// <summary>The ids of the elements over the viewport that were given a surface of their own so they draw over the picture.</summary>
    public IReadOnlyList<uint> ViewOverlays { get; private set; } = [];

    /// <summary>
    /// Hands the view to the host (as the paperdoll's figure, <see cref="GamePaperDoll"/>), once, at the first creature answer. The elements drawn after the viewport whose boxes overlap it are given their own surfaces (the stat list; the information list and the
    /// allegiance text already own one in the dat), so the rows draw over the picture as retail's draw order does.
    /// </summary>
    private void AttachViewport()
    {
        if (_viewLooked)
        {
            return;
        }

        _viewLooked = true;
        _viewport = _window.GetChildRecursive(ViewportId);
        var log = _context.Manager.Services.Log;
        if (_viewport is null)
        {
            _context.Manager.LogOnce("examine:viewport", LogSeverity.Error, $"gmExaminationUI: the creature window lacks its viewport 0x{ViewportId:X8}; no 3D creature is drawn (TODO(m4-examine-creature-view))");
            return;
        }

        if (_context.CharGen is not { View3D: { } data, ViewHost: { } host })
        {
            log.Warn("retailui", "placeholder: TODO(m4-examine-creature-view): the host cannot draw the examine window's creature view (no view data or view host); the viewport 0x10000148 shows what is behind the UI");
            return;
        }

        var view = new ExamineCreatureView(data, log);
        _viewAttachment = host.AttachFigure(ViewportId, view);
        if (_viewAttachment is null)
        {
            log.Warn("retailui", "placeholder: TODO(m4-examine-creature-view): the host cannot draw the examine window's creature view; the viewport 0x10000148 shows what is behind the UI");
            return;
        }

        View = view;
        ViewOverlays = OwnOverlaps(_viewport);
        if (ViewOverlays.Count > 0)
        {
            log.Info("retailui", "examine view: own surfaces for " + string.Join(", ", ViewOverlays.Select(static id => "0x" + id.ToString("X8", CultureInfo.InvariantCulture))));
        }
    }

    /// <summary>
    /// The viewport's siblings drawn after it (a lower z: children draw high z to low) whose boxes overlap it and own no surface yet: each is given one that erases the pieces it repaints (property 0x51). The stat rows' backing
    /// is translucent (alpha 175 in a whole paint, <c>ExaminePollTests</c>), and a surface that does not erase blends each repaint over the last (<c>UIRegion::DrawHere</c>, 11.6096 0x006A08B0). The information list and the
    /// allegiance text own surfaces that erase in the dat.
    /// </summary>
    private static List<uint> OwnOverlaps(UiElement viewport)
    {
        var changed = new List<uint>(1);
        if (viewport.Parent is not { } parent)
        {
            return changed;
        }

        var box = viewport.ScreenBox;
        foreach (var sibling in parent.Children)
        {
            if (ReferenceEquals(sibling, viewport) || sibling.ZLevel >= viewport.ZLevel || sibling.OwnsSurface)
            {
                continue;
            }

            var other = sibling.ScreenBox;
            if (other.X0 <= box.X1 && box.X0 <= other.X1 && other.Y0 <= box.Y1 && box.Y0 <= other.Y1) // UiBox edges are inclusive
            {
                sibling.SetShouldOwnObject(true);
                sibling.SetShouldEraseBackground(true);
                changed.Add(sibling.ElementId);
            }
        }

        return changed;
    }

    /// <summary>
    /// <c>BasicCreatureExamineUI::Init</c> at an answer the creature window takes: the copy is made from the object the client holds. Retail makes it at every answer; Lifestone only when the object, its Setup or its appearance changed,
    /// unless <c>--retail-examine-view-rebuild</c> (<see cref="UiRetailGlitches.ExamineViewRebuild"/>). An object the client does not hold leaves the view empty, as retail's.
    /// </summary>
    private void BuildView()
    {
        if (_viewWanted)
        {
            AttachViewport();
        }

        if (View is not { } view || _viewport is null)
        {
            return;
        }

        if (!_context.Session.State.Objects.TryGet(ShownGuid, out var obj))
        {
            view.Clear();
            return;
        }

        var retail = (_context.Manager.Services.RetailGlitches & UiRetailGlitches.ExamineViewRebuild) != 0;
        var fields = obj.FigureFields();
        if (!retail && !view.NeedsRebuild(obj.Guid, fields))
        {
            return;
        }

        var size = _viewport.Box;
        if (size.Width <= 0 || size.Height <= 0)
        {
            _context.Manager.LogOnce("examine:viewport-size", LogSeverity.Warning, $"examine view: the viewport 0x{ViewportId:X8} has no size; the camera sits at the creature's centre");
        }

        view.Build(obj, _context.Manager.Now, size.Width, size.Height);
        ViewBuilds++;
    }

    private void AdvanceView(double now) => View?.Advance(now);

    /// <summary>The window closed: the copy goes (<c>CreatureMode::RemoveAllObjects</c>).</summary>
    private void ClearView() => View?.Clear();

    private void DetachView()
    {
        _viewAttachment?.Dispose();
        _viewAttachment = null;
        View = null;
    }
}
