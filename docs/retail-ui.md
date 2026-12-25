# Retail UI (M2, retail UI track)

Lifestone draws the retail user interface the way the retail client did: the layouts of `client_local_English.dat`
become element trees, the elements paint into software surfaces with retail's blitter, and the host shows the
surfaces' dirty tiles. Everything here is engine-agnostic C# with no I/O beyond `DatSet`; the Godot side (G2) only
uploads tiles and forwards input.

| Layer | Where | Steps | Doc |
|---|---|---|---|
| Desc model, inheritance, anchoring, master properties, fonts, strings, cursors, CharGen data | `src/Lifestone.Data/Ui/`, `src/Lifestone.Data/CharGen/` | R1-R9, R18a (UI-a) | [retail-ui-data.md](retail-ui-data.md) |
| Element runtime, compositor, text | `src/Lifestone.Client/RetailUi/{Core,Rendering,Text}/` | R10-R12 (UI-b, checkpoint C-ui) | this document |
| Widgets, input, dialogs, flow, architecture tests | `src/Lifestone.Client/RetailUi/{Widgets,Input,Dialogs,Flow}/` | R13-R16 (UI-b) | this document (§8-§12) |
| The Godot layer: tile presentation, input feed, cursor, viewport host, worker-decoded images, options, engine checks | `src/Lifestone.Game/scripts/RetailUi/`, `src/Lifestone.Client/RetailUi/RetailUiOptions.cs` | W2-pre(b), G2 U2 | this document (§17) |

The plan of record is [m2-plan.md](milestones/m2-plan.md) (§3.3 "retail UI (core)", contract §4.11); the
specification is [m2-log-in.md](milestones/m2-log-in.md) §5. Nothing here is ported: every algorithm is re-expressed
from the retail decompile and cited by function name with its 11.4186 address and, where known, its 11.6096 address
(§16); the sources are in [third-party/retail-ui.md](third-party/retail-ui.md) and, for character creation, [third-party/retail-ui-chargen.md](third-party/retail-ui-chargen.md). Tests are in `tests/Lifestone.Client.Tests/RetailUi/`; those that need the user's dats skip without them.

## 1. Seams

The runtime reaches everything outside it through narrow interfaces, so it runs the same under tests (fakes) and in
the game (the host's adapters).

| Seam | What it gives the runtime | Implemented now by | To be implemented by |
|---|---|---|---|
| `IUiDescSource` | UILAYOUT enums, layouts, `InqFullDesc` | `UiDescSource.From(UiLayouts)` | (done) |
| `IUiImageSource` | UI images as RGBA8 (`Ready`, `Pending`, `Missing`) | `DatUiImageSource` (synchronous); in the game `GodotUiImageSource` (worker decode over it, §17) | (done) |
| `IUiFontSource`, `IUiFont` | fonts by DID and FONT enum, glyph descs (R5's lookup: glyph 0 inside a font's range, '?' outside it), atlases | `UiFontsSource` over R5's `UiFonts` (one `UiFontAdapter` per font) | (done) |
| `IUiStringSource` | table strings for `UiStringRef`, with variables (`UiStringVariables`) and the language's number format | `UiStringsSource` over R6's `UiStrings` | (done) |
| `IUiSoundSink` | sounds of media entries | `NullUiSoundSink`; in the game `UiSoundAdapter` over the portal `ISoundSink` (the audio service's `RetailSoundPlayer`) | (done) |
| `IUiClipboard` | copy, cut, paste (D39) | test fake; in the game `DisplayServerClipboard` | (done) |
| `IUiRandom` | media dice | `UiSeededRandom` | (done) |
| `ILogSink` | loud TODOs and errors (category `retailui`) | the client's log sinks | (done) |
| `IUiDirtySink` | dirty rectangles of a surface | `UiCompositor` | (done) |
| `IUiTileSink` | changed 128-pixel tiles, root placement | test sinks; in the game `RetailUiTiles` (§17) | (done) |
| `IUiViewportHost` | where each viewport's hole is, and whether it shows | test recorder; in the game `RetailViewportHost` (§17) | the sources: G1 (tunnel), G3 (CharGen), G4 (SmartBox) register through `RetailUiLayer.RegisterViewportSource` |
| `IWorldPointerSink` | presses and releases the UI does not take (and their releases on a focus loss), mouse look, whether a text field has the keyboard | test recorder; in the game `WorldPointerRelay` (§17) | G5's player controller sets its `Target` |
| `IInputActionSink` | the actions of an input map a component registers | elements, `GmUiFlow`, test recorders | G5 (movement map 4), the screens |
| `IUiScreen` | a UI mode's screen (made, shown its error, updated, shown, hidden, disposed) | test recorder | G2-G4's screens |
| `IUiNoticeSink` | text notices by type (`DisplayStringInfo`) | `UiNoticeRouter`, `GameSpewBox`, `GameChatWindow` (§21.2) | (done) |
| `IEventBus` (state contract) | the session's character errors for `GmUiFlow.Attach` | the session | (done) |

`UiServices` carries the seams into `UiElementManager`, and `RetailGlitches` (`UiRetailGlitches`), the retail glitches
the host restores (none by default; §14). The runtime holds no static state, takes time from its caller
(`Update(now)`), and runs on one thread. Besides the input itself, the host reports the window's focus
(`UiInputRouter.SetClientActive`, §10).

**Coordinates.** Every place the host passes in or gets back is in logical window pixels: window pixels divided by the
UI scale, with the forced display's `DisplayOrigin` included. That covers the mouse (`UiInputRouter.MouseMove`,
`MousePosition`, `UiElementMessage.WindowPoint`, `IWorldPointerSink`), `UiElement.ScreenBox`, `UiRootFrame.ScreenBox`
and `IUiViewportHost.Bind`. With the centred 800×600 display of the login screens and CharGen in a 1920×1080 window,
the display starts at (560, 240) in them (`UiLifecycleTests`).

## 2. Element runtime (R10)

### 2.1 Elements and the manager

`UiElement` is retail's `UIRegion` (a box, z level, visibility, image, children) and `UIElement` (desc, states,
properties, media machine) in one class; every class derives from it. `UiElementManager` is `UIElementManager` with the
root bookkeeping of `UIMainFramework`:

- **Creating.** `CreateRootElement(layoutEnum, elementId)` resolves a UILAYOUT enum and creates a mode root
  (`UIMainFramework::CreateAndAddRootElement`). Each element is created as
  `UIElementManager::CreateElementRecursiveFromPartialDesc` does: resolve the desc, create the class, create and attach
  each child of the full desc the same way, then initialize. A desc that does not resolve, an enum that does not
  resolve, or a missing layout or element creates nothing and logs an error, as retail creates nothing.
- **The root element** (`UIElementManager::CreateHollowElement`, element id 8) is a Field the size of the display with
  all four edges following it; mode roots are its children.
- **Surfaces.** An element with a non-zero object mode (property `ElementObjectMode`; no value counts as mode 3) owns a
  surface; the mode roots do. Elements without one draw into their nearest ancestor's.
- **Ticking.** Only what waits on time registers for ticks (a blocked media machine, a blinking caret); `Update(now)`
  ticks them and allocates nothing.
- **Messages, activation and focus** are §8; the input router (`Input`), the cursor (`Cursor`) and the dialogs
  (`Dialogs`) hang off the manager. Deleting an element (`DeleteElement`) runs each element's `OnDeleting` first, as
  retail's destructors do (a menu deletes its popup root, `UIElement_Menu::~UIElement_Menu`; a viewport unbinds), then
  forgets it everywhere: its ticks, listeners, input maps, the mouse state, the cursor (which falls back to the next
  one), the focus and the active window. A deleted element says so (`IsDeleted`); deleting it again does nothing.

### 2.2 Classes

`UiClassRegistry.RetailClassNames` pins the 105 classes retail registers (`UIElementManager::Init`,
`UIElement::RegisterElementClass`, `gmUIHelper::RegisterElements`); the retail layouts use 100 of them
(`UiClassRegistryDatTests`). `UiClassRegistry.CreateDefault()` implements all 21 engine classes (§9, §11): the widgets,
the Browser's loud stub and the seven dialogs. The 84 game classes (0x10000001 and up) are the screen tracks' to
register on the same registry; until then each gets a plain element as a stand-in (`IsStandIn`), drawn with its retail
art, with one loud TODO per class. A class retail does not register is not created and logs an error.

## 3. Order: children, z levels and hit tests

Read from `UIRegion::AddChild`, `UIRegion::DrawChildren`, `MouseHitTester<MouseOverCriteria>::Recurse` and
`UIElementManager::DrawDirtyRegions` before any code was written:

- **Child order.** A child list is kept in descending z level, then ascending read order (`UIRegion::AddChild` with
  `UIElement::CompareZLevel`). `DrawChildren` paints the list from first to last, so **a lower z level is in front**.
- **Hit tests** start at the manager's root. A hidden element hides its subtree; otherwise its children are tried
  from last to first (front to back), each only where the point is over its box and hit-test mask
  (`SurfaceWindow::PointTestOverlay`), and the first that answers wins; when none does, the element answers itself if
  it is mouse-visible or blocks clicks. An element that is not mouse-visible lets the point through.
- **Bring to front** (`UIRegion::BringToFront`) moves an element to the front of its z group only.
- **Initialization** (`UIElement::Initialize`): the media machine starts on the desc's media, the element enters its
  default state, then every property of the desc is applied. Where an element's desc and its default state both set a
  property with different values, the desc's value is what retail shows; the data has 27 such shared properties and 3
  that differ (§13).

## 4. States and properties

- **`SetState`** (`UIElement::SetState`) compares the old effective properties (desc + old state + instance) with the
  new (desc + new state + instance): a dropped property is reset, a changed or new one applied. The state's media
  restart the media machine only when the new state has media. A state with pass-to-children is set on the children
  first. An unknown state id means state 0.
- **`SetProperty` and `InqProperty`** keep per-instance values above the desc and the state, as retail does.
- **Resets.** Retail resets a property by calling its handler with no value, and each handler then reads whatever its
  local held: a fixed value for some, an uninitialised stack slot for others. Lifestone resets to the class's
  constructor value:

| Property | Reset to |
|---|---|
| `ElementHide` | shown |
| `ElementBlocksClicks`, `ElementTooltipsOn`, `ElementDragable`, `ElementActivatable`, `ElementActivateOnShow`, `ElementContextMenu`, `ElementShouldEraseBackground` | false |
| `ElementAlphaBlendMod` | 1 (opaque) |
| `ElementClampGameViewEdgeToObject` | 0 |
| `ElementObjectMode` | mode 3 (owns a surface), as retail treats a missing value |
| `ElementDrawAfterChildren` | set, whatever the value (retail's handler; every retail value is true, §13) |
| `ElementImageTileOffset`, `ElementInputMapId`, `ElementVisibilityToggleInputAction` | unchanged (retail ignores a reset) |
| Text properties | the `UIElement_Text` constructor's values: horizontal justification 2, vertical 4, no margins, a black outline, at most 0xFFFF characters, flags off; no text for a cleared entry |

## 5. Media, images and the compositor (R11)

### 5.1 Media machine

`UiMediaMachine` re-expresses `MediaMachine::Reset`, `MediaMachine::Update` and the `Update_*` handlers. Images, alpha
masks, cursors, sounds and jumps act at once and move on; a pause, an animation or a fade holds the machine until it
ends; a message waits until the element is initialized; a state change rolls its dice every frame until it happens. An
animation's frame is `(int)((n − 1) × t + 0.5)` with `t` the clamped fraction of its duration; a fade sets the opacity
of the surface its element draws into. Movies (two entries in the data, both the intro's: §18) are skipped with a loud TODO.

### 5.2 Images

`DatUiImageSource` decodes each RenderSurface once through `TextureLoader` (high-res first) and answers again without
allocating, since the compositor and the hit test ask on every repaint. The layouts reference 624
image DIDs: 325 A8R8G8B8, 292 R8G8B8, 6 JPEG and DID 0, which clears the image; the 30 animation frames are R8G8B8 (§13).
Retail's `SurfaceWindow::LegacyBlit` path for 16-bit, paletted and DXT images is therefore not re-expressed; such an
image is blitted as the nearest supported format with a loud TODO.

The six JPEG images (the login screens' backgrounds among them) go through `UiJpegDecoder`, Lifestone's own baseline
decoder written from ITU-T T.81 (sequential Huffman, 8-bit, one or three components, sampling up to 2×2, restart
intervals, the Adobe transform flag, an integer inverse DCT, JFIF YCbCr conversion in fixed point). It refuses
progressive, lossless, arithmetic and multi-scan files with a loud TODO; none of the retail UI images is one. Retail
decoded these files with its own decoder, so a pixel can differ by the rounding of the inverse DCT; a host keeps
`DatUiImageSource`'s default decoder so what it shows is what the tests check.

An image that does not load is drawn as retail's default graphic (`Graphic::SetToDefaultGraphic`): 32×32, filled
(76, 76, 102, 255), with the right three columns and bottom three rows in a colour retail keeps in a global the
decompile does not show; Lifestone uses opaque magenta, a visible placeholder.

### 5.3 Blitting

`SoftwareUiPainter` is the only `IUiPainter`; `UiBlitter` is retail's software blitter (`SoftwareBlitAndColor` and its
loops) as a machine with SSE runs it:

- **Opacity modifier** `m = (int)(opacity × 255.0)`; 0 draws nothing; a source alpha `a` counts as `(m + 1) × a / 256`
  unless `m` is 255.
- **Blit mode 0, SrcCopy**: the source replaces the destination.
- **Blit mode 1, ThreeChannelAlpha**: `d − (d·k >> 8) + (s·k >> 8)` per colour channel with `k` the source alpha plus
  one; the destination keeps its alpha.
- **Blit mode 2, FourChannelAlpha** (the SSE variants): a copy over a transparent destination or at `k` = 256, the
  three-channel formula over an opaque one, otherwise `A' = k − k·(da + 1)/256 + da + 1`, colour
  `d − (d − s)·k / A'` in single precision rounded to nearest even, alpha `A' − 1`.
- **Colouring** through an A8 mask (text): the colour with the mask as alpha, the colour's own alpha as the modifier.

The mode comes from the image media's draw mode as `UIRegion::SetImageByDID` maps it (`UiBlitModes.FromDrawMode`).
**Tiling** is `Graphic::Draw`: an image is never stretched; it repeats from the region's top-left corner shifted by the
tiling offset, and each dirty piece draws only the tiles it touches.

### 5.4 Compositing

`UiCompositor` keeps one RGBA8 surface per element that owns one (retail's `UIObject`):

- **Dirty rectangles** arrive from the elements (`UIRegion::AddDirtyRect`, clipped up the parent chain) and are kept
  disjoint per surface as `UIObject::AddDirtyRect` keeps them, cutting overlaps with `Box2D::Subtract` (left, right,
  top, bottom pieces).
- **Painting** re-expresses `UIElementManager::DrawRegionWithObject`, `UIRegion::DrawHere` and
  `UIRegion::DrawChildren`: per visible region, its dirty pieces and their bounding window; erase when asked (0x51);
  children first when it draws after them (0x53); itself; then the children without a surface of their own.
- **Time slicing.** `Composite(deadline)` paints whole surfaces round-robin until the deadline (at least one per call),
  so a surface is never presented half-painted; a surface whose images are still pending waits. A paint that meets a
  pending image the pre-check could not see (one a `Draw` override resolves, or one that went pending since) sets
  `SoftwareUiPainter.HadPendingImage`; its area stays dirty, none of it is handed over, and a later call paints it again.
- **Tiles.** `CopyDirtyTiles(sink)` hands the host each finished surface's placement (`UiRootFrame`: order, screen box,
  visibility, alpha) and the 128-pixel tiles that changed (`UiTileGrid`), then any removed surface.
- `Attach(manager)` follows a manager's surfaces (created, deleted, reordered). Steady-state compositing, an idle UI
  and a blinking caret allocate nothing (`UiAllocationTests`).

### 5.5 Frames for review

`RetailFramesTests` composites the data-check, disconnected and character-management screens at 800×600 and
1920×1080, with the production fonts and strings (`UiFontsSource`, `UiStringsSource`), and checks they are complete
and deterministic. With `LIFESTONE_UI_FRAMES` set (a folder, or `1` for `cache/ui-frames` in the main checkout) it
writes them as PNG files for review; they are derived from the dats and are never committed. They are stand-in frames
until the screens land (no screen logic fills or ghosts anything yet).

## 6. Layout, display and scale

- **Anchoring** (`UiRuntimeLayout.UpdateForParentSizeChange`, `UIElement::UpdateForParentSizeChange`) re-anchors
  children from their desc boxes with `UiAnchor` whenever a parent's size changes; a root anchors from its layout's
  design size to the display.
- **Scale** (`UiScalePolicy.Choose`): the largest integer `s` with at least 800×600 UI pixels left,
  `s = max(1, min(W / 800, H / 600))`, drawn nearest-neighbour by the host; an explicit override (the host's
  `--ui-scale`) is honoured as given, and `--ui-scale=1` restores retail's pixel-for-pixel UI. A window below 800×600
  gets scale 1 with a placeholder warning. A screen that reports its own scale of 2 or more (Godot's
  `DisplayServer.ScreenGetScale`: a Retina Mac's 2; Windows reports none) caps `s` at it (m6-plan.md D147), so the UI
  is the size the system draws every other window at: a full-screen 2940×1846 Retina window gets 2 (1470×923 UI
  pixels) where the 800×600 rule alone gives 3 (980×615).
- **Forced display** (`ForceDisplayResolution`, `Device::ForceDisplayResolution`): retail switched the screen to
  800×600 for the login screens. Lifestone keeps the window and centres an 800×600 display in it (`DisplayOrigin`), so
  those screens stay pixel-exact at any window size.

## 7. Text (R12)

- **Fonts** (`IUiFont`, `UiFontsSource` over R5's `UiFonts`): metrics, glyph descs and the foreground and background
  (outline) atlases, each decoded once as an A8 image. The lookup is R5's ([retail-ui-data.md](retail-ui-data.md) §5):
  `Font::GenerateCharacterMap` maps the font's whole character range, so `Font::ContainsChar` is the range test and
  `Font::GetCharDesc` gives glyph 0 (a space in most fonts) for a character inside the range the font lacks and '?'
  only outside it. `Glyph::SetFont` keeps the font for any character in its range and takes the FONT enum 22, else 20,
  font (both Gulim 18, 0x40000018, from U+0000) for one outside it: in the default font 0x40000002 (U+0020-U+FFFC) a
  control character draws in Gulim and '一' as a space (`RealFontTests`). Advances are `Font::GetCharWidthA`'s byte
  sum. The horizontal offsets are signed (§13).
- **Line breaking** (`GlyphLayout`, `GlyphList::Recalculate` with `LinebreakUtils`): breaks after spaces and at
  East Asian characters subject to the no-begin and no-end classes, hard breaks at new lines, width limits, the
  maximum length (trimming from the top when asked), and the caret and selection queries of `GlyphList::Find*`.
- **Rasterizing** (`TextRasterizer`, `SurfaceWindow::DrawCharacter` and `CreateCharRectPair`): an A8 atlas tinted with
  the text colour; the outline from the background atlas in the outline colour, or from eight one-pixel offsets when
  the font has none; selection inverts the colour bits; the caret is a one-pixel line in the font colour, blinking
  every 0.53 s (Windows' default caret time; a host may pass the user's).
- **`UiTextElement`** (`UIElement_Text`): justification, margins, colour and font runs, fit-to-text, truncation, and
  editing: caret moves by character, word, line and text, selection with Shift, delete forward and back, select all,
  copy, cut and paste through `IUiClipboard`, the Name and Number input filters, and the maximum length (D39, no IME).
  Text tags are parsed as retail's `InqGlyphs` does (`UiTextTag`; §21.2.1): they draw nothing, their glyphs carry the tag, and a click raises `UiElementManager.TextTagClicked`; a font change re-sets the text as `UIElement_Text::DoFontReset` does.

## 8. Element messages, activation and focus

Read from `UIElement::BroadcastElementMessage`, `ListenToElementMessage`, `ForwardElementMessage`,
`UIElementManager::BroadcastElementMessage` and `UIElement::DefElementMessageHandler`:

- **Delivery.** A message about an element (`UiElementMessage`: the element, the id, two parameters, and for mouse
  messages the window and element points) goes first to the element itself (`ListenToElementMessage`), then to its
  listeners, each once per message, then up to its parent, and at the top to the manager's listeners for that element
  id and message (`RegisterForElementMessage`). A listener that answers `Consumed` stops it. A message sent while one
  is being delivered waits in a queue, as retail's broadcast does. The "heard" marks of listeners that are not
  elements last one delivery, so nothing keeps a deleted listener alive. `UiElementManager.ElementMessage` taps every
  message for hosts and tests.
- **Global messages** go to their listeners in registration order; a listener may broadcast a global message itself
  (a frame listener's callback starting an action), and the outer broadcast still reaches every one of its listeners.
- **Ids** are `UiMessageIds` (button click 1, hot click 2, list selection 4, menu selection 7, scroll requests
  0x0D-0x10, visibility 0x18, click 0x19, double click 0x1A, mouse 0x1B-0x20, activation 0x29 and 0x2A, focus 0x2F,
  keys 0x41 and 0x42, and the rest); the global messages are action start 1, action end 2 and frame 3
  (`UiGlobalMessageIds`).
- **Mouse visibility.** Registering for a mouse message (0x19, 0x1C, 0x1D, 0x40) makes an element mouse-visible, as
  retail; registering for double clicks (0x1A) makes it want them. Retail keeps that in element flag bit 23, whose
  setter is not in the decompile read (`SetWantsDoubleClicks`, a named TODO).
- **Activation** (`UIElement::Activate`, `Deactivate`, `UIElementManager::ActivationAlert`, `ActivateNext`): a press
  activates the window root under it; the active window registers its input maps at 0 and 2000, sends 0x29 and gives
  the focus to its pending focus element; a window that hides passes the activation on. Activate-on-show (0x34) and
  focus-on-show (0x35) act when an element shows.
- **Focus** (`UIElementManager::SetFocusElement`): the old element hears 0x2F with 0 and drops its maps; the new one
  hears 0x2F with 1 and registers its maps at 3000. `TakeFocus` only marks the pending focus while the window is
  inactive. An element that changes parent (`UIElement::SetParent`; a list row that `RemoveItem` takes out) first gives
  up its window's focus when the focus is it or below it: out of the tree it has no window, so its own
  `RelinquishFocus` could not clear it later. A press gives the focus up only when nothing captures or hears it
  (`UIElementManager::MouseDownEvent`, 11.6096 0x0045DC40); the world element captures a world press and leaves the focus
  alone (`UIElement_SmartBoxWrapper::MouseDown` 0x004E6390), so a button clicked before a world click keeps the focus,
  and the next Escape gives it up before it ends a target mode.
- **Visibility-toggle actions** show, hide or toggle an element when their action starts unclaimed.

## 9. Widgets (R13)

| Class | Id | Lifestone | What it does |
|---|---|---|---|
| Button | 1 | `UiButton` (a Text) | states from its properties and the mouse (Normal 1, rollover 2, pressed 3, Highlight 6-8, Ghosted 13); click 1 on a release over it; toggle (0x0B); hot repeat (0x0F, 0x10, 0x11); its input action (0x12) fired on click |
| Dragbar | 2 | `UiDragbar` | moves its parent window with the mouse, Shift snapping to 10, kept inside the parent |
| Field | 3 | `UiField` | the plain container; drag-rollover states for dropped items (drag and drop is not built in M2) |
| ListBox | 5 | `UiListBox` (a Scrollable) | rows from templates (0x64) in a grid on the paper, click and drag selection, item states |
| Menu | 6 | `UiMenu` (a Button) | a popup root with a list box; choosing a row closes it and shows the row in the selection display |
| Meter | 7 | `UiMeter` | a level from 0 to 1 as a frame of an array or a clipped or moved fill child; smooth movement to a goal |
| Panel | 8 | `UiPanel` | tabbed pages: the open page shows and its tab is Open (12), the others Closed (11) |
| Resizebar | 9 | `UiResizeBar` | resizes its parent from the border its properties name |
| Scrollbar | 0x0B | `UiScrollbar` (a Button) | widget, buttons and page areas; line, page and position requests; drag and wheel |
| Text | 0x0C | `UiTextElement` (a Scrollable) | §7; scrolls by lines and pages through its scroll bar |
| Viewport | 0x0D | `UiViewport` | reports its hole to `IUiViewportHost`; presses over it go to the world |
| Browser | 0x0E | `UiBrowser` | a loud stub: its frame only (Lifestone opens no web pages) |
| ColorPicker | 0x10 | `UiColorPicker` | picks the colour under the mouse from its image and outlines the choice |
| GroupBox | 0x11 | `UiGroupBox` | radio buttons: the selected one is Highlight |

Details that matter on screen:

- **Scrollable** (`UIElement_Scrollable`, no class id of its own) keeps the scroll offset and the paper's size, sizes
  its scroll bars (the widget is the visible share; a bar is disabled when the paper fits) and turns their requests and
  the wheel into scrolling.
- **Buttons are mouse-visible unless ghosted**, the rule of `UIElement_ListBox::GetShouldBeMouseVisible`, which list
  boxes and colour pickers share (a named TODO for the button's own slot). Drag and resize bars are mouse-visible.
- **Ghosting at creation.** `UIElement::Initialize` enters the default state through the button's own `SetState`,
  which clears the ghosting for any state but 13 before the desc's properties apply. The 23 buttons the layouts ghost
  all default to Normal, so retail creates them unghosted and the screens ghost what they need (§13).
- **The scroll bar's track.** The increment button sits at the start, the decrement button at the end; the widget
  moves over the track less its own size, at `start + (int)(active × position)`; a proportional widget is
  `(int)(track × share + 0.5)` pixels, at least property 0x89.
- **List boxes** select twice on a press on the list itself (its own MouseDown message, then its MouseDown; the second
  is a reselect, 0x43), as retail.
- **Menus** open their popup at the menu's last row (retail's inclusive bottom): one pixel of overlap. The popup is a
  root of its own, so the menu deletes it when it is deleted (`UIElement_Menu::~UIElement_Menu`); a menu dialog or a
  screen leaves no popup surface behind. A menu counts as closed before its popup hides, so the popup's deactivation
  does not close it twice.
- **Meters** clip their fill child to the level (`ClipChild`, from `UIElement_Meter::DrawChildren`), which the
  compositor applies to that child alone.

## 10. Input (R14)

The host feeds `UiInputRouter` (`manager.Input`) keys as DIK scan codes (`GodotKeyCodes.ToDik` maps Godot physical
key codes, as plain ints), typed characters, and the mouse in logical window pixels; each call answers whether the UI
took the input.

- **Bindings** (`RetailKeyBindings.Load`): the engine key map (KEYMAP enum 1, 0x14000002: the UI's mouse map 3, the
  text maps 7 and 8, the dialog keys of map 9, the wheel map 0xA) merged with the game map (0x14000000: movement map 4,
  chat, panels), and the action map's toggle types. Right Shift counts as left Shift. The merge is retail's
  (`RetailMasterInputMap`, `CMasterInputMap::Merge` 0x00690640): the game map first, then the engine map, a binding refused when
  its control conflicts with one of another conflicting input map, so Alt+1 to Alt+4 stay on the floating chat windows of map
  0x10000009 and leave quickslots 10 to 13. With the retail UI the live map also holds the user's key map file and the
  keyboard window's edits (section 21.8.2).
- **Maps and priorities** (`CInputManager::RegisterInputMap`; higher first, a new map before older ones of the same
  priority):

| Who | Maps | Priority |
|---|---|---|
| The element manager | 13 | 4000 |
| The UI flow (`GmUiFlow`) | 14 | 4000 |
| The focused element: the map its property 0x4E names (its ancestors' one lower each); an editable text also 7, 8 and the keyboard stop 1 ten below; a scrollable also 0xA | its own | 3000 |
| The active window | its own | 2000 (and 0) |
| The player (`PlayerInput`, retail's command interpreter and `CameraManager`): movement, emotes, camera | 4, 0x10000006, 5 | 1000 |
| The player while Toggle Alternate Camera Mode is held (`CameraManager::OnAction`) | 6 | 2000 |
| The world keys (`GameWorldKeys`, retail's `CPlayerSystem` and `ClientUISystem`; section 10.1) | 0x10000007, 0x10000008, 0x10000009 | 1000 |
| The combat keys (`CombatMapKeys`, `ClientCombatSystem::RegisterInputMaps`) | 0x10000002, and 0x10000003 to 0x10000005 by mode | 1000 |
| The log-off key (`EndSessionKey`): Shift+Escape, also an action handler since the world keys own the map | 0x10000009 | 0 |
| The element manager's mouse | 3 | 0 |

Retail's registrants of the same maps: the command interpreter 4 and 0x10000006, `CPlayerSystem` 0x10000007 and 0x10000008
(`CPlayerSystem::RegisterInputMaps`, 11.6096 0x0055EAA0), `CameraManager` 5 (0x004571B0) and 6 at 2000 while held
(0x00456060), `ClientUISystem` 0x10000009 and the shortcuts' 0x1000000C (`OnBeginCharacterSession` 0x00565380) and
0x1000000B at 2000 in a target mode, `gmMainChatUI` 0x1000000D at 3010 and 0x1000000A, and the client the window's map
0x10 at -1. The chat maps and the shortcut map are their slices' (S06, S09).

- **Precedence** (`CInputManager_WIN32::FireInputEvent`, `CInputManager::SendActionToListeners`): a key is looked up in
  every map from the highest priority down until the keyboard stop map 1 (for a key) or the stop map 2 (for anything);
  the best binding wins (the higher activation, then more meta keys); its action goes to the map's registrant, then,
  when that declines, to the handlers: the element manager (the focused element, else the active window, hears 0x41;
  unclaimed, global message 1 and the visibility-toggle actions), then the host's. So a modal dialog eats the clicks
  behind it, the capture keeps the mouse, a focused text field keeps the keyboard (movement stops until it loses the
  focus), a dialog's map 9 takes Return and Escape before the game's maps, and a key nothing binds stays the host's.
- **Toggle types** (`CInputManager::FireActionEvent`): momentary actions end on release, toggles flip on each press,
  impulses fire once, auto-repeat actions repeat after 0.5 s every 1/30 s (Windows' defaults; the host may pass the
  user's). Moving forward or backward ends autorun (`TurnOffRunLock`); stop is an impulse in the retail maps, so it
  does not.
- **Mouse.** Map 3 turns the buttons into mouse actions (7-9, double clicks 0xA-0xC, the wheel 5 and 6); the element
  under the mouse (`SwitchMouseOver`) takes the capture on a press and keeps it until the last button that made it is
  up. A press on no element or on a viewport goes to `IWorldPointerSink`, and so does its release, after the maps end
  the button's action. Tooltips open after the mouse rests 0.25 s (property 0x50 overrides), 32 pixels below and right
  of it, and close after 10 s or when the mouse leaves.
- **Text mode** (`CInputManager::SetTextMode`): a focused editable text receives the typed characters; the character
  of the key that focused it is swallowed; `IWorldPointerSink.TextEntryActive` follows.
- **Focus** (`CInputManager_WIN32::Activate`, `ReleasePressedKeys`): neither Windows nor Godot sends the releases a
  window misses while it has no focus, so the host calls `SetClientActive(false)` on Godot's
  `NOTIFICATION_APPLICATION_FOCUS_OUT` and `SetClientActive(true)` on `NOTIFICATION_APPLICATION_FOCUS_IN`. A loss lets go
  of every pressed control: its meta keys leave the meta mode (Shift is up for the text fields too), the action it
  started ends (momentary, auto-repeating and continuous ones; a toggle such as autorun stays), a button the world took
  is released to the world, and a button held on an element is let go as if the mouse had left the window, so it does
  not click. The next press of each control starts afresh. Then `ClientActiveChanged` reports the change
  (`CInputManager::CallFocusSwitchHandler`); G5's player controller clears its keyboard movement on false, as retail's
  release tells the command interpreter (most likely `CommandInterpreter::LoseKeyboardFocus`). Mouse look sends nothing
  while the window has no focus.
- **The cursor** (`UiCursorController`, `UIElementManager::CheckCursor`): the capture's cursor, else the entered
  element's, else the default pointer; the host shows `CursorDid` whenever `Version` changes. When the element whose
  cursor shows is deleted (an OK button under the mouse), the cursor is checked again at once.

### 10.1 The world keys (retail-gap slice S04)

`GameWorldKeys` (built by `GamePanels.S04.cs`; it ends with the shell) answers what retail's `CPlayerSystem::OnAction`
(11.6096 0x00562600) and `ClientUISystem::OnAction` (0x00565930) answer. Its rules are pure classes,
`KeyboardSelectionRules` and `WorldEscapeRules`; the place, give and drop keys go through the stack wiring's placement
(`GameWorldKeys.Placement`, section 23.10). Every key's decision is logged (category `keys`).

- **Keyboard selection** (`CPlayerSystem::SelectNext` 0x00560710). The reference is the selection, else the previous
  selection, when it stands in a cell. Previous picks the farthest candidate nearer than the reference, next the
  nearest beyond it. Closest, or no reference, picks the nearest (previous) or the farthest (next). A previous or next
  that changes nothing wraps to the far or the near end. The distance is the 2D distance plus 1.2 times the height
  difference, ties go to the larger id, and a candidate lies within the radar radius in 2D (75 m outdoors, 25 m
  indoors). Items have no wielder, and either no radar behaviour or the portal, lifestone or bindstone bit. The compass
  takes what the radar shows; in melee or missile mode only attackable objects that are neither fellows nor vendors.
  Monsters are attackable, shown on the radar, and neither vendors nor fellows. Players are players shown on the radar.
  Corpses are those the player has not opened. Never the player, an object hidden from the UI, a cloaked one, or one
  outside a cell. Attackable is `ClientCombatSystem::ObjectIsAttackable` (0x0056B340). The default keys (gmDefault):
  Backspace, Minus and Equals (compass), Backslash and the brackets (items), Apostrophe, L and Semicolon (monsters),
  Slash, Comma and Period (players), N and M (fellows), Home (the last attacker: the player's CurrentAttacker, sent as
  0x02D9, strictly inside the radar radius) and P (the previous selection). Select Self and the corpse keys are unbound.
- **The previous selection** (`ACCWeenieObject::SetSelectedObject` 0x0058D110): `ObjectSelection.Previous` is the old
  id on every change, 0 included, and a clear keeps the cleared id. A new character session forgets it.
- **The range watch** (`CPlayerSystem::RecvNotice_SetSelectedItem` 0x00561490, `OnObjectRangeExit` 0x005615E0): a
  selection the player does not hold, and that neither the open container, the open vendor nor the trade partner owns
  (`ACCWeenieObject::IsOwnedByObject` 0x0058DCE0: the object itself, in it, wielded by it or in a pack it holds;
  `GameWorldKeys.IsOwnedByObject`), is tested once a second against
  the range of the moment it was selected (75 m outdoors, 25 m indoors). Beyond it in 2D and not on screen (the
  selection projector), it is deselected; beyond it but on screen, the watch starts again with the range of that
  moment. The distance is between the centres: the watch is registered with useRadii and ignoreZDelta both set, and
  `ACCWeenieObject::ObjectsInRange` (11.6096 0x0058CFD0) takes the flat `Position::xy_distance` branch, which reads no
  radii. The
  partner is `ClientTradeSystem::m_iidTradePartner`, 0 while no trade is open; an item on his side of the trade counts
  as his.
- **Escape** (`WorldEscapeRules`). A charging jump finishes; else a focused element lets the focus go; else, standing
  still with no automatic attack under way, a target mode ends, else the selection clears (telling the AutoTarget
  triggers first that the player let it go, `GameWorldKeys.SelectionWillinglyLost`, so the clear does not auto-target), else the Options page
  shows on its Gameplay tab, or closes when that tab is the one shown (`DoVisibilityToggleAction(0x1000001B)`: its
  element is the Gameplay tab, `gmGameplayOptionsUI` 0x10000212; Lifestone goes through `GamePanelHost`, which answers
  the pages' toggles). Otherwise the player stops (`StopCompletely`, which also prints "AutoRun OFF" when autorunning,
  and the router forgets its autorun toggle, so the next Q starts autorun again as retail's every-press toggle does),
  "Action interrupted" shows when it was moving, the automatic attack is aborted (`AbortAutomaticAttack` 0x0056BBD0),
  and the key goes on to the handlers; a target mode stays on. "Automatic attack under way" is retail's
  `RepeatAttackInProgress` (0x0056B5A0): the AutoRepeatAttack option, and an attack or the combat window's own bar in
  use (Lifestone reads the attack's pending server response for retail's `attackInProgress`). So with the option on and
  the bar up, a standing Escape stops and aborts but keeps the selection; that is retail's code, not a glitch. While
  the autopilot has the controls (D145) the stop is swallowed with the lock's notice. Lifestone's About panel, when
  open, closes before the chain runs. The router ends a target mode on Escape itself only when no map binds Escape (a
  rig without the shell).
- **Use, examine, place, give, drop.** R uses the selection (with none, the Use target mode starts). E closes the
  examine window when it is open, else examines the selection (with none, the examine mode). The use goes through
  `ItemHolder::UseObject` (0x005898B0), the shell's item use (`UiElementManager.ItemUse`, section 23.16); a test may
  replace it through `GameWorldKeys.UseItem`, and a shell with no item use sends a plain Use (`TODO(s04-no-item-use)`).
  F, the unbound Place in Main Pack (0x1000011C), Give and Drop are `CPlayerSystem::OnAction`'s cases, and each goes
  through the one placement owner (`GameStackWiring.PlaceInBackpack`, `GiveTo` and `PlaceIn3D`; the rules are
  `GamePlaceRules`, section 23.10), so the keys carry the selection's split, merge into a stack of its kind, show the
  pending cell, wait for the request before (retail's busy gate) and refuse a traded item, as a drag does. F is
  `CPlayerSystem::PlaceInBackpack` (0x0055E5E0) for the selection: the pack the inventory page has open, or the main pack
  for 0x1000011C or with MainPackPreferred on. Give (case 0x10000040) is `ItemHolder::AttemptPlaceIn3D(selection,
  previous, 0)` (0x00589430) for a previous object that is a creature ("You must select a creature or a character to give
  that to." otherwise), and the previous object is selected afterwards, whatever the attempt did; a vendor takes the
  sale and a trading partner the trade, as the world drop's branches do. Drop (case 0x10000041) is
  `AttemptPlaceIn3D(selection, 0, 1)` for an item the player holds ("You must pick that up first" otherwise; nothing
  selected, nothing happens). Their lines go to the chat as the drops' do, the names as `GetObjectName` gives them
  (`RetailObjectName`, section 23.5: a stack's plural, the material in front). With no stack wiring attached (a rig
  without the shell) the three keys do nothing and log `TODO(s04-placement-unattached)`. The split key T calls the
  toolbar's stack split
  (`GameWorldKeys.BeginStackSplit`, `GameStackSplit.BeginTyping`, section 21.7); with none attached it logs
  `TODO(s04-split-await-s10)`.
- **Option toggles** (map 0x10000008, no default binding): the keys hand each action to the option table's resolver
  (`GameWorldKeys.OptionToggles`, the options' effects controller's `OptionToggleKeys`, section 21.8), which flips the
  option `PlayerOptionTable.ByToggleAction` names, off-page UseMouseTurning included. "Your cloak is visible." calls no
  setter in retail and is not taken, so the key goes on to the handlers.
- **Emotes** (map 0x10000006, `ACCmdInterp::OnAction` 0x0058C1A0): the press sends the command `EmoteKeyTable` gives
  the action, the 91 pairs of `ACCmdInterp::InitializeEmoteInputActionHash` (0x0058C340). U, I, O, J and K are bound
  (Cry, Laugh, Cheer, Wave, Point State). The autopilot's lock swallows them.
- **The movement notices** go to the spew box as text type 26, where retail's go (`SetAutoRun` 0x006B5790,
  `CommenceJump` 0x0056BCD0, `DoJump` 0x0056BE50, `MovePlayer` 0x006B4E80); `MovementNoticeText` holds their literals.
  Without a shell the HUD line stays, labelled as a placeholder.
- **The first-person key turn** (`CameraSet::Rotate` 0x00458430): in the head, Rotate Left asks the player's heading
  plus 8 degrees and Right minus 8, wrapped to 0-360, of `CommandInterpreter::TurnToHeading` (0x006B54B0). A held key
  asks again every frame, so the body turns at its own rate. The mouse look in the head does the same without mouse
  turning; with mouse turning it holds the turn commands. A player the server is walking is taken back first, as a
  movement key takes it.
- **The mouse wheel over the world.** Retail's does nothing: only the scroll map 0xA a focused list registers binds the
  wheel (`CInputManager_WIN32::GenerateMouseWheelEvent` 0x0068A5A0), and the world view answers no wheel
  (`UIElement_SmartBoxWrapper::MouseDown` 0x004E6390). So by default the wheel does nothing there and the camera
  zooms by its keys. `--wheel-zoom on`, an addition to retail, zooms the camera 10 percent a notch (the developer view
  without the retail UI keeps that zoom).
- **Lifestone's substitutes.** Numpad * saves `ScreenShot%05d.jpg` (the first free of 0 to 99999) in the user data
  folder that holds the window layouts, retail's preferences folder (`Device::SaveScreenshot` 0x0043A780), and prints
  "Screenshot saved to file '<name>'". F1 opens and closes the About panel (M2 D41) in place of retail's external
  KeyStone help (`KeyStone::OpenHelp` 0x00557C50). Ctrl+Alt+F1, KeyStone's plugin manager, does nothing, as retail's
  does without the KeyStone plug-in. Each is noted once in the log.
  Show/Hide Compass (unbound) shows or hides the radar window.
- **Named TODOs.** `TODO(s04-no-fellow-members)` (a shell whose fellow keys were given no fellowship members),
  `TODO(s04-placement-unattached)`, `TODO(s04-gameplay-options-toggle)` (logged when the shell has no Options page with
  its Gameplay tab), `TODO(s04-in-view)` (no selection projector), `TODO(s04-notice-text-0xNN)` (a movement notice
  with no known literal). Closed with the placement's fold: `s04-auto-merge-await-s10`, `s04-pending-in-player`,
  `s04-busy-merge-trade`, `s04-sell-await-s11`, `s04-trade-await-s14`, `s04-range-trade-await-s14` and
  `s04-pack-capacity-unknown` (the player's capacity is read as retail reads it: an absent field holds none, section 23.10); `s04-name-material` left with
  the keys' own lines, which the placement's names (`GamePlaceRules.NameOf`) replace.

## 11. Dialogs, flow and notices (R15)

**Dialogs** (`DialogFactory`, `manager.Dialogs`) are roots of the dialog layout (UILAYOUT 2, 0x2100003C):

| Type | Element | Class | Buttons | Response |
|---|---|---|---|---|
| 1 Confirmation | 0x15 | `UiConfirmationDialog` (0x13) | yes 0x17, no 0x19 | 0x92, a bool |
| 2 Wait | 0x31 | `UiWaitDialog` (0x19) | none; it closes when its key action (0x9E) starts unclaimed | none |
| 3 Message | 0x24 | `UiMessageDialog` (0x17) | OK 0x26 | none |
| 4 Text input | 0x28 | `UiTextInputDialog` (0x18) | Done 0x2A | 0x98, the text; none opens: retail never asks for one (no 11.4186 caller sets property 0x8E to 4) and the end-of-retail layout has no element 0x28 |
| 5 Confirmation text input | 0x2C | `UiConfirmationTextInputDialog` (0x15) | Done 0x2E, Cancel 0x2F | 0x9C, the text |
| 6 Menu | 0x1B | `UiMenuDialog` (0x16) | menu 0x1D, OK 0x1E | 0xA4, the index; no 11.4186 caller asks for one either (the layout has the element) |
| 7 Confirmation menu | 0x1F | `UiConfirmationMenuDialog` (0x14) | menu 0x21, OK 0x22, Cancel 0x23 | 0xAB, the index |

A dialog shows its text (0xC5) in element 0x3E of its popup 0x3D, which grows to fit and is centred; a modal one (0xAC)
blocks the clicks behind it; a duration (0xC6) counts down in the text's variable `time` and cancels the dialog when it
runs out. Queue 1 shows dialogs at once; every other queue (2 by default) shows one at a time in order, the pending
display 0x33 saying whether more wait; a topmost dialog (0x8D) displaces the open one. `MakeCallbackDialog` hears the
response; `DialogOpened` and `DialogClosed` report every dialog. A close callback may open the next dialog (a
"Deleting..." after a confirmation): in the same queue it becomes the queue's dialog and the waiting ones wait behind
it; a dialog a callback opens during `Reset` survives the reset. A dialog that is not created (an unknown type, text
input on the end-of-retail layout, an element that does not resolve) opens nothing, loudly, and holds no queue, as
retail tests the queue's dialog pointer (`MakeDialog`, `CreateDialog_`, `IsDialogOpen`): it never shows, waits,
closes or answers, and in its turn the dialog waiting behind it opens. The countdown renders the text again only when
the whole seconds change (retail renders it every frame; nothing on screen differs). `RetailQueueing` restores retail's
queue glitches (§14). `NotInM2.Show` answers a feature M2 does not build with a modal message dialog whose Lifestone
literal says so, logged as a placeholder. `NotInM3.Show` is its sibling for M3's unbuilt features (the panel pages with no controller and the combat and examine buttons, §23.1); M2's features (the chat focus, the options page's unbuilt buttons, the login screens) keep "Not in Lifestone M2".

**Flow.** `UiFlow` is retail's `UIFlow`: modes registered with a screen factory, and a queued mode (with its error)
starting at the next frame (`UseNewMode`): the old screen is hidden and disposed, every dialog closes (each callback
hears its data and `DialogClosed` reports it: retail's mode screens are `UIMainFramework`s, whose destructor calls
`DialogFactory::Reset`), and the new screen is made, shown its error when that is a valid string, and shown. A dialog a
close callback opens during that reset shows over the new screen. The first mode, with no old screen, closes nothing;
disposing the flow closes the dialogs after its last screen. `GmUiFlow` is `gmUIFlow::gmUIFlow`: the eight modes in retail's order (data patch
0x10000003, intro 0x10000001, character management 0x1000000A, game 0x10000008, epilogue 0x10000009, disconnected
0x10000002, CharGen 0x1000000B, credits 0x10000005), the data patch queued first, the default pointer (UICURSOR enum 1
at hot spot (0, 0)) and input map 14 at 4000. Two notices change the mode by themselves:

| Character error (F659) | Mode | String (`ID_CHAR_ERROR_...` in table 0x23000002) |
|---|---|---|
| 1, 3, 4, 8, 9, 10, 14, 21, 24 | disconnected | `LOGON`, `ACCOUNT_LOGON`, `SERVER_CRASH` (4 and 8), `ACCOUNT_INVALID`, `ACCOUNT_DOESNT_EXIST`, `ENTER_GAME_PLAYER_ACCOUNT_MISSING`, `LOGON_SERVER_FULL`, `SUBSCRIPTION_EXPIRED` |
| 5, 6, 11-13, 15-20, 23 | character management | `LOGOFF`, `DELETE`, then `ENTER_GAME_` with `GENERIC`, `STRESS_ACCOUNT`, `CHARACTER_IN_WORLD`, `CHARACTER_NOT_OWNED`, `CHARACTER_IN_WORLD_SERVER`, `OLD_CHARACTER`, `CORRUPT_CHARACTER`, `START_SERVER_DOWN`, `COULDNT_PLACE_CHARACTER`, `CHARACTER_LOCKED` |
| any other | unchanged | none |

A lost connection (`RecvNoticeServerDied`) queues the disconnected screen with `ID_NetErr_ConnectionLost` unless that
screen shows or is queued. `GmUiFlow.Attach(IEventBus)` hears the session's `CharacterErrorReceived`; the host reports a
lost connection, because the contract reports it in network terms.

**Who makes which type.** Every function of the 11.4186 decompile that sets property 0x8E makes type 1, 2, 3, 5 or 7 (44 sites: 21 set 1, 4 set 2, 8 set 3, 2 set 5, 1 sets 7, and 8 set a value through a local or `SetEnum`, all 1 or 3). Nothing makes type 4 (`TextInputDialog`, registered by `TextInputDialog::Register` 11.6096 0x004752A0, `SetData` 0x004752B0, `ListenToElementMessage` 0x00475400, `CancelDialog` 0x00475540) or type 6: the text-input dialog is dead at the end of retail, and the layout agrees. Retail's amounts are the stack slider and the vendor's quantity, and its typed names live in their own windows (the examine window's inscription, the allegiance name), not in a dialog.

**Notices.** `UiNoticeRouter` is the `IUiNoticeSink` the portal presenter (W4) sends to: text type 26 goes to the spew
box (`gmSpewBoxUI::RecvNotice_DisplayFinalStringInfo` keeps that type only), every other type to the chat windows,
each a sink G4 registers. Before they exist a notice is logged as a placeholder and raised as `Unheard`, for the host's
labelled placeholder line (D32).

## 12. Architecture (R16)

`RetailUiArchitectureTests` checks every source under `src/Lifestone.Client/RetailUi/` (comments and literals
blanked) and the built assembly's member uses from `Lifestone.Client.RetailUi.*`: no Godot; no file, process or stream
I/O (`System.IO` only for `InvalidDataException`); no `Lifestone.Net` and no `System.Net`; of the session layer only
the state contract (`Lifestone.Client.Session.Contracts`: `IGameSessionView`, `IActionApi` and the events and records
they expose), never the session itself, its bootstrap, options or host, nor anything named for passwords, secrets or
credentials.

## 13. Census of the retail data

Where the runtime relies on the data as it is rather than on everything the format allows, `UiRuntimeCensusTests`
pins it (with `UiClassRegistryDatTests`, `UiRuntimeLayoutDatTests`, `WidgetCensusTests`, `RealKeyMapTests`,
`RetailDialogTests` and `UiFlowDatTests`):

| Fact | Used by |
|---|---|
| Every `ElementDrawAfterChildren` value (8) and every `ElementShouldEraseBackground` value (28) is true | the reset table (§4) |
| 624 image DIDs: 325 A8R8G8B8, 292 R8G8B8, 6 JPEG, DID 0; 30 animation frames, all R8G8B8 | no LegacyBlit (§5.2) |
| The six JPEG images, and that they decode at their sizes | `UiJpegDecoder` |
| 49 fonts, 37 with an outline atlas; every font's horizontal and vertical borders are equal, 0 without an outline atlas | `TextRasterizer` keeps retail's border slip |
| Of 153,749 glyphs, 8,738 have a negative before-offset and 7,048 a negative after-offset; no vertical offset is negative | signed glyph offsets |
| 27 properties set by both an element's desc and its default state, 3 with different values | `Initialize` order (§3) |
| 100 of the 105 registered classes are used | the class registry (§2.2) |
| The engine classes in the layouts: 766 Field, 447 Text, 369 Button, 71 Resizebar, 63 Scrollbar, 35 ListBox, 30 Dragbar, 25 Meter, 24 Panel, 13 Menu, 7 Viewport, 2 GroupBox, one of each of the six dialogs; no Browser and no ColorPicker | the widgets (§9) |
| No element has both scroll bars | `UiScrollable` keeps the other axis (§14) |
| Of 445 buttons (menus and scroll bars included), 23 are ghosted by their desc, all with default state Normal | creation unghosts them, as retail (§9) |
| Every keyboard binding fires on down and up (activation 3); no binding names map 1, 2, 13 or 14; map 3 binds the three buttons to 7-9 (down and up) and 0xA-0xC (double click) | the router (§10), `TestKeyBindings` |
| The dialog layout 0x2100003C holds the elements of types 1-3 and 5-7 and no 0x28 (text input) | `DialogFactory` (§11) |
| The credits layout (enum 0x10000004): two text fields with a text element, a string table and a speed each (the alternate field its own table), two picture fields with the same picture array | `CreditsScreen` (§18.1), `CreditsScreenTests` |
| The log-off indicator 0x100000FA is in the floaty indicators window 0x10000611 and in `gmIndicatorsUI`'s window 0x100000F0 | `GameIndicators` (§21.8), `GameShellG6Tests` |
| STRINGTABLE enum 0x10000002 is table 0x23000002, which holds every string the flow shows but `ID_CHAR_ERROR_ENTER_GAME_OLD_CHARACTER` (code 17) | `GmUiFlow` (§11, §14) |

## 14. Decisions and deviations

- **Resets** go to constructor values, not to whatever a retail handler's local held (§4).
- **Signed glyph offsets.** The 11.4186 decompile reads the offsets as unsigned bytes in `DrawCharacter`, which would
  move thousands of glyphs 255 pixels; Lifestone reads them signed, as DatReaderWriter does.
- **Forced display** is centred in the window instead of changing the screen mode (§6).
- **Integer UI scale** by default; retail's scale 1 is an option (§6).
- **JPEG** images are decoded by Lifestone's own decoder (§5.2).
- **The default graphic's border** is magenta, a placeholder for an unread global (§5.2).
- **Text tags** are parsed (§21.2.1), and **movies** are skipped with a loud TODO.
- **Stand-in classes**: the game classes draw their retail art without their behaviour until the screen tracks
  register them (§2.2).
- **Glitch fixes, each with a switch** (the fidelity rule: the fix is the documented default, and the host restores
  retail through `UiServices.RetailGlitches`, a 64-bit flags enum with one bit for each glitch; the lead registers the
  command-line flag, §15):
  - **Dialog queues** (`UiRetailGlitches.DialogQueueing`, `DialogFactory.RetailQueueing`). Retail drops a dialog a
    topmost one displaced (when its turn comes nothing opens: `OpenNextDialog` pops an entry that still points at the
    deleted dialog, and `CreateDialog_` makes nothing for it), and closing a dialog that still waits removes it from a
    copy of the queue, so it opens later anyway. Lifestone reopens the displaced dialog from its data in its turn and
    removes a closed waiting dialog for good. When a queue's next dialog is not created, retail leaves the dialogs
    behind it waiting until another dialog opens and closes in that queue; Lifestone opens the next one at once.
  - **Held actions on a focus loss** (`UiRetailGlitches.FocusLossActions`, `UiInputRouter.RetailFocusLoss`). Retail's
    `ReleasePressedKeys` fires each held action's end with input map 0, which the action map does not have (its 25
    input maps with actions start at 3), so `FireActionEvent` takes it as an impulse and nothing ends: a held
    auto-repeating or continuous action keeps repeating, and every held action stays in progress, until its key is
    pressed and released again. Lifestone ends them with the map of their press.
  - **A8 hit-test masks** (`UiRetailGlitches.A8PointTest`, `UiImage.PointTestOverlay`). Retail reads a whole dword at
    the pixel's byte and masks off the format's alpha mask (`PixelFormatDesc::SetFormat`: 0xFF for A8), so the alpha
    of the next three pixels decides; Lifestone's A8 mask never tests true. No retail layout has an A8 mask: its three
    masks (alpha media of layout 0x21000040) are A8R8G8B8, which both tests treat alike.
  - **Character creation's heritage tabs** (`UiRetailGlitches.CharGenHeritageTabs`, `CharGenMainScreen`). Retail's handler shows the profession, skills
    and town tabs for ten heritage buttons and hides them for the two Olthoi ones, and lists no Lugian button, so the tabs stay hidden after an Olthoi
    until the page changes. Lifestone shows them by the character's heritage (§19).
  - **Character creation's summary heritage line** (`UiRetailGlitches.CharGenSummaryHeritage`): retail names only heritages 1 to 4; Lifestone names all (§20).
  - **Character creation's appearance camera** (`UiRetailGlitches.CharGenAppearanceCamera`): retail's `Update` snaps the camera to the face whatever the half and zoom state; Lifestone follows the zoom flag (§20).
  - **Character creation's empty name** (`UiRetailGlitches.CharGenEmptyName`): retail keeps the last non-empty name in the state when the field is emptied, so Finish creates under it; Lifestone clears it (§20).
  - **Character creation's held headgear** (`UiRetailGlitches.CharGenHeldHeadgear`): retail loses (or replaces with a stale one) the hat the face half holds when the page is left; Lifestone gives it back (§20).
  - **The credits pictures** (`UiRetailGlitches.CreditsPictures`, `--retail-credits-pictures`, value 0x80000000, 1 << 31): retail's `ScrollPictures` (11.6096 0x004E82A0) removes a picture that left the top by moving the last picture into its slot, so every fourth picture is placed on the one before it and hides it, and the ones that leave after the first are never deleted. Lifestone removes the first and keeps the order (§18.1).
- **One log off at a time, with no switch** (§21.8). Lifestone sends no second log off from the logout question's Yes after one was sent (retail's question close clears `m_endingSession`, so its Yes
  logs off twice), and checks the key again once a log off has timed out (retail's flag stays set, so its key stays dead). Neither has a retail switch: the first is a duplicate request on
  the wire with nothing on screen to restore, and the second exists only because of Lifestone's own log-off timeout (retail has no such timeout; its session ends with the connection).
- **Re-entrant dialogs.** A dialog a close callback opens in the same queue stays the queue's dialog, and the entry
  `OpenNextDialog` would have popped keeps waiting (retail's `CreateDialog_` refuses the second dialog and drops the
  popped entry).
- **Scrollables** keep the other axis where retail's scroll-bar handling resets it to 0; no retail element has both
  bars (§13), so nothing on screen differs.
- **The wheel** goes through map 0xA (a focused scrollable); one no map takes goes to the element under the mouse as
  mouse action 5 or 6, which scrollables turn into scrolling. Retail's route from the wheel to a scrollable without the
  focus is not in the decompile read, so this route is Lifestone's (a named TODO, logged the first time it runs).
- **Tooltips** are placed in display coordinates (the root element's), so they sit where retail put them inside a
  centred forced display (§6).
- **Viewports** report where their hole is (`IUiViewportHost`) instead of rendering a scene object of their own.
- **A press that went to the world** releases to the world after the input maps end the button's action, so a held
  action never sticks.
- **A focus loss** releases the world's buttons to it, lets go of a button held on an element as if the mouse had left
  the window (so the release cancels the press instead of clicking), drops a mouse capture no button holds any more,
  and pauses mouse look until the focus returns (§10). Retail's input manager knows nothing of the world's buttons, and
  its own release of a held mouse button ends nothing (§14, the glitch above).
- **Dialogs that are not created** are dropped rather than kept as an empty current entry: a callback given for one
  never hears, and closing its context does nothing. Retail keeps the empty entry, which counts in
  `IsDialogOpen(0)` and `IsDialogOpen(1)` and which `Reset` or `CloseDialog` would report with no dialog behind it.
- **The flow** takes the queued mode before the old screen goes, so a mode queued while it goes (by its `Dispose` or a
  dialog's close callback during the reset) stays queued for the next frame. Retail reads `_nextMode` again after
  deleting the old screen, so such a mode would become `_curMode` while the screen made is the one queued first; no
  retail flow queues a mode there.
- **The state contract.** `GmUiFlow` hears character errors through `IEventBus` (reached as `IGameSessionView.Events`)
  besides the R16 rule's `IGameSessionView` and `IActionApi`; the architecture test allows the whole contract namespace.
- **Code 17** (an old character) has no string in the retail table; retail shows its string-table error text there,
  and Lifestone shows what the string source gives (with `UiStringsSource`, nothing, logged). A friendlier fallback
  would be a glitch fix behind an option (`docs/milestones/m1-explore-dereth.md`, "Fidelity rules").
- **Character creation** (§19). Back and Next are never ghosted (retail's neither); the Lugian button shows the optional tabs after an Olthoi unless
  `--retail-ui-glitches` restores retail's glitch; Help shows a Lifestone placeholder message (retail's help is the Keystone browser plug-in, which is not game data; without it retail does nothing).
- **The login screens** (§18). The data check goes straight to character management (the intro is skipped, D38); the Credits button
  opens the credits (§18.1; D38's credits half is superseded, its movie half stands); the disconnected button reconnects and says "Reconnect" (D43; `--retail-disconnect`
  restores "Quit Game" and the exit); a character pending deletion shows in red with Restore and no countdown (D52).
- **Character management keeps its selection in the session** (`Characters.SelectedGuid`, local `SelectCharacter`) where retail keeps it
  in persistent UI data and in `CharGenState`'s slot; Lifestone's character creation takes the next free slot itself.
- **`RecvNotice_BeginEnterWorld` is `PlayerCreated`** (F746), the first event of entering the world; the contract has no earlier one.
- **The "connected" test of the data check** (retail reads a flag of its network object) is the session's data check having started, and
  its "characters received" flag (`UIFramework::GetPersistantData()+72`) is `Characters.Version > 0`.
- **A session that failed before the host started** is reported as a lost connection on the host's first frame (polled from state).
- **The effects pages' info box** (§23.3; D32). Retail's `gmEffectsUI::RebuildList` (11.6096 0x004B8F70) returns before `UpdateSelection` (0x004B8BB0) when the registry has nothing in effect at all, so when the last effect ends the info box keeps the ended spell's name and description and the selection stays on it. Lifestone clears the selection and the info box when the list empties; `--retail-effects-stale-info` (`UiRetailGlitches.EffectsStaleInfo`, value 256, also in `--retail-ui-glitches` / `UiRetailGlitches.All`) restores retail's. A character with no effects at all sees a blank box either way.
- **The paperdoll's slots view** (§23.5). Retail's `gmPaperDollUI::PostInit` (0x004A56D0) opens on the figure with the nine armour slots hidden. A host that serves no 3D figure (no `CharGenSetup.View3D` / `ViewHost`) opens the page on the slots view instead (`TODO(m3-paperdoll-figure)`); a served figure opens as retail does. A deviation with no flag: there is no retail behaviour to restore without a figure.
- **The credits** (§18.1), no visible difference: positions are in display coordinates (retail's screen is the forced display); the glyphs are laid out once, not every frame (the text never changes); the strings go in as one append; one leave per screen (retail would make a second wait dialog for a release in the same frame, which the mode change closes); a picture is made from the layout's 0x10000415 desc (the images' 400x300) where retail makes a bare Field and sizes it by its image.
- **Server pop-ups** (§21.11) show as a message box only, as retail's: the chat windows skip the line, which the session's chat log keeps.
- **The log off** (§21.8): none. In portal space the body is judged by the Contact it kept, as retail's player, which stays in the world.
- **The character options** (§21.8). AutoRepeatAttack's selection-change and failure cancels act only on the power bar driver's own runs, never under the automation's (§23.8). A selection cleared while the player is not present never auto-targets. Two glitch fixes with switches: whole-word language filtering (`UiRetailGlitches.LanguageFilterSubstrings`, value 1 << 57, `--retail-language-filter-substrings`), and text cleared when its option turns off (`UiRetailGlitches.OptionStaleText`, value 1 << 58, `--retail-option-stale-text`); both are in `--retail-ui-glitches`.
- **Inferred and held values** (§23): the ammunition slot's mask 0x800000 is inferred from a string address in the decompile; the list sort ties of the spellbook are broken by spell id; the effects list and the skills list sort ordinally (`strcmp`, `wcscmp`).
- **The barber window** (§23.22). The view's alternate Setup follows the hair (retail pins it at the open and on the option's click, so an Undead's preview keeps the old skeleton or zombie body); `--retail-barber-preview` (`UiRetailGlitches.BarberPreviewSetup`, value 65536, also in `--retail-ui-glitches`) restores retail's. The window is moved to just in front of the world viewport when it opens, as the layout puts it behind it (`TODO(barber-zorder)`). A lookup entry retail would crash on is skipped (no flag: a crash is not restored).

## 15. Loud TODOs

Each logs at runtime (category `retailui`) or is named in code as `TODO(retailui-runtime)`:

- A registered class without a runtime yet (the game classes): a plain element stands in (one warning per class).
- `gmUIFlow`'s callback for input map 14 is not in the decompile read: an action there is logged once and passed on
  (the retail maps bind nothing to map 14, §13).
- No default pointer given to `GmUiFlow`: the host's cursor shows (placeholder).
- Drag and drop of UI items (`UIElementManager::StartDragandDrop`) is not built: a dragable element is clicked, drop
  targets never see a dragged item (`UiInputRouter.DragElement` is null).
- Scroll-bar stop locations (`UIElement_Scrollbar::SetScrollbarStop`) are not built: such a bar scrolls freely.
- A scrollable class with no line size scrolls only by pages (`InqScrollDelta`).
- The Browser shows its frame only, and a page it asks for is not opened.
- No viewport host: a 3D view's hole stays empty (placeholder).
- To confirm in the 11.6096 vtables: the slot `UIElement::Initialize` calls for the default state (taken as
  `SetState`), the button's mouse-visibility rule, the drag and resize bars' mouse visibility, the slot `UIElement_Menu::Open`
  calls to show its popup, and the setter of element flag bit 23 (double clicks).
- `UIElement::MouseResizeElement`'s top and right borders (garbled in the 11.4186 decompile) follow the left and bottom
  ones; logged the first time a window is resized from one.
- The wheel's route to the element under the mouse (§14); logged the first time it runs.
- On a focus loss in mouse look, retail's `ReleasePressedKeys` fires a mouse event of its own whose effect is not
  known; Lifestone pauses mouse look until the focus returns, logged the first time it matters. Retail's release also
  calls a virtual of the command interpreter, most likely `CommandInterpreter::LoseKeyboardFocus`; the slot is to
  confirm in the 11.6096 vtable (G5 handles `ClientActiveChanged`).
- The command-line flag for `UiServices.RetailGlitches` (§14) is `--retail-ui-glitches` (§17), which restores every
  glitch at once; a single glitch is restored in code only.
- Retail's topmost displacement as the 11.4186 decompile reads it: `DialogFactory::MakeDialog` re-queues the open
  dialog's entry and calls `CreateDialog_`, whose current entry for the queue may still point at the removed dialog, in
  which case the topmost dialog itself would not open. `RetailQueueing` opens it and drops the displaced one; to confirm
  in 11.6096.
- Retail's A8 hit test (`UiRetailGlitches.A8PointTest`) reads past the last pixel of a row or of the image; what is there
  (row padding, the next allocation) is unknown, so it counts as 0. Its dword read of a 24-bit pixel (the next pixel's
  blue byte) and of an X8R8G8B8 pixel (the X byte) is not reproduced; no retail mask has those formats.
- A notice before the spew box or chat exists is a placeholder line (D32).
- The world keys' named TODOs (`TODO(s04-...)`: the fellow keys, the open side pack,
  the split, the merge, sale and trade branches of a give) are listed in section 10.1; KeyStone's help and plugin manager are plain notes there.
- Features M2 does not build answer with a "Not in Lifestone M2" dialog (`NotInM2`), logged as a placeholder.
- Movies in media are skipped.
- Images in 16-bit, paletted or DXT formats are blitted as the nearest supported format (LegacyBlit).
- The default graphic's border colour (a global to read from 11.6096).
- `TODO(retailui-tooltip-wrap)`: CharGen's Next tooltip ("Advance to next screen.") wraps every few letters
  in a narrow box (seen at 2560x1440, UI scale 2, while filming the M2 hero video); the tooltip's width rule is to
  check against the decompile. M3.
- JPEG processes other than baseline and extended sequential with Huffman coding, other sample sizes, component
  counts, sampling factors and multi-scan files.
- `SurfaceWindow::PointTestOverlay` and `NameInputFilter` have no row in the 11.6096 symbol table; their neighbours
  predict 0x00441840 and 0x004664E0, to confirm from the bytes.
- The sign extension of glyph offsets, to confirm in the 11.6096 machine code.
- No font source, a missing font, an unresolved string or no string source: the text shows nothing or keeps its font
  (placeholder).
- Text tags (`TextTagFactory::MakeTag`) are parsed in all four formats (§21.2.1).
- The constructors of the data check, the disconnected screen, character management and the epilogue are not in the 11.6096 symbol table
  (predicted 0x004EEF40, 0x004EA6A0, 0x004ED580 and 0x004EA790; TODO(retailui-data)).
- `UpdateButtons` sets the Delete button's state through a call whose argument the 11.4186 decompile lost; it is taken as Normal
  (TODO(retailui-runtime): confirm in the 11.6096 bytes). A row of the list gets one more virtual call with 1 and the wish for double
  clicks; the call is taken as `SetMouseVisible(true)`.
- `TODO(retailui-datapatch)`: the data check's queue place, download size and progress events are built but no session raises them
  (Lifestone does not patch).
- `TODO(retailui-reconnect)`: a host that cannot reconnect makes the disconnected button exit, loudly. The live session can (G6 W9: `SessionHost.Reconnect`), so only a run with no session host is left.
- The epilogue (layout enum 0x10000037) ends the application at once; the end-of-retail dats give it no movie (§18, "Movies").
- A window below 800×600 cuts the screens off (placeholder warning).
- Character creation: `TODO(retailui-chargen-pages)`, `-finish` and `-data` (§19); `-help` is closed (Help shows `RetailHelp`'s placeholder message, below).
- Help (action 0x7B): retail's Keystone help browser is not game data, so `RetailHelp` shows a Lifestone placeholder message, logged once as a placeholder (§19). The options Gameplay tab's In-Game Help Files button gives the same message (§21.8.2). In the world F1 opens Lifestone's About panel instead (M2 D41, §10.1).
- Closed: `s19-logoff-unplaced` (a body in portal space is judged by the Contact it kept, §21.8) and `s19-popup-outside-world` (the screen host shows the box, §21.11).
- `TODO(ui-sound-sink)` is closed for every run that has an audio service: the retail UI's sounds reach `RetailSoundPlayer` (UI bus) through `UiSoundAdapter`, in play mode, explore, `--retail-ui-only` and `--retail-ui-frames` (these two install the audio service themselves, `AudioService.Install`); a run with no audio service (the check suites) still drops a sound, counts it and logs the TODO once (M3 1.3 s2a).
- The counter is `RetailUiLayer.SoundStats` (`RetailUiSoundStats`): `Requested`, `Played` (handed to the sound player, whatever the master volume; the login check's `sounds_ui=`), `Dropped` (no player), `Silenced` (played, but the player started no voice) and `Muted` (played while Master is silent, D8).
- M3 2.2 (§23; each logs under category `retailui` or is named in code). Closed: `m3-spellbook-delete`, `m3-spellbook-filter-send`, `m3-spellbook-shortcut`, `m3-spell-removal` and `m3-component-buy-rate` (retail gap S09, section 23.6), `m3-inventory-sidepack-contents` in the model (M4 2.1 s1; the panel pages are 2.2's), `g4-quality-filter`, `g4-quality-filter-install`, `g4-enchantment-affects-skills`, `m3-stat-header`, `m3-portal-tables-install`, `g4-indicators-gameplay` (the effects, vitae and burden indicators, and the mini-game indicator, §23.24), and `m3-paperdoll-figure` for a host that serves the figure. Closed in §23.10: `m3-itemlist-empty-fill`, `m3-uiitem-extras`. Closed by retail-gap S15 (§23.2, §23.2.1, §21.8): `m3-attribute-heritage`, `m3-pk-status`, `m3-character-titles`, `m3-skill-tooltips`, `m3-skill-aug-bonus` (verified equal at augmentation levels 0 and 1), `g6-character-info-augmentations`, `g6-duration-format` (no fallback: a duration that does not render leaves the line out). Open, by page: the skill page `s15-standin-titles` (the stand-in's placeholder titles), `s15-titles-layout`, `s15-header-name-tables`, `m3-stat-tables`, `m3-skill-strings`, `m3-attributes-strings`, `m3-attributes-layout`, `m3-skills-tab-missing`; effects and vitae `m3-effects-spell-table`, `m3-effects-strings`, `m3-vitae-strings`, `m3-effects-page-missing`, `m3-vitae-page-missing`; items and inventory `m3-itemlist-use`, `m3-itemlist-examine`, `m3-itemlist-template`, `m3-selected-object`, `m3-quantity-source`, `m3-use-from-pack`, `m3-wield-slot-choice`, `m3-inventory-sidepack-contents`, `m3-inventory-page`, `m3-burden-capacity`, `m3-pickup`; the paperdoll `m3-paperdoll`, `m3-paperdoll-part-lighting`, `m3-aetheria`, `m3-paperdoll-clickmap`, `m3-paperdoll-tooltips`, `m3-paperdoll-checkbox-targets`, `m3-paperdoll-sharp`, `m3-paperdoll-scale`, `m3-paperdoll-figure-data`; the spell page `m3-spellbook-unknown-spell`, `m3-spellbook-page`, `m3-component-icon`, `m3-component-category`, `m3-component-zero-rows`, `m3-component-strings`, `m3-components-template`, `m3-components-page`; the stand-in `m3-standin-probe-spellbook` (the probe spellbook and enchantments, a placeholder). A page with no controller answers "Not in Lifestone M3" (`NotInM3`), logged as a placeholder.

- The fellowship and friends tabs (§23.18.2, §23.18.3). Open: `fellowship-talk-focus` (a shell with no main chat), `fellowship-xp-table`, `friends-update-type`, `standin-single-option`, `social-start-tell`, `social-layout`, `social-strings`. Closed: `g6-confirm-social` for type 4 (claimed by the fellowship tab; type 1 by the allegiance tab), `s08-talk-focus-s05` (the Fellows row follows the tab), `fellowship-global-messages` and `fellowship-lock-table` (retail does nothing with either, §23.18.2), `allegiance-rank-enchanted` (§23.18.1).
- The secure trade window (§23.21): `trade-window-missing` (the layout lacks the window or a part), `trade-total-string` (the totals string does not render: a labelled placeholder), `trade-range-no-body` (no body sizes: no range close), `trade-standin-moveto` and `trade-standin-trader` (stand-in placeholders), `trade-unknown-side` (an AddToTrade side ACE does not name). Closed: `m6-trade-window`, `trade-env-one-window` (the floaty shows one window at a time), `trade-drag-on-player` and S10's `s14-world-trade` (the world drop's pick and its trade hooks), `trade-split-stack` (the drag and the drop on the partner carry the toolbar's split), S01's `target-use-open-trade` (the item use's result 5); `m3-uiitem-extras` narrowed (the trade mark is built); `m4-env-panel-windows` narrowed (the trade window is built).
- Object names and their materials (§23.5, "Names"). Open: `material-name` (the UI's material lookup has no name for a type: a host without dats, a type the dat does not name, or one it names with an empty word; logged once per type, and the name shows without its material). Closed into it: `s04-name-material`, `s10-material-name`, `s18-radar-name-material`, `s23-material-name`, `book-name-material`, `paperdoll-material-names`, `paperdoll-material-map-enum` (the names are read through the master map only, as retail), `target-use-material-name`, `salvage-material-names`, `ui-gap-material-name` (the vendor's name line) and `examine-material-names` (the examine window's decorated description).
- The barber window (§23.22): `barber-player-motion-table` (an Empyrean's motion table at Apply is not swapped on the player), `barber-no-world` (a window with no world attached), `barber-player-unknown`, `barber-no-chargen`, `barber-no-view`, `barber-layout`, `barber-zorder`, `barber-body-style`, `barber-skin-miss`, `barber-hair-lookup-null`; the stand-in's `barber-standin-hook`, `barber-standin-description` and `barber-standin-empyrean`.
- The books page (§23.19): `book-range-cell0-origin` (a placeholder: a book with no position and no holder is measured from landblock 0x0000's corner, which stands in for the local origin retail's physics object keeps), `book-no-object`, `book-layout`, and the range check's radii (`m4-vendor-close-rule`).

- The character options (§21.8, §23.8). Added: `s23-world-tooltip-hover`, `s23-language-filter-hook`, `s23-taboo-table-missing`, `s23-taboo-table-layout` and `s23-standin-helm-objdesc` (`s23-place-fit-fallback` and `s10-auto-merge` were closed when the pick-up folded into `GamePlaceRules`). Kept: `m3-autotarget-attacker-flag`, `m3-attackable-rule`, `m4-ready-position`, `m4-attack-done-cancel`, and `g6-option-effects` for a row whose owner has not built its effect. Closed: `s23-cloak-toggle-action` (retail does not handle the action either), `s23-run-by-default-lease`, `m3-combat-mode-selection`, `g5-run-by-default`, `m3-combat-options`, `m4-autorepeat-option`, `m3-autotarget-attacker-id`, `m3-autotarget-selectnext` (the world keys' compass pick is wired) and `s23-option-deferred-save` (the 0x01A1 waits as retail's does).

## 16. Retail functions

Every function the runtime re-expresses or relies on, with its 11.4186 and 11.6096 addresses, checked against the
pinned 11.6096 symbol table of step L10 (`docs/research/retail-addresses-m2.md`); "predicted" marks an address
inferred from its neighbours and not yet confirmed from the bytes.

| Function | 11.4186 | 11.6096 | Lifestone |
|---|---|---|---|
| `UIMainFramework::CreateAndAddRootElement` | 0x006A0C00 | 0x006A1A20 | `UiElementManager.CreateRootElement` |
| `UIElementManager::Init` | 0x0045EE10 | 0x0045EEF0 | `UiClassRegistry` |
| `UIElement::RegisterElementClass` | 0x00460190 | 0x00460270 | `UiClassRegistry.Register` |
| `gmUIHelper::RegisterElements` | 0x0047A460 | 0x0047A860 | `UiClassRegistry.RetailClassNames` |
| `UIElementManager::CreateElement` | 0x0045CB70 | 0x0045CCF0 | `UiElementManager` |
| `UIElementManager::CreateElementRecursiveFromPartialDesc` | 0x0045BFB0 | 0x0045C090 | `UiElementManager` |
| `UIElementManager::CreateElementRecursiveFromFullDesc` | 0x0045B0C0 | 0x0045B1A0 | `UiElementManager` |
| `UIElementManager::CreateHollowElement` | 0x0045D0E0 | 0x0045D1C0 | `UiElementManager.RootElement` |
| `UIElementManager::CreateRootElement` | 0x0045D020 | 0x0045D100 | `UiElementManager.CreateRootElement` |
| `UIElementManager::CreateRootElementByDataID` | 0x0045E3D0 | 0x0045E4B0 | `UiElementManager.CreateRootElementByDataId` |
| `UIElementManager::CreateChildElement` | 0x0045D080, 0x0045D7D0 | 0x0045D160, 0x0045D8B0 | `UiElementManager.CreateChildElement` |
| `UIElementManager::SetFocusElement` | 0x0045B890 | 0x0045B970 | `UiElementManager.SetFocusElement` |
| `UIElementManager::DrawDirtyRegions` | 0x0045B820 | 0x0045B900 | `UiCompositor.Composite` |
| `UIElementManager::DrawRegionWithObject` | 0x0045AC70 | 0x0045AD80 | `UiCompositor` |
| `UIElementManager::UpdateMouseOver` | 0x0045C2B0 | 0x0045C390 | `UiHitTester` |
| `MouseHitTester<MouseOverCriteria>::Recurse` | 0x00459370 | 0x00459490 | `UiHitTester.HitTest` |
| `LayoutDesc::InqFullDesc` | 0x0069A520 | 0x0069B400 | `IUiDescSource.InqFullDesc` |
| `UIElement::UIElement` | 0x004647D0 | 0x00464900 | `UiElement` |
| `UIElement::Initialize` | 0x00462C90 | 0x00462D70 | `UiElement.Initialize` |
| `UIElement::PostInit` | 0x00463870 | 0x004639A0 | `UiElement.PostInit` |
| `UIElement::SetState` | 0x00464E70 | 0x00464FA0 | `UiElement.SetState` |
| `UIElement::SetProperty` | 0x00464B60 | 0x00464C90 | `UiElement.SetProperty` |
| `UIElement::InqProperty` | 0x004638D0 | 0x00463A00 | `UiElement.InqProperty` |
| `UIElement::OnSetAttribute` | 0x00462D80 | 0x00462E60 | `UiElement.OnSetAttribute` |
| `UIElement::SetParent` | 0x00462A50 | 0x00462B30 | `UiElement.SetParent` |
| `UIElement::GetChild`, `GetChildRecursive` | 0x00463A70, 0x00463AD0 | 0x00463BA0, 0x00463C00 | `UiElement.GetChild`, `GetChildRecursive` |
| `UIElement::CompareZLevel` | 0x0045FC60 | 0x0045FD40 | `UiElement.CompareZLevel` |
| `UIElement::MoveTo`, `ResizeTo` | 0x004633E0, 0x00463C30 | 0x004634C0, 0x00463D60 | `UiElement.MoveTo`, `ResizeTo` |
| `UIElement::UpdateForParentSizeChange` | 0x00462640 | 0x00462720 | `UiRuntimeLayout` |
| `UIElement::SetVisible`, `IsVisible` | 0x004622B0, 0x004602C0 | 0x00462390, 0x004603A0 | `UiElement.SetVisible`, `IsShown` |
| `UIElement::SetShouldOwnObject`, `SetIsRootElement` | 0x00461BD0, 0x00460100 | 0x00461CB0, 0x004601E0 | `UiElement` |
| `UIElement::SetMouseVisible`, `UpdateMouseVisibility`, `GetShouldBeMouseVisible` | 0x00461E30, 0x00460260, 0x004601B0 | 0x00461F10, 0x00460340, 0x00460290 | `UiElement` |
| `UIElement::SetCursor`, `UnSetCursor` | 0x0045FF50, 0x0045FF80 | 0x00460030, 0x00460060 | `UiElement` |
| `UIRegion::AddChild`, `RemoveChild`, `BringToFront` | 0x006A0760, 0x006A0330, 0x006A07F0 | 0x006A1580, 0x006A1150, 0x006A1610 | `UiElement` |
| `UIRegion::CompareZLevel` | 0x0069F000 | 0x0069FE80 | `UiElement.CompareZLevel` |
| `UIRegion::MoveTo`, `ResizeTo`, `SetVisible` | 0x0069F830, 0x0069F8C0, 0x0069FED0 | 0x006A06B0, 0x006A0740, 0x006A0D50 | `UiElement` |
| `UIRegion::SetImageByDID`, `ClearImage`, `SetBlitMode` | 0x0069F960, 0x0069F7E0, 0x0069F6F0 | 0x006A07E0, 0x006A0660, 0x006A0570 | `UiElement` |
| `UIRegion::SetAlphaBlendMod`, `SetTilingOffset`, `SetAlphaImageByDID` | 0x0069F5E0, 0x0069F730, 0x0069F030 | 0x006A0460, 0x006A05B0, 0x0069FEB0 | `UiElement` |
| `UIRegion::PointIsOverRegion` | 0x0069EE40 | 0x0069FCC0 | `UiElement.PointIsOverRegion` |
| `UIRegion::AddDirtyRect`, `MakeRootDirtyHere` | 0x0069F080, 0x0069F5B0 | 0x0069FF00, 0x006A0430 | `UiElement` |
| `UIRegion::DrawHere`, `DrawChildren`, `DrawSelf`, `EraseSelf` | 0x0069FA30, 0x0069FCA0, 0x0069F1A0, 0x0069F160 | 0x006A08B0, 0x006A0B20, 0x006A0020, 0x0069FFE0 | `UiCompositor`, `UiElement.Draw` |
| `UIObject::AddDirtyRect` | 0x00699670 | 0x0069A530 | `UiCompositor.AddDirtyRect` |
| `Box2D::Subtract`, `Intersection` | 0x00699560, 0x00466550 | 0x0069A420, 0x00466680 | `UiCompositor`, `UiBoxes` |
| `MediaMachine::Reset`, `Update` | 0x00465D90, 0x00465BA0 | 0x00465EC0, 0x00465CD0 | `UiMediaMachine` |
| `MediaMachine::Update_*` | 0x00465520-0x00465A80 | 0x00465650-0x00465BB0 | `UiMediaMachine` |
| `Device::ForceDisplayResolution` | 0x0043A750 | 0x0043A990 | `UiElementManager.ForceDisplayResolution` |
| `Graphic::Graphic`, `Draw`, `PutImage` | 0x00693EE0, 0x00693B20, 0x00693A30 | 0x00694E00, 0x00694A40, 0x00694950 | `SoftwareUiPainter` |
| `Graphic::SetToDefaultGraphic` | 0x00693D70 | 0x00694C90 | `UiDefaultGraphic` |
| `SurfaceWindow::PointTestOverlay` | 0x004416A0 | 0x00441840 (predicted) | `UiImage.PointTestOverlay` |
| `SurfaceWindow::LegacyBlit` | 0x00441C50 | 0x00441DF0 | not re-expressed (§5.2) |
| `SurfaceWindow::DrawCharacter`, `CreateCharRectPair` | 0x00442BD0, 0x00441480 | 0x00442D30, 0x00441620 | `TextRasterizer` |
| `SoftwareBlitAndColor`, `IsSSEAvailable` | 0x00660300, 0x00660220 | 0x006612A0, 0x006611C0 | `UiBlitter` |
| `BlitLoopNoScale<&BlitOp_SrcCopy<BlitFormat_ARGB,BlitFormat_ARGB>,...>` | 0x00660420 | 0x006613C0 | `UiBlitter` (every loop is listed in its remarks) |
| `ColoringLoopNoScale_FromA8<BlitOp_FourChannelAlpha<AXXX,ARGB,1>>` | 0x0066D310 | 0x0066E2B0 | `UiBlitter.Colorize` |
| `RGBAColor::SetColor32`, `GetColor32` | 0x00430B30, 0x00423D00 | 0x00430CD0, 0x00424000 | `UiRgbaColor` |
| `Font::GetCharDesc`, `GetCharWidthA`, `ContainsChar` | 0x00443360, 0x004433F0, 0x00443420 | 0x004434C0, 0x00443550, 0x00443580 | `IUiFont`, `UiFontAdapter` (through R5's `UiFont`), `UiFonts` |
| `Font::GenerateCharacterMap` | 0x00443470 | 0x004435D0 | `UiFontAdapter` (through R5's `UiFont`) |
| `PixelFormatDesc::SetFormat` | 0x0043D0F0 | 0x0043D290 | `UiImage.PointTestOverlay` (the retail A8 test) |
| `StringInfo::GetString` | 0x0042E760 | 0x0042E980 | `IUiStringSource` |
| `NameInputFilter`, `NumberInputFilter` | 0x004663B0, 0x004663F0 | 0x004664E0 (predicted), 0x00466520 | `TextFilters` |
| `GlyphList::Recalculate`, `AddText`, `Delete` | 0x00473800, 0x00473190, 0x004730A0 | 0x00473BC0, 0x00473550, 0x00473460 | `GlyphLayout` |
| `GlyphList::Find*` (current, next and previous line, line from y, pixels, position, words) | 0x004726F0-0x004732D0 | 0x00472AB0-0x00473690 | `GlyphLayout` |
| `LinebreakUtils::IsWhiteSpace`, `IsNonBeginningChar`, `IsNonEndingChar`, `IsEastAsianChar`, `CanBreakLineAt` | 0x00472520-0x00472610 | 0x004728E0-0x004729D0 | `GlyphLayout` |
| `Glyph::IsWhiteSpace`, `IsNewLine`, `SetFont` | 0x004747D0, 0x004747F0, 0x004749A0 | 0x00474B90, 0x00474BB0, 0x00474D60 | `UiGlyph`, `UiTextElement` |
| `UIElement_Text::UIElement_Text`, `OnSetAttribute`, `DoFontReset` | 0x00468570, 0x0046A640, 0x0046A560 | 0x00468800, 0x0046A8D0, 0x0046A7F0 | `UiTextElement` |
| `UIElement_Text::SetText`, `AppendText`, `AppendTextWithFont`, `SetStringInfo`, `ClearAllText` | 0x0046A4B0, 0x00469CE0, 0x00469D70, 0x0046A0C0, 0x00467850 | 0x0046A740, 0x00469F70, 0x0046A000, 0x0046A350, 0x00467AE0 | `UiTextElement` |
| `UIElement_Text::InqGlyphs`, `RecalculateGlyphList`, `RecalculateTruncation`, `CalcJustification`, `ResizeToPaper`, `DetermineMarginValues`, `SetDirty`, `InqSizewMargins` | 0x00468EA0, 0x00468420, 0x00466F80, 0x00467260, 0x00467550, 0x004668A0, 0x00466850, 0x00469660 | 0x00469130, 0x004686B0, 0x00467210, 0x004674F0, 0x004677E0, 0x004669D0, 0x00466980, 0x004698F0 | `UiTextElement` |
| `UIElement_Text::DrawSelf` | 0x00467AA0 | 0x00467D30 | `UiTextElement.Draw` |
| `UIElement_Text::CharacterHandler`, `AddText_Internal`, `MoveCursor`, `MoveUpDown`, `SetCursorPosition`, `ScrollToPosition`, `IsPositionInView` | 0x00469B90, 0x00469A30, 0x00468D00, 0x004682E0, 0x00468B90, 0x004691B0, 0x00468AA0 | 0x00469E20, 0x00469CC0, 0x00468F90, 0x00468570, 0x00468E20, 0x00469440, 0x00468D30 | `UiTextElement` |
| `UIElement_Text::DeleteSection`, `DeleteSelection`, `SelectAll`, `Deselect`, `GetSelection` | 0x00469800, 0x004699B0, 0x004678D0, 0x00467930, 0x00466F20 | 0x00469A90, 0x00469C40, 0x00467B60, 0x00467BC0, 0x004671B0 | `UiTextElement` |
| `UIElement_Text::Copy`, `Cut`, `Paste` | 0x004688A0, 0x00469B60, 0x0046A110 | 0x00468B30, 0x00469DF0, 0x0046A3A0 | `UiTextElement` |
| `UIElement_Text::Global_Loop` | 0x00469FC0 | 0x0046A250 | `UiTextElement.OnTick` (caret blink) |
| `SetFontDIDHelper`, `SetFontColorHelper` | 0x00466960, 0x00466AC0 | 0x00466A90, 0x00466BF0 | `UiTextElement` |
| `DialogFactory::IsDialogOpen`, `DialogDone`, `UpdatePendingDialogDisplay_`, `Reset`, `CreateDialog_`, `OpenNextDialog` | 0x00477060, 0x004773C0, 0x00477590, 0x00477950, 0x00477AD0, 0x00477D30 | 0x00477460, 0x004777C0, 0x00477990, 0x00477D50, 0x00477ED0, 0x00478130 | `DialogFactory` |
| `DialogFactory::MakeDialog`, `CloseDialog`, `MakeCallbackDialogInCurrentUI` | 0x00477E90, 0x00478160, 0x00478430 | 0x00478290, 0x00478560, 0x00478830 | `DialogFactory` |
| `ECM_UI::SendNotice_CloseDialog`, `SendNotice_OpenDialog` | 0x00692500, 0x00692650 | 0x00693450, 0x006935A0 | `DialogFactory` |
| `CInputManager_WIN32::GenerateKeyboardEvent` | 0x00689340 | 0x0068A3D0 | `DikScanCodes` |
| `UIGlobals::Init` | 0x004EE470 | 0x004EF100 | `GmUiFlow` |
| `gmUIFlow::gmUIFlow`, `RecvNotice_CharacterError`, `RecvNotice_ServerDied` | 0x0047A610, 0x0047A7C0, 0x0047A9A0 | 0x0047AA10, 0x0047ABC0, 0x0047ADA0 | `GmUiFlow` |
| `gmDataPatchUI::SetConnectLevel`, `SetPatchLevel`, `UseTime`, `OnDDDEvent`, `ListenToElementMessage` | 0x004EDE60, 0x004EDEE0, 0x004EDF10, 0x004EDFF0, 0x004EDE30 | 0x004EEAF0, 0x004EEB70, 0x004EEBA0, 0x004EEC80, 0x004EEAC0 | `DataPatchScreen` |
| `gmDisconnectedUI::SetErrorMsg`, `ListenToElementMessage` | 0x004E99F0, 0x004E99C0 | 0x004EA680, 0x004EA650 | `DisconnectedScreen` |
| `gmEpilogueUI::ListenToGlobalMessage`, `ListenToElementMessage` | 0x004E9C30, 0x004E9C40 | 0x004EA8C0, 0x004EA8D0 | `EpilogueScreen` |
| `gmCharacterManagementUI::UpdateButtons`, `RebuildCharacterList`, `SelectCharacter`, `ResetPreviouslySelectedCharacterSlot`, `Update`, `UpdateWorldName` | 0x004EC240, 0x004EC3A0, 0x004EC160, 0x004EBFF0, 0x004ECAB0, 0x004EC120 | 0x004ECED0, 0x004ED030, 0x004ECDF0, 0x004ECC80, 0x004ED740, 0x004ECDB0 | `CharacterManagementScreen, CharacterManagementRules` |
| `gmCharacterManagementUI::MakeErrorMessageDialog`, `MakeDeleteCharacterConfirmationDialog`, `MakePleaseWaitDialog`, `MakeEnteringWorldDialog`, `MakeConfirmExitDialog`, `CloseDeleteCharacterDialog`, `RecvNotice_CloseDialog`, `RecvNotice_CharGenVerificationResponse` | 0x004ECB10, 0x004ECCA0, 0x004ECED0, 0x004ED090, 0x004ED250, 0x004ED4A0, 0x004ED760, 0x004EBF60 | 0x004ED7A0, 0x004ED930, 0x004EDB60, 0x004EDD20, 0x004EDEE0, 0x004EE130, 0x004EE3F0, 0x004ECBF0 | `CharacterManagementScreen` |
| `gmCharacterManagementUI::OnAction`, `EnterGame`, `ListenToElementMessage`, `RecvNotice_BeginEnterWorld` | 0x004ED410, 0x004ED440, 0x004ED5A0, 0x004E79F0 | 0x004EE0A0, 0x004EE0D0, 0x004EE230, 0x004E8680 | `CharacterManagementScreen` |
| `UIFlow::Update`, `UIFramework::QueueUIMode` | 0x00479430, 0x006A0920 | 0x00479830, 0x006A1740 | `UiFlow, RetailUiScreenHost` |
| `UIElementManager::SetCursor` | 0x0045A800 | 0x0045A910 | `GmUiFlow, UiCursorController` |
| `UIElement_Meter::DrawChildren` | 0x0046FBD0 | 0x0046FF90 | `IUiRegionView, UiMeter` |
| `CInputManager::FireActionEvent` | 0x00432720 | 0x004328C0 | `RetailKeyBindings` |
| `CInputManager_WIN32::AddKeyMap` | 0x006864C0 | 0x00687510 | `RetailKeyBindings` |
| `CInputMap::ActionBindingList::FindBestMatch` | 0x0068D460 | 0x0068E3B0 | `RetailKeyBindings` |
| `CMasterInputMap::MetaModeFromKey`, `Merge` | 0x0068D850, 0x0068F6F0 | 0x0068E7A0, 0x00690640 | `RetailKeyBindings` |
| `QualifiedControl::operator==`, `IsBetterMatch` | 0x0068A1D0, 0x0068A270 | 0x0068B260, 0x0068B300 | `RetailKeyBindings` |
| `UIElement_Button::UIElement_Button`, `ListenToGlobalMessage`, `UpdateState_`, `SetState`, `HandleButtonClick`, `PostInit` | 0x00471B50, 0x00471C60, 0x00471CF0, 0x00471DA0, 0x00471E50, 0x00471F30 | 0x00471F10, 0x00472020, 0x004720B0, 0x00472160, 0x00472210, 0x004722F0 | `UiButton` |
| `UIElement_Button::OnSetAttribute`, `MouseDown`, `MouseUp`, `MouseOverTop`, `ListenToElementMessage` | 0x00471F40, 0x00471FF0, 0x004720E0, 0x004721F0, 0x00472210 | 0x00472300, 0x004723B0, 0x004724A0, 0x004725B0, 0x004725D0 | `UiButton` |
| `UIElement_ListBox::GetShouldBeMouseVisible` | 0x0046D590 | 0x0046B300 | `UiButton, UiListBox` |
| `SurfaceWindow::DrawBox`, `SearchForColor` | 0x004413F0, 0x004417B0 | 0x00441590, 0x00441950 | `UiColorPicker` |
| `UIElement_ColorPicker::UIElement_ColorPicker`, `SetCurrentSelectedColor`, `IndexToRGBA`, `HandleMouseClick`, `DrawSelf`, `OnSetAttribute` | 0x0046AE30, 0x0046AEE0, 0x0046AF90, 0x0046AFF0, 0x0046B070, 0x0046B190 | 0x0046B0C0, 0x0046B170, 0x0046B220, 0x0046B280, 0x0046B320, 0x0046B440 | `UiColorPicker` |
| `UIElement_ColorPicker::ListenToElementMessage` | 0x0046B230 | 0x0046B4E0 | `UiColorPicker` |
| `UIElementManager::CheckCursor` | 0x0045ABF0 | 0x0045AD00 | `UiCursorController` |
| `Dialog::SetContext`, `Dialog`, `ListenToElementMessage`, `UpdatePendingDialogDisplay`, `UpdatePopupSizeAndPosition`, `UpdateDialogText` | 0x00474C60, 0x00476830, 0x004768C0, 0x00476930, 0x004769B0, 0x00476A50 | 0x00475020, 0x00476BF0, 0x00476C80, 0x00476CF0, 0x00476D70, 0x00476E10 | `UiDialog` |
| `Dialog::ListenToGlobalMessage`, `SetData` | 0x00476B90, 0x00476BE0 | 0x00476F50, 0x00476FA0 | `UiDialog` |
| `ConfirmationDialog::SetData`, `ListenToElementMessage`, `CancelDialog` | 0x004764D0, 0x00476670, 0x00476770 | 0x00476890, 0x00476A30, 0x00476B30 | `UiDialogClasses` |
| `ConfirmationMenuDialog::SetData`, `ListenToElementMessage`, `CancelDialog` | 0x00475EB0, 0x00476230, 0x00476340 | 0x00476270, 0x004765F0, 0x00476700 | `UiDialogClasses` |
| `ConfirmationTextInputDialog::SetData`, `ListenToElementMessage`, `CancelDialog` | 0x00475A40, 0x00475BE0, 0x00475D40 | 0x00475E00, 0x00475FA0, 0x00476100 | `UiDialogClasses` |
| `MenuDialog::SetData`, `ListenToElementMessage`, `CancelDialog` | 0x004754F0, 0x004757E0, 0x004758E0 | 0x004758B0, 0x00475BA0, 0x00475CA0 | `UiDialogClasses` |
| `MessageDialog::ListenToElementMessage`, `SetData` | 0x004752C0, 0x00475330 | 0x00475670, 0x004756F0 | `UiDialogClasses` |
| `TextInputDialog::SetData`, `ListenToElementMessage`, `CancelDialog` | 0x00474F00, 0x00475050, 0x00475190 | 0x004752B0, 0x00475400, 0x00475540 | `UiDialogClasses` |
| `WaitDialog::ListenToGlobalMessage` | 0x00474CD0 | 0x00475090 | `UiDialogClasses` |
| `UIElement_Dragbar::StartMouseMoving`, `StopMouseMoving`, `ListenToElementMessage` | 0x0046C760, 0x0046C7C0, 0x0046C850 | 0x0046CB40, 0x0046CBA0, 0x0046CC30 | `UiDragbar` |
| `UIElement_Resizebar::StartMouseResizing`, `StopMouseResizing`, `ListenToElementMessage` | 0x0046B7E0, 0x0046B8C0, 0x0046B930 | 0x0046BA90, 0x0046BB70, 0x0046BBE0 | `UiDragbar` |
| `UIElement::OnVisibilityChanged`, `BringChildToTop` | 0x00463700, 0x004654E0 | 0x00463830, 0x00465610 | `UiElement` |
| `UIElement::GetRootElement`, `RegisterInputMaps`, `UnregisterInputMaps`, `OnAction`, `OnChildAction`, `StartResizing` | 0x0045FA50, 0x0045FB00, 0x0045FB70, 0x0045FBC0, 0x0045FC00, 0x0045FCA0 | 0x0045FB30, 0x0045FBE0, 0x0045FC50, 0x0045FCA0, 0x0045FCE0, 0x0045FD80 | `UiElement.Input` |
| `UIElement::StopResizing`, `StartMovement`, `StopMovement`, `MouseMoveElement`, `CenterAt`, `GetHasFocus` | 0x0045FD60, 0x0045FDB0, 0x0045FE20, 0x0045FE30, 0x0045FFF0, 0x00460230 | 0x0045FE40, 0x0045FE90, 0x0045FF00, 0x0045FF10, 0x004600D0, 0x00460310 | `UiElement.Input` |
| `UIElement::BroadcastElementMessage`, `SetAttribute_Bool`, `MouseDown`, `MouseTap`, `KeyUp`, `KeyDown` | 0x00460330, 0x00460740, 0x00460F10, 0x00460FE0, 0x00461060, 0x004610C0 | 0x00460410, 0x00460820, 0x00460FF0, 0x004610C0, 0x00461140, 0x004611A0 | `UiElement.Input` |
| `UIElement::MouseResizeElement`, `MouseOver`, `MouseOverTop`, `Activate`, `RelinquishFocus`, `ListenToElementMessage` | 0x00461130, 0x004615A0, 0x004615D0, 0x00461C80, 0x00461DE0, 0x00462340 | 0x00461210, 0x00461680, 0x004616B0, 0x00461D60, 0x00461EC0, 0x00462420 | `UiElement.Input` |
| `UIElement::MouseHover`, `ForwardElementMessage`, `MouseMove`, `FindRelative`, `RegisterForElementMessages` | 0x00462520, 0x00462B20, 0x00463310, 0x00464560, 0x004649A0 | 0x00462600, 0x00462C00, 0x004633F0, 0x00464690, 0x00464AD0 | `UiElement.Input` |
| `UIRegion::NotifyMouseDown` | 0x0069FE20 | 0x006A0CA0 | `UiElement.Input` |
| `UIElement::SetTooltip` | 0x004617C0 | 0x004618A0 | `UiElement.State` |
| `UIElementManager::ActivateNext`, `RegisterActivatable`, `ActivationAlert`, `UseTime` | 0x00459910, 0x0045C3C0, 0x0045C460, 0x0045CFD0 | 0x00459980, 0x0045C4A0, 0x0045C540, 0x0045D0B0 | `UiElementManager` |
| `UIElementManager::BroadcastElementMessage` | 0x0045AB40 | 0x0045AC50 | `UiElementManager, UiElementManager.Messages` |
| `UIElement::DefElementMessageHandler` | 0x0045FC30 | 0x0045FD10 | `UiElementManager.Messages` |
| `UIElementManager::BroadcastElementMessage`, `BroadcastGlobalMessage`, `DoVisibilityToggleAction`, `RegisterElementForInputAction`, `RegisterForGlobalMessage`, `RegisterForElementMessage` | 0x0045B2C0, 0x0045B3E0, 0x0045B660, 0x0045D800, 0x0045E680, 0x0045F2A0 | 0x0045B3A0, 0x0045B4C0, 0x0045B740, 0x0045D8E0, 0x0045E760, 0x0045F380 | `UiElementManager.Messages` |
| `UIElement_Field::MouseOverTop`, `CatchDroppedItem` | 0x00472360, 0x00472450 | 0x00472720, 0x00472810 | `UiField` |
| `UIFlow::QueueUIMode`, `QueueUIModeWithError`, `Update`, `UIFlow`, `UseNewMode`, `ListenToGlobalMessage` | 0x004793C0, 0x004793F0, 0x00479430, 0x004795C0, 0x004796A0, 0x004797A0 | 0x004797C0, 0x004797F0, 0x00479830, 0x004799C0, 0x00479AA0, 0x00479BA0 | `UiFlow` |
| `UIFlow::RegisterFrameworkClass` | 0x00479850 | 0x00479C50 | `UiFlow` |
| `UIMainFramework::~UIMainFramework`, `scalar_deleting_destructor` | 0x006A0CC0, 0x006A0D00 | 0x006A1AE0, 0x006A1B20 | `UiFlow.UseNewMode`, `UiFlow.Dispose` (they reset the dialogs) |
| `UIElement_GroupBox::PostInit`, `OnSetAttribute`, `ListenToElementMessage` | 0x0046AC60, 0x0046ACA0, 0x0046AD20 | 0x0046AEF0, 0x0046AF30, 0x0046AFB0 | `UiGroupBox` |
| `ActionState::RemoveKeyPress`, `AddKeyPress` | 0x00431420, 0x00431E00 | 0x004315C0, 0x00431FA0 | `UiInputRouter` |
| `CInputManager::CallCharacterHandler`, `SendActionToListeners`, `SetTextMode`, `UnregisterInputMap`, `UnregisterCallback`, `IsActionInProgress` | 0x004311B0, 0x004312A0, 0x004313F0, 0x004316D0, 0x00431710, 0x00431950 | 0x00431350, 0x00431440, 0x00431590, 0x00431870, 0x004318B0, 0x00431AF0 | `UiInputRouter` |
| `CInputManager::RegisterInputMap`, `UseTime`, `ToggleActionKey`, `DeactivateActionKey`, `TurnOffRunLock`, `ActivateActionKey` | 0x00431B70, 0x00431BC0, 0x00432480, 0x00432530, 0x004325E0, 0x00432650 | 0x00431D10, 0x00431D60, 0x00432620, 0x004326D0, 0x00432780, 0x004327F0 | `UiInputRouter` |
| `CInputManager_WIN32::OnSwitchTextMode`, `FireInputEvent` | 0x006866B0, 0x00688800 | 0x00687700, 0x00689890 | `UiInputRouter` |
| `CInputManager_WIN32::ReleasePressedKeys`, `Activate` | 0x00689590, 0x00689AA0 | 0x0068A620, 0x0068AB30 | `UiInputRouter.ReleasePressedKeys`, `SetClientActive` |
| `CInputManager::CallFocusSwitchHandler` | 0x00431250 | 0x004313F0 | `UiInputRouter.ClientActiveChanged` |
| `CommandInterpreter::LoseKeyboardFocus` (G5's, most likely what `ReleasePressedKeys` calls) | 0x006B31F0 | 0x006B4130 | `UiInputRouter.ClientActiveChanged` |
| `List<CInputManager::InputMapEntry>::insert_sort` | 0x00431510 | 0x004316B0 | `UiInputRouter` |
| `UIElementManager::KeyPressEvent`, `ActionHandler` | 0x0045C300, 0x0045CC00 | 0x0045C3E0, 0x0045CD80 | `UiInputRouter` |
| `CInputManager::CallMouseLookHandler` | 0x00431220 | 0x004313C0 | `UiInputRouter.Mouse` |
| `HierarchyNotifier<MouseOverNotificationLogic>::CallFunctions` | 0x0045ADE0 | 0x0045AEC0 | `UiInputRouter.Mouse` |
| `UIElement::StartTooltipAtMouse` | 0x00460D70 | 0x00460E50 | `UiInputRouter.Mouse` |
| `UIElementManager::StopHover`, `SetDurationForCurrentTooltip`, `StartTooltip`, `SwitchMouseOver`, `CheckTooltip`, `MouseLeaveEvent` | 0x00459280, 0x004592C0, 0x00459700, 0x0045B560, 0x0045B6E0, 0x0045C2A0 | 0x004593A0, 0x004593E0, 0x00459770, 0x0045B640, 0x0045B7C0, 0x0045C380 | `UiInputRouter.Mouse` |
| `UIElementManager::ResetTooltip`, `DoMouseUpdate`, `SetMouseCapture`, `ReleaseMouseCapture`, `MouseDownEvent`, `MouseUpEvent` | 0x0045C360, 0x0045CC60, 0x0045D270, 0x0045D2B0, 0x0045DB60, 0x0045DD50 | 0x0045C440, 0x0045CDE0, 0x0045D350, 0x0045D390, 0x0045DC40, 0x0045DE30 | `UiInputRouter.Mouse` |
| `UIElementManager::StartTooltip`, `OnAction`, `MouseMoveHandler` | 0x0045DE90, 0x0045E6A0, 0x0045E710 | 0x0045DF70, 0x0045E780, 0x0045E7F0 | `UiInputRouter.Mouse` |
| `UIElement_ListBox::SetState`, `OnSetAttribute`, `ResizeTo`, `GetItem`, `SetSelectedItem`, `InqItemIndexAtPoint` | 0x0046D510, 0x0046D6A0, 0x0046D7B0, 0x0046D890, 0x0046D8B0, 0x0046D9A0 | 0x0046D8F0, 0x0046DA60, 0x0046DB70, 0x0046DC50, 0x0046DC70, 0x0046DD60 | `UiListBox` |
| `UIElement_ListBox::RemoveItem`, `StartDragSelect`, `AdjustToScrollableXYChange`, `InqScrollDelta`, `UIElement_ListBox`, `DeleteItem` | 0x0046DAC0, 0x0046DB50, 0x0046DC00, 0x0046DC10, 0x0046DCB0, 0x0046E020 | 0x0046DE80, 0x0046DF10, 0x0046DFC0, 0x0046DFD0, 0x0046E070, 0x0046E3E0 | `UiListBox` |
| `UIElement_ListBox::DeleteItem`, `Flush`, `GetItemUnderMouse`, `ListenToElementMessage`, `MouseDown`, `UpdateLayout` | 0x0046E070, 0x0046E0A0, 0x0046E220, 0x0046E350, 0x0046E3A0, 0x0046E460 | 0x0046E430, 0x0046E460, 0x0046E5E0, 0x0046E710, 0x0046E760, 0x0046E820 | `UiListBox` |
| `UIElement_ListBox::InsertItem`, `ScrollToShow`, `SetSelectedIndex`, `InsertItem`, `SetSelectedItemByID`, `AddItem` | 0x0046E760, 0x0046E940, 0x0046EBA0, 0x0046EC00, 0x0046ECE0, 0x0046ED70 | 0x0046EB20, 0x0046ED00, 0x0046EF60, 0x0046EFC0, 0x0046F0A0, 0x0046F130 | `UiListBox` |
| `UIElement_ListBox::AddItem`, `AddItemFromTemplateListByID`, `AddItemFromTemplateList` | 0x0046EDC0, 0x0046EF00, 0x0046F2B0 | 0x0046F180, 0x0046F2C0, 0x0046F670 | `UiListBox` |
| `UIElement_Menu::GetItem`, `InsertItem`, `RecalculatePopupSize`, `GetNumItems`, `GetSelectedIndex`, `Open` | 0x0046CA50, 0x0046CA90, 0x0046CAF0, 0x0046CBD0, 0x0046CBF0, 0x0046CC30 | 0x0046CE30, 0x0046CE70, 0x0046CED0, 0x0046CFB0, 0x0046CFD0, 0x0046D010 | `UiMenu` |
| `UIElement_Menu::Close`, `NewSelection`, `InsertTextItem`, `SetSelectedItem`, `SetVisible`, `Deactivate` | 0x0046CD20, 0x0046CD60, 0x0046CF10, 0x0046D0D0, 0x0046D100, 0x0046D130 | 0x0046D100, 0x0046D140, 0x0046D2F0, 0x0046D4B0, 0x0046D4E0, 0x0046D510 | `UiMenu` |
| `UIElement_Menu::ListenToElementMessage`, `MakePopup`, `Initialize` | 0x0046D180, 0x0046D310, 0x0046D440 | 0x0046D560, 0x0046D6F0, 0x0046D820 | `UiMenu` |
| `UIElement_Menu::~UIElement_Menu` | 0x0046CE40 | 0x0046D220 | `UiMenu.OnDeleting` |
| `UIElement_Meter::UIElement_Meter`, `StartAnimation`, `UpdateChild`, `Initialize`, `ListenToGlobalMessage`, `UpdateFrame` | 0x0046F4C0, 0x0046F5C0, 0x0046F660, 0x0046F7B0, 0x0046F870, 0x0046F940 | 0x0046F880, 0x0046F980, 0x0046FA20, 0x0046FB70, 0x0046FC30, 0x0046FD00 | `UiMeter` |
| `UIElement_Meter::OnSetAttribute`, `ResizeTo` | 0x0046FE70, 0x0046FFB0 | 0x00470230, 0x00470370 | `UiMeter` |
| `ClientCommunicationSystem::RecvNotice_DisplayStringInfo` | 0x0056E890 | 0x0056F640 | `UiNotices` |
| `ECM_UI::SendNotice_DisplayStringInfo` | 0x006925B0 | 0x00693500 | `UiNotices` |
| `gmSpewBoxUI::RecvNotice_DisplayFinalStringInfo` | 0x004D60A0 | 0x004D6D00 | `UiNotices` |
| `UIElement_Panel::Update`, `OpenTab`, `InqTabFromPage`, `ListenToElementMessage`, `SetupTabPageHash`, `OnSetAttribute` | 0x0046BD00, 0x0046BE20, 0x0046BEB0, 0x0046BF90, 0x0046C2E0, 0x0046C6C0 | 0x0046BFF0, 0x0046C110, 0x0046C1A0, 0x0046C370, 0x0046C6C0, 0x0046CAA0 | `UiPanel` |
| `UIElement_Scrollable::UIElement_Scrollable`, `MouseDown`, `SetScrollableXY`, `PostInit`, `ListenToElementMessage`, `OnSetAttribute` | 0x00473D90, 0x00473E00, 0x004740C0, 0x004744B0, 0x00474560, 0x00474630 | 0x00474150, 0x004741C0, 0x00474480, 0x00474870, 0x00474920, 0x004749F0 | `UiScrollable` |
| `UIElement_Scrollable::ResizeTo`, `ResizeScrollableArea` | 0x004746C0, 0x00474730 | 0x00474A80, 0x00474AF0 | `UiScrollable` |
| `UIElement_Scrollbar::UIElement_Scrollbar`, `RegisterInputMaps`, `SetupDefaultHotClick`, `ComputeActiveSize`, `Initialize`, `StartAnimation` | 0x0046FFF0, 0x004700E0, 0x00470150, 0x004702A0, 0x00470520, 0x00470550 | 0x004703B0, 0x004704A0, 0x00470510, 0x00470660, 0x004708E0, 0x00470910 | `UiScrollbar` |
| `UIElement_Scrollbar::UpdateButtonID_`, `HandlePageClick`, `PointToPosition`, `PositionToWidgetX0Y0`, `UpdateScrollingArea`, `ValidatePosition` | 0x00470680, 0x004706D0, 0x00470890, 0x004709A0, 0x00470AA0, 0x00470B60 | 0x00470A40, 0x00470A90, 0x00470C50, 0x00470D60, 0x00470E60, 0x00470F20 | `UiScrollbar` |
| `UIElement_Scrollbar::Global_Loop`, `HandleMoveSteps`, `HandleButtonClick`, `SetScrollbarPosition`, `ScrollToPoint`, `StartWidgetDrag` | 0x00470CA0, 0x00470E30, 0x00470E90, 0x00470EC0, 0x00470F50, 0x00470FB0 | 0x00471060, 0x004711F0, 0x00471250, 0x00471280, 0x00471310, 0x00471370 | `UiScrollbar` |
| `UIElement_Scrollbar::ScrollNPixelsFromReset`, `UpdateLayout`, `ResizeTo`, `HandleMouseWheel`, `OnSetAttribute`, `ListenToElementMessage` | 0x00471020, 0x004710D0, 0x00471430, 0x00471450, 0x004714D0, 0x00471870 | 0x004713E0, 0x00471490, 0x004717F0, 0x00471810, 0x00471890, 0x00471C30 | `UiScrollbar` |
| `MediaMachine::Update_Sound` | 0x004658B0 | 0x004659E0 | `UiServices` |
| `UIElement_Text::ScrollPage`, `RegisterInputMaps`, `UnregisterInputMaps`, `AdjustToScrollableXYChange`, `ListenToElementMessage`, `DeterminePositionFromXY` | 0x00466440, 0x00467350, 0x004673D0, 0x00467440, 0x004687C0, 0x004688F0 | 0x00466570, 0x004675E0, 0x00467660, 0x004676D0, 0x00468A50, 0x00468B80 | `UiTextElement` |
| `UIElement_Text::InqScrollDelta`, `MouseDown`, `MouseUp`, `MouseMove`, `OnAction` | 0x004689B0, 0x00469370, 0x004694F0, 0x004695F0, 0x0046A260 | 0x00468C40, 0x00469600, 0x00469780, 0x00469880, 0x0046A4F0 | `UiTextElement` |
| `UIElement_Browser::Create` | 0x0046B3C0 | 0x0046B670 | `UiViewport` |
| `UIElement_Viewport::Create`, `PostInit` | 0x0046BA90, 0x0046BB40 | 0x0046BD40, 0x0046BDF0 | `UiViewport` |
| `UIElement_Text::AppendStringInfo` | 0x00469D10 | 0x00469FA0 | `CreditsScreen` (one append of the whole run) |
| `TextInputDialog::Register`, `SetData`, `ListenToElementMessage`, `CancelDialog` | 0x00474EF0, 0x00474F00, 0x00475050, 0x00475190 | 0x004752A0, 0x004752B0, 0x00475400, 0x00475540 | `UiTextInputDialog` (never opened: §11) |
| `CM_Communication::DispatchUI_PopUpString`, `ClientCommunicationSystem::Handle_Communication__PopUpString` | 0x006A4EA0, 0x0057FE80 | 0x006A5E00, 0x00580B90 | `ServerPopup` (§21.11) |
| `gmGamePlayUI::EndSession`, `UseTime` | 0x004EA1B0, 0x004EA3A0 | 0x004EAE40, 0x004EB030 | `EndSessionRules` (§21.8) |
| `CPhysicsObj::leave_world` | 0x005155A0 | 0x005160A0 | `AvatarBody.LeaveWorld`; not called for the player in portal space (§21.8) |
| `SmartBox::HandlePlayerTeleport`, `UseTime` | 0x00452150, 0x00455410 | 0x00452190, 0x004554B0 | `PlayerMovementController.InContact` (§21.8) |
| `gmIndicatorsUI::ListenToElementMessage`, `gmFloatyIndicatorsUI::ListenToElementMessage` | 0x004BFA90, 0x004D2FC0 | not in the table, 0x004D3BF0 | `GameIndicators` (the log-off indicator) |
| `gmCharacterManagementUI::ListenToElementMessage` (Credits) | 0x004ED5A0 | 0x004EE230 | `CharacterManagementScreen` |
| `gmCreditsUI::gmCreditsUI`, `~gmCreditsUI`, `Initialize`, `ListenToGlobalMessage`, `GetNextPictureID`, `CreateAndAddPicture` | 0x004E7310, 0x004E6FC0, 0x004E70A0, 0x004E6E40, 0x004E6E70, 0x004E7520 | 0x004E7FA0, 0x004E7C50, 0x004E7D30, 0x004E7AD0, 0x004E7B00, 0x004E81B0 | `CreditsScreen`, `CreditsRules` |
| `gmCreditsUI::ScrollPictures`, `MakePleaseWaitDialog`, `ScrollText`, `OnAction`, `Update`, `Register` | 0x004E7610, 0x004E76F0, 0x004E7850, 0x004E79A0, 0x004E79D0, 0x004E7500 | 0x004E82A0, 0x004E8380, 0x004E84E0, 0x004E8630, 0x004E8660, 0x004E8190 | `CreditsScreen`, `CreditsRules` |
| `KeyStone::Init`, `OpenHelp` | 0x00556CF0, 0x00557010 | 0x00557930, 0x00557C50 | `RetailHelp` (a placeholder message) |
| `gmCharGenMainUI::ListenToGlobalMessage` | 0x004E9000 | 0x004E9C90 | `CharGenMainScreen` (actions 39 and 123) |
| `gmSecureTradeUI::UpdateTradeButtonState`, `SetMyItemNumber`, `SetOtherItemNumber`, `AcceptTheTrade`, `DeclineTheTrade`, `FlushTradeLists` | 0x004C9700, 0x004C98D0, 0x004C9970, 0x004C9A10, 0x004C9A90, 0x004C9AC0 | 0x004CA2F0, 0x004CA4C0, 0x004CA560, 0x004CA600, 0x004CA680, 0x004CA6B0 | `SecureTradeRules`, `GameSecureTradePanel` |
| `gmSecureTradeUI::RemoveItem`, `Register`, `RecvNotice_AcceptTrade`, `RecvNotice_DeclineTrade`, `SetTradePartner`, `AddMyItem`, `AddPartnerItem`, `RemoveAddedItem` | 0x004C9BE0, 0x004C9CC0, 0x004C9CE0, 0x004C9D70, 0x004C9DD0, 0x004C9E80, 0x004C9F30, 0x004C9FC0 | 0x004CA7D0, 0x004CA8B0, 0x004CA8D0, 0x004CA960, 0x004CA9C0, 0x004CAA70, 0x004CAB20, 0x004CABB0 | `GameSecureTradePanel`, `GameStateReducer.Trade` |
| `gmSecureTradeUI::Reset`, `PostInit`, `OnVisibilityChanged`, `OnObjectRangeExit`, `RecvNotice_CloseTrade`, `RecvNotice_RegisterTrade`, `DragItemAcceptable`, `AddItem` | 0x004CA100, 0x004CA160, 0x004CA470, 0x004CA4C0, 0x004CA550, 0x004CA5C0, 0x004CA6A0, 0x004CA780 | 0x004CACF0, 0x004CAD50, 0x004CB060, 0x004CB0B0, 0x004CB140, 0x004CB1B0, 0x004CB290, 0x004CB370 | `GameSecureTradePanel`, `SecureTradeRules` |
| `gmSecureTradeUI::AcceptDragObject`, `TradeAnItemForDummies`, `HandleDropRelease`, `ListenToElementMessage` | 0x004CAA40, 0x004CAD50, 0x004CAE10, 0x004CAE80 | 0x004CB630, 0x004CB940, 0x004CBA00, 0x004CBA70 | `GameSecureTradePanel` |
| `ClientTradeSystem::Handle_Trade__Recv_OpenTrade`, `_ResetTrade`, `_TradeFailure`, `_RemoveFromTrade`, `_AcceptTrade`, `_DeclineTrade`, `_CloseTrade`, `_RegisterTrade`, `_AddToTrade` | 0x0056D930, 0x0056D950, 0x0056D990, 0x0056DC00, 0x0056DC40, 0x0056DCE0, 0x0056DE30, 0x0056E050, 0x0056E1E0 | 0x0056E6E0, 0x0056E700, 0x0056E740, 0x0056E9B0, 0x0056E9F0, 0x0056EA90, 0x0056EBE0, 0x0056EE00, 0x0056EF90 | `GameStateReducer.Trade` |
| `ClientTradeSystem::AddItemToSelfTradeList`, `AcceptTrade`, `DeclineTrade`, `OnEndCharacterSession`, `AttemptToOpenTradeNegotiations`, `AttemptToTradeItem`, `AddPartnerItem` | 0x0056D9D0, 0x0056D9F0, 0x0056DA10, 0x0056DAA0, 0x0056DEE0, 0x0056DF80, 0x0056E100 | 0x0056E780, 0x0056E7A0, 0x0056E7C0, 0x0056E850, 0x0056EC90, 0x0056ED30, 0x0056EEB0 | `TradeTrackers`, `GameSecureTradePanel`, `GameStateReducer.Trade` |
| `CM_Trade::Event_AcceptTrade`, `Event_AddToTrade`, `Event_CloseTradeNegotiations`, `Event_DeclineTrade`, `Event_OpenTradeNegotiations`, `Event_ResetTrade` | 0x006AD010, 0x006AD0D0, 0x006AD1E0, 0x006AD270, 0x006AD300, 0x006AD3D0 | 0x006ADF70, 0x006AE030, 0x006AE140, 0x006AE1D0, 0x006AE260, 0x006AE330 | `TradeActionCodecs` |
| `ItemHolder::DetermineUseResult`, `AttemptPlaceIn3D`; `ACCWeenieObject::SetTradeState`; `UIElement_UIItem::PostInit`, `UIItem_Update` | 0x00588460, 0x00588600; 0x0058C140; 0x004E1870, 0x004E21D0 | 0x00589290, 0x00589430; 0x0058CF70; 0x004E2500, 0x004E2E60 | `SecureTradeRules.OpensTrade`, `DropTrades`; `IActionApi.SetTradeState`; `UiItem.SetTradeState`, `UiTradeMarks` |
| `CPlayerSystem::RegisterObjectRangeHandler`, `CalculateObjectRangeChecks`; `CPhysicsObj::get_distance_to_object`; `gmEnvPanelUI::RecvNotice_SetPanelVisibility` | 0x005602D0, 0x0055F360; 0x0050F7A0; 0x004CC760 | 0x00561040, 0x005600D0; 0x00510270; 0x004CD350 | the trade window's range watch (`IGameSessionView.BodyDistance`); `UiFloatyEnvPanel`'s one window at a time |
| `CPlayerSystem::UsingItem`; `ItemHolder::UseObject`; `ACCWeenieObject::AddContentsToDestructionQueue`; `UIElement_ItemList::InqDropIconInfo`; `gmSecureTradeUI::RecvNotice_ResetTrade` | 0x00562F70; 0x00588A80; 0x0058C9A0; 0x004E26F0; 0x004CA670 | 0x00563D10; 0x005898B0; 0x0058D7D0; 0x004E3380; 0x004CB260 | `GameSecureTradePanel.UseOpensTrade`; the reducer's partner-item flush; the trade list's alias test; the reopen of a hidden open trade |

- Retail-gap S08, the social page: `gmFellowshipUI` 0x0048E610 to 0x00490B60 (`PostInit` 0x00490020, `Update` 0x0048F720, `UpdateFellowStats` 0x0048EE00, `UpdateFellowVitals` 0x0048F040, `UpdateFellowSelection` 0x0048F3D0, `UpdateButtons` 0x0048E9A0, `ListenToElementMessage` 0x004904A0, `CreateFellowship` 0x0048FA10, `AssignLeadershipToFellow` 0x0048F4C0, `RecruitFellow` 0x0048E810, `DismissFellow` 0x0048E750, `OnVisibilityChanged` 0x0048E740, `RecvNotice_FellowshipUpdate` 0x00490770, the notice wrappers 0x004908B0 to 0x004908F0, `MakeFellowRequestDialog` 0x00490900, `RecvNotice_FellowshipRequest` 0x00490B60, `RecvNotice_CloseDialog` 0x0048F5A0, `RecvNotice_AbortConfirmationRequest` 0x0048E710); `ClientFellowshipSystem` (0x0056A160, 0x00569E60, 0x0056AC30, 0x0056ACB0, 0x00569E40, `SelectNextFellow` 0x0056A290, `SelectPreviousFellow` 0x0056A360; 11.4186 `Handle_Fellowship__Disband` 0x00569E70); `FellowshipSystem::GetEvenSplitXPPctg` 0x005BACE0, `GetExperienceProportion` 0x005BACC0; `Fellowship::IsFull` 0x005BA1B0, `GetNonLeaderFellowID` 0x005BA340, `UpdateFellow` 0x005BA870; `gmFriendsUI` 0x0048D340 to 0x0048E550; `CPlayerModule::OnChanged` 0x0059B8F0, `IsAutoSaveOption` 0x0059B600; `PlayerModule::SetAppearOffline` 0x005D4790; `ChatInterface::StartTell` 0x004F4E50; `ClientMain::ConfigureFPU` 0x00401120.

## 17. The Godot layer (W2-pre(b), G2 U2)

`src/Lifestone.Game/scripts/RetailUi/` presents what the runtime composites and feeds it the keyboard and mouse; it holds
no UI logic. Retail layouts, fonts, strings, cursors and art only, with no Godot theme.

| Piece | What it does |
|---|---|
| `RetailUiSetup` | The two calls `Main` makes: `AttachExplore` right after `SkyTrack.Attach`, and `AttachOnly` for `--retail-ui-only` (no world, no sky). With `--retail-ui` off, nothing is installed and nothing about the explore scene changes (`--engine-checks` holds; no `retailui` line is logged). A failure to build is an error line and no UI, never a crash. A line on screen says the stand-in screens are placeholders |
| `RetailUiLayer` | A `CanvasLayer` in slot 10 (the portal notice line is 8, the placeholder note 11) that owns the manager, the compositor, the tiles, the input feed, the cursor, the viewport host, the offline stand-in session (`RetailUiOfflineSession`) and the screen host (`RetailUiScreenHost`, §18). Process priority 25 (docs/game-core.md §1.2): after the world, the portal presenter and the sky, it ticks the runtime, runs the flow, composites within its **own 1 ms slice** (round-robin, whole surfaces, not subtracted from the queue's budget) and uploads the tiles of the surfaces that finished. An idle frame allocates nothing (checked). `Flush()` paints and uploads everything at once, for scripted captures and the checks |
| `RetailUiTiles` | One `Node2D` per surface uses integer scale and nearest filtering with repeat and mipmaps off. Each painted tile keeps its last RGBA8 pixels (up to 64 KiB) so identical repaints skip the upload. Empty tiles need no sprite until their first visible paint. The sink reuses an `Image` per size and an `ImageTexture` per tile, recreating the texture on a dimension change. Surface nodes control order, visibility and fade. |
| `RetailUiInput` | `_Input` to `UiInputRouter`: Godot physical key codes through `GodotKeyCodes` (the Client's table; Shift, Ctrl, Alt and Windows keys by side) to DIK codes, then the key's typed character (`Unicode`) to the focused text field, as `WM_CHAR` follows `WM_KEYDOWN` (D39, no IME); the mouse in logical pixels (window position divided by the scale, rounded down), one wheel notch per press event, Godot's double click. `SetInputAsHandled` only when the router took the event: a key nothing binds stays the host's, so the explore camera and F3 still work. `NOTIFICATION_APPLICATION_FOCUS_OUT` and `FOCUS_IN` call `SetClientActive`; the mouse leaving the window calls `MouseLeave`. While the mouse is captured (mouse look) only the router's mouse-look path hears it |
| `RetailCursor` | `Input.SetCustomMouseCursor` with the controller's cursor enlarged by the scale with nearest neighbour (hot spot scaled with it), at most the engine's 256 pixels (the factor is capped at 256 / the image's longest side: 8 for the 32-pixel retail cursors); it acts only when `UiCursorController.Version` or the scale changes; an image still decoding is asked again next frame |
| `RetailViewportHost`, `IUiViewportSource` | Keeps each viewport's hole in logical and window pixels, tells the registered source (`Bound(rect, visible)`) and draws its texture in the hole: as a child of the **surface node the viewport element owns** (retail renders a viewport's scene into its own surface), above the page's surface, which may paint a panel under the hole (character creation's does), and below every later surface (the dialogs); without that node (the synthetic checks, the first frames of a screen) in a node **behind** the surfaces, where a transparent hole shows it. A viewport with no source leaves the world (or, behind a forced display, the black backdrop) showing |
| `GodotUiImageSource` | The first request for an image decodes it on a worker (`GameServices.Workers`) and answers `Pending`; the compositor keeps the area dirty and paints once it is ready. The decode is the runtime's `DatUiImageSource`, and the six JPEG images go through `UiJpegDecoder`, **not** Godot's loader, so the screen is the tests' pixels (checked: the worker-decoded screen equals a synchronous composite). The three hit-test masks are decoded ahead (`Prefetch`) because the compositor's pending check does not see them |
| Adapters | `UiSoundAdapter` (`IUiSoundSink` over the portal `ISoundSink`, found when a sound plays because the audio service is installed after the UI; silent without one (the `TODO(ui-sound-sink)` of M2 D62 is closed in M3 1.3 s2a, section 15): the first sound asked for with no sink logs it once and `UiSoundAdapter.Dropped` counts the rest; the retail-ui engine check clicks a button and asserts that a recording sink is asked for the sound-table entry the layout names, and the no-sink case), `DisplayServerClipboard` (`IUiClipboard`), `WorldPointerRelay` (`IWorldPointerSink`: G5 sets `Target`; it also reports text entry, which drives `KeyboardCapturedChanged` and, in `AttachExplore`, `FlyCamera.InputHeldByRetailUi`, the retail UI's own hold, which `InputEnabled` reads with the teleport panel's flag and `InputSuspended`) |
| Fonts | The production adapter is `UiFontsSource` (§7) over R5's `UiFonts`; nothing new was needed. The glyph-fallback questions between R5 and R12 are settled by the rules in §7 and pinned in the wired source by `[uicheck]`: offsets are signed; a character inside a font's range that the font lacks draws glyph 0 (kept: retail's `Font::GenerateCharacterMap`); one outside the range falls back to `'?'`; a control character is drawn from the Gulim fallback font (FONT enum 22, `Glyph::SetFont`). Still to confirm in the 11.6096 machine code: the sign extension of the offsets |

**Contract members** (m2-plan §4.13): `Scale` (an integer; it hides `CanvasLayer.Scale`, which stays 1), `LogicalSize`,
`GameViewRect` (the whole window: in retail's default shell the SmartBox fills the screen, D40 as amended), `KeyboardCaptured`
(and `KeyboardCapturedChanged`), `WantsWorldHidden` (a forced display with a screen showing: the layer holds one hide request
on `WorldVisibility` under the owner `retail-ui` and shows a black backdrop) and `RegisterViewportSource(id, IUiViewportSource)`.
`SetSelectionProjector(ISelectionProjector?)` is built (G5 W7, G4 slice g0, docs/avatars.md §18): play mode gives the layer the world's picking, and `SelectionProjector` reads it back; rectangles are in `LogicalSize` pixels.

**Scale.** `UiScalePolicy.Choose` on the layer's viewport size and the screen's own scale, or `--ui-scale`; a resize picks it again
(`UiElementManager.SetScale`, then the tiles, the viewport host and the cursor). 1920x1080 gives 1 (the 800x600 login screens
centred on black), 2560x1440 gives 2.

**Options** (`RetailUiOptions`, registered in `OptionCatalog.RetailUi`):

| Option | Effect |
|---|---|
| `--retail-ui=off` or `standin` | Install the retail UI (default off). `--retail-ui-start`, `--retail-ui-frames` and `--retail-ui-only` imply `standin`; with an explicit `off` they are a reported error and the UI stays off |
| `--ui-scale=N` | The integer scale, 1 to 16; 1 restores retail's pixel-for-pixel UI |
| `--retail-ui-start=SCREEN` | `datapatch` (default), `intro`, `charmanage`, `game`, `epilogue`, `disconnected`, `chargen`, `credits`: queues that mode after the flow's data check (`credits` shows the credits, §18.1). The intro and epilogue have no stand-in (D38): the mode stays queued and a TODO is logged |
| `--retail-ui-frames[=DIR]` | The review-frames runner (U9, see "Review frames" below): plays the login screens offline on stand-in data, saves 14 frames to `DIR` (default `docs/screenshots/m2/ui/<W>x<H>`, gitignored), prints `retail ui frames done size=<W>x<H> scale=<s> captured=<n> failures=<f> missing_images=<k>` and quits (exit 1 on any failure). Builds no world (it implies the `--retail-ui-only` behaviour) |
| `--retail-ui-only` | No world and no sky (`Main` returns before building them) |
| `--retail-ui-glitches` | `UiServices.RetailGlitches = UiRetailGlitches.All` (the fidelity rule's flag, §14) |
| `--retail-disconnect` | Retail's exit from the disconnected screen (D43): its button says "Quit Game" and ends the application; by default it says "Reconnect" and reconnects (§18) |
| `--retail-effects-stale-info` | Retail's stale info box on the effects pages (`UiRetailGlitches.EffectsStaleInfo`; also set by `--retail-ui-glitches`): by default the box and the selection clear when the last effect ends (D32, §14, §23.3) |

**Stand-in screens** (`UiStandInScreens`, Client): the data check, the disconnected screen and character management are real since
G2 U3-U4 (§18). Character creation (G3) without its data still shows its layout as a stand-in in the
forced, centred 800x600 display. The game screen is no stand-in since G4 g1: it is `GamePlayScreen` (section 21). A stand-in is a placeholder,
labelled on screen while it shows: widget classes behave, but no screen logic fills a list or ghosts a button.

**Engine checks** (`--retail-ui-checks`, `RetailUiChecks`; the smoke step `retail-ui` runs them after its frames; run off-screen): `[uicheck] PASS|FAIL
<name>` lines and `all retail-ui checks hold`. 67 checks (12 of them G4 g1's, section 21): tiles byte for byte at scales 1, 2 and 3 (random pixels, full and
edge tiles), nearest filtering (a one-pixel checkerboard), no seam at the tile edges, no mipmaps, straight alpha, back-to-front
order, only the dirty tile uploads (into its own texture); the viewport hole at scales 1 and 2 (the source's picture exactly in
the hole, the source told the hole in window pixels, a hidden hole shows nothing); the cursor (nearest enlargement, hot spot,
256-pixel cap, refusal above it); every keyboard control of the engine and game key maps has a Godot physical key; the fonts
(above); the real data check at 800x600 (scale 1) and 1600x1200 (scale 2) read back as the compositor's surface and equal to a
synchronous composite; the layer's contract members, the default pointer and the world hide request; input (W reaches map 4 as
Move Forward, an unbound key is not taken, a press outside the screens reaches the world at 5,6 for window 11,13 at scale 2, the
keyboard capture is reported once each way, the focus notifications); an idle frame allocates 0 bytes; the login flow (§18: the data
check, character management with its list and ghosting, restore, delete with the typed word, the disconnected screen and its
reconnect). The review frames are
written under `cache/retail-ui-checks/` (gitignored).

**Review frames** (`--retail-ui-frames[=DIR]`, `RetailUiFramesRunner` over `RetailUiFramesPlan`; smoke step `retail-ui`; run off-screen,
`-Resolution WxH` sets the window; when the desktop's work area is smaller than the request, which keeps a decorated window short (1920x1061 for a 1920x1080 request on a 1920x1080 display, 2560x1421 on a 2560x1440 one), the runner makes the window borderless and sizes it again, so the frames are the size requested on any desktop and the check that the window is the size asked for stays): the layer is stepped by the runner at a fixed 1/60 s, so a run is the same frame for frame, and the
screens, dialogs and session are the ones `--retail-ui=standin` shows; only the clicks and the typed words are the runner's, sent through
the input router the mouse and the keyboard feed. The 25 frames, in order (`NN-name.png`): the data check mid-progress (`datapatch-checking`: the real check under way;
`datapatch-queue` and `datapatch-patching-half`: synthetic, because no session raises the queue and download events, Lifestone does
not patch), character management with a character selected and with the character pending deletion selected, the typed-word delete
confirmation, Please Wait, the list after a delete (two red rows, Restore), the exit confirmation, the credits eight seconds into the roll (`credits-rolling`, §18.1),
the Entering World dialog (synthetic: offline the screen closes it at once, so the runner opens it with the screen's own data), the
offline refusal of Enter, a retryable character error (code 13; synthetic: the runner calls `RecvNoticeCharacterError`), character creation's six pages (§19 and §20: `chargen-heritage`, `-profession`, `-skills`, `-appearance-face`, `-appearance-clothes`, `-town`, `-summary`),
the name-in-use message (`chargen-dialog-name-in-use`), character management after a successful create (`charmanage-after-create`), an Olthoi's appearance and
summary pages (`chargen-appearance-olthoi`, `chargen-summary-olthoi`) and the disconnected screen (synthetic: the runner calls `RecvNoticeServerDied`). The run fails (exit 1, `failures>=1`)
when the window is not the size `--resolution` asked for (checked against the process's own command line, since `OS.GetCmdlineArgs()`
holds no engine argument; Windows clamps a window larger than the display: 7680x4320 on a 2560x1440 display comes up as 2564x1421
and captures nothing), when a screen or dialog is not where the script expects it, a frame is missing, blank or not the window's size, the UI
did not settle, or an image other than a known one is drawn as the default graphic. The one known unresolved UI image is DID 0 (an
entry that clears an element's image; §7 of retail-ui-data.md), named in a log line of every run, so `missing_images=0` is expected.
At scale 1 the 800x600 screens sit centred in a 1920x1080 window over black (the integer-scale rule, D37); `--ui-scale=2` shows them
doubled. The smoke step runs 800x600 (retail's native size; the owner's rule of 2026-10-14 keeps every test, check and frame run there, several resolutions being a polish step at the end of the project), then the `[uicheck]` suite; `-AllSizes` adds the 1920x1080 frames run.

**Placeholders and TODOs** (logged, category `retailui`): the stand-in screens (above); `TODO(retailui-host)` is closed (`SetSelectionProjector`, G4 slice g0). `Lifestone.Data.csproj` embeds
`Ui\Layouts\*.json` (G7 lane A, with `tools.json`; `UiLayouts` registers the files on the first lookup of a DID in 0x7F000000-0x7FFFFFFF, section 22.1).

## 18. The login screens (G2 U3-U4)

`src/Lifestone.Client/RetailUi/Screens/` holds the screens of the first three modes of `gmUIFlow`, retail-exact, plus the host
that runs them. Screens read `IGameSessionView.State` and its events and act only through `IActionApi`; they cannot tell a live
session from the offline stand-in. They are engine-agnostic and tested against the user's dats with the retail fonts and strings.

| Mode | Screen | Layout enum / root | What it does |
|---|---|---|---|
| 0x10000003 data check | `DataPatchScreen` (`gmDataPatchUI`) | 0x10000001 / 0x1000041A | Connect meter 0x1000041E (label 0x10000420, states 1, 0x1000003B, 0x1000003C), patch meter 0x1000041F (status text 0x10000421), quit button 0x1000041C |
| 0x10000002 disconnected | `DisconnectedScreen` (`gmDisconnectedUI`) | 0x10000003 / 0x10000416 | The reason in text 0x10000417, one button 0x10000418 |
| 0x1000000A character management | `CharacterManagementScreen` (`gmCharacterManagementUI`) | 0x10000005 / 0x1000039A | List 0x1000039D (row template 0x100003A5), world name 0x1000039B, Enter 0x100003A2, Delete 0x1000039F, Restore 0x1000039E, Create 0x100003A0, Credits 0x100003A3, Exit 0x100003A4 |
| 0x10000001 intro | `IntroSkippedScreen` | none | Skipped (D38): its first frame queues character management |
| 0x10000009 epilogue | `EpilogueScreen` (`gmEpilogueUI`) | none (retail: 0x10000037 / 0x10000399, no movie in the dats) | Ends a live session (`Actions.Quit`), then closes the application (`IUiLoginHost.Exit`) |

`RetailUiScreenHost` (U3) is `gmUIFlow` with these screens: `LoginScreens.Create` is the screen factory (character creation without its
data keeps `UiStandInScreens`; the credits are `CreditsScreen`, §18.1), `GmUiFlow.Attach(session.Events)` routes character errors, and a session
that ended in failure (`GameState.ConnectionLost`, read every frame so a session that failed before the host started is reported
too; a reconnect arms it again) becomes `RecvNoticeServerDied`, once. It owns the `UiNoticeRouter` the game's text notices go to.
`--retail-ui-start=disconnected` starts the screen with the lost-connection reason.

**Movies.** The dats hold two movie entries, both in the intro (UILAYOUT enum 0x10000002, layout 0x21000001; `RetailScreensDatTests`): element 0x10000434 in state 0x10000038 plays
`turbine_logo_ac.avi`, two splash images follow in states 0x10000039 and 0x1000003A, and element 0x10000444 in state 0x1000003E plays `AC-ThroneOfDestiny.avi`. Retail's
`MediaMachine::Update_Movie` (11.6096 0x004657E0) finishes a movie entry at once when `MovieTheatre::CreateTheatreForMovie` (0x006BD780) cannot open its file. The end-of-retail install
image holds `turbine_logo_ac.avi` (6,367,382 bytes) and no `AC-ThroneOfDestiny.avi`, so retail with it would play the logo and skip the second. Lifestone skips the intro (D38) and every movie entry
(`UiMediaMachine`, `TODO(ui-movies)`, logged per entry): Godot plays Ogg Theora only, so playing the logo needs a conversion of the AVI into `cache/` with a pinned ffmpeg, and D38's movie half is the
owner's to lift.

**Data check.** The connect level is 0 until the session's data check has started (`DataCheckState` is not `NotStarted`), then 1;
the patch level is 0 until `Complete`, when "Patching Done!" shows and the patch meter fills. "Looking for data to patch..." shows
during `Checking`. When both are full and the character list has arrived (`Characters.Version > 0`) the screen queues character
management (retail queues the intro, whose movies end there: D38). The queue place, the bytes to download and their progress
(`OnDataEvent`, retail's `OnDDDEvent` cases 2, 3 and 5, with their strings "Too many people patching. We're #N in line...",
"Patching data..." and "P% of NK complete...") are implemented and tested but no session raises them: Lifestone does not patch, the
dats are the user's own and must match the server's (`TODO(retailui-datapatch)`; a mismatch ends the login, which the disconnected
screen reports). The quit button queues the epilogue.

**Disconnected.** `DisplayError` sets the reason's string (`SetErrorMsg`). The button, retail's "Quit Game", reconnects (D43): the
host resets the session for a new login (`IUiLoginHost.Reconnect`), the flow queues the data check again, and the button says
"Reconnect" (a Lifestone literal that survives the button's states). With `--retail-disconnect` it says "Quit Game" and queues the
epilogue as retail's does, and a host that cannot reconnect falls back to it, loudly (`TODO(retailui-reconnect)`).

**Character management.** The list is rebuilt when the session's character list changes (the delete acknowledgement alone does not
change it), as retail's `Update` runs when its persistent data changes: a row from the template per character, the character's id as
instance property 0x10000009, its name as text, font colour 0 red for a character pending deletion (no countdown, D52), a height of
`min(listHeight / max(characters, slots), listHeight / 20)` (16 pixels in the retail list), the wish for double clicks; created in
server order, the default selection taken there (the first character that is not pending deletion, else the first), then sorted by name
(ordinal) with the pending ones last. The selection is kept by character through a rebuild and, as the session's `SelectedGuid`, through
a mode change. The buttons follow `UpdateButtons` (`CharacterManagementRules.Buttons`, the ghosting matrix):

| Selected | Enter | Delete / Restore | Create |
|---|---|---|---|
| nothing | ghosted | Delete | normal when `characters < slots`, else ghosted (an unknown slot count ghosts it) |
| a ready character | normal | Delete | as above |
| a character pending deletion | ghosted | Restore replaces Delete | as above |

Delete (a click with a selected row) opens the confirmation text-input dialog naming the character (the string's one variable,
0x05506DA2) and asks for the word of `ID_CharacterManagement_DeleteCharacterResponse` ("DELETE", compared ignoring case); only then
"Please Wait" opens and `Actions.DeleteCharacter(guid)` runs (the Action API finds the list index). Restore opens "Please Wait" and
runs `Actions.RestoreCharacter(guid)`. Enter (the button, or a double click on a row) opens "Entering World" and runs
`Actions.EnterWorld(guid)`; the flow starts the game screen when `PlayerCreated` arrives (`RecvNotice_BeginEnterWorld`). Exit and the
Escape key (input map 9, action 39, priority 3000) ask "Are you sure you want to leave?", and yes queues the epilogue. Create queues
character creation. Credits queues the credits (`gmCharacterManagementUI::ListenToElementMessage` 11.6096 0x004EE230, mode 0x10000005; §18.1). "Please Wait" closes when the list updates. A refused restore
(F643 name in use, corrupt or database down) closes it and says why in retail's strings; any other result only closes it. An error the
flow queued the screen with (`DisplayError`) is a message dialog. One error dialog at a time, as retail's context: a second error
while one shows is dropped. An action that fails for a reason retail has no text for (a timeout, a refusal, a server error the flow
does not route) closes the wait dialogs and says so in a message dialog in Lifestone's words, logged as a placeholder; with the offline
stand-in, entering the world says "Not in Lifestone M2: entering the world without a server".

**Error routing** (`GmUiFlow.Routes`, §11): codes 1, 3, 4, 8, 9, 10, 14, 21 and 24 queue the disconnected screen with the error's
string; 5, 6, 11-13, 15-20 and 23 queue character management again with the string in a message dialog (code 17 has no string in the
retail table, so the dialog shows the string source's error text, loudly); any other code changes nothing. The tests run every code
through the real reducer and screens.

**The live session (G6 W9, `--play`).** `RetailUiLayer.Create` takes the `SessionHost` of a play run: the screens then read and act on the live session
(which the host ticks, before everything else in the frame), `RetailUiMode.Live` makes the layer exist without `--retail-ui`, the disconnected screen's button reconnects through the host
(`SessionHost.Reconnect`: a new network session with the same credentials, then the login again), and `--retail-ui-start` is ignored. The game mode is `GamePlayScreen`, the in-game shell (section 21; it was
`PlayGameScreen` until G4 g1): the forced 800x600 display is released, the gameplay root is drawn, the screen's note names the windows still without content, and the screen returns to character
management when the server sends the character list again (a logoff). `tools\play.ps1` and docs/session.md section 21 describe the rest.

**The offline stand-in session** (`RetailUiOfflineSession`, Game; made by `SessionHost.CreateStandIn`, the only place a session is created): without `--play`,
`--retail-ui=standin` creates `GameSession.Offline` fed by `StandInSessions` (a timed 2 s data check, then three Lifestone-authored
characters, one pending deletion; a screen further on starts with the list already in) with the stand-in responder on, and ticks it
each frame before the UI. In a scripted run (`--retail-ui-checks`) its clock follows the frame time (`FrameTimeProvider`), so the checks
are deterministic. `RetailUiLayer` is the `IUiLoginHost`: exit closes the tree, reconnect resets the offline session.

**The stand-in responder** (`StandInSessions.AnswerLocally`, opt-in, offline only): the Action API consults it only when it has no
network session and only for delete, restore and create. It feeds the same reducer the messages ACE would send, 0.6 s later on the
session clock: for a delete a synthetic F655 acknowledgement and the F658 with the character pending deletion (ACE reports 1, D52); for
a restore F643 `Ok`; for a create F643 `Ok` (the reducer appends the character) or `NameInUse` for a name the list holds
(case-insensitively). Everything else stays refused. A live session cannot have one (`AnswerLocally` needs an offline reducer),
`GameSession.Reconnect` keeps it, and tests pin all of this.

**Checks.** `LoginScreenDataTests` (every element a screen uses exists with the class it casts to, the connect label's states, the row
template, every string in the pregame table, the variables' ids), `DataPatchAndDisconnectedTests`, `CharacterManagementScreenTests`
(the ghosting matrix, the order, the dialogs, every error code) and `StandInResponderTests` run in the unit suite; `--retail-ui-checks`
runs the flow through the whole layer and writes review frames under `cache/retail-ui-checks/` (`login-*.png`, gitignored).

### 18.1 The credits

`CreditsScreen` is `gmCreditsUI` (mode 0x10000005; 11.6096 0x004E7AD0 to 0x004E8660), and `CreditsRules` holds its rules without
elements. The display stays forced (character management's). The screen makes two roots of layout enum 0x10000004 (layout 0x21000003):
the picture field 0x10000413 and the text field 0x10000410, or, with Ctrl and Alt held and Shift not when it opens (the input manager's
meta keys in the constructor 0x004E7FA0), the alternate roll's 0x10000414 and 0x10000412. The text field names its text element
(property 0x10000002), its string table (DataId property 0x10000003) and its speed (float property 0x10000004, 1.0 when absent); the
picture field holds the pictures' DataIds (array property 0x10000005). Every one of these is read from the dats; none is typed.

`Initialize` (0x004E7D30) appends `ID_Credits1`, `ID_Credits2`, ... from the table until the first index it lacks (`n`), places the text
just under the field, lays it out at the field's width and takes its height `H`. The roll lasts `(fieldH + H) / ((H / n + fieldH) /
speed)` seconds. Each frame (`Update` 0x004E8660) `ScrollText` (0x004E84E0) moves the text's top to `fieldH - floor((H + fieldH) * p)`,
`p` the roll's progress, and returns how far it rose; `ScrollPictures` (0x004E82A0) raises the pictures by as much, removes the first
once it has left the top, makes the first picture one pixel under the field and, while the last picture's top is inside the field,
makes the next one under it (`CreateAndAddPicture` 0x004E81B0: element 0x10000415, the array's next DataId in turn from element 0,
`GetNextPictureID` 0x004E7B00, sized to its image). Enter or Escape (input map 9, priority 3000, `OnAction` 0x004E8630) or the roll's
end leaves: a Please Wait (`ID_Wait_PleaseWait` of table enum 0x10000001, type 2, not modal, `MakePleaseWaitDialog` 0x004E8380) and
character management queued; the mode change closes the wait at the next frame. A text field without its table rolls for no time and
leaves at the first frame, as retail's; one without a text element sits until Enter or Escape.

With the user's dats (the test's report line): 2,345 strings in the normal roll and 1,831 in the alternate, the normal text 37,536 pixels
tall in a 600-pixel field at speed 20 (22 for the alternate), so the normal roll lasts 1,238.2 s; the seven pictures are 400x300 JPEGs. The roll is built in the frame of the click, as retail's `Initialize` does: 10 ms with the user's dats (the roll line's `build_ms`, split into `gather_ms` 6.3, `append_ms` 2 and `layout_ms` 1.7; `CreditsScreenTests`' report line, 2026-11-22), so it is not staged over frames.
`--retail-credits-pictures` restores retail's picture removal (§14). Review frame: `credits-rolling`. Tests: `CreditsRulesTests`,
`CreditsScreenTests`. D38's credits half (a "not in M2" dialog) is superseded; the intro and epilogue movies stay skipped.

## 19. Character creation: the main screen and the first three pages (G3 U5, first stage)

`src/Lifestone.Client/RetailUi/Screens/` holds `gmCharGenMainUI` (`CharGenMainScreen`) with the heritage, profession and skills pages
(`CharGenHeritagePage`, `CharGenProfessionPage`, `CharGenSkillsPage`); the appearance, town and summary pages, the 3D character, Finish and the create
are §20 (the second stage of step U5; the first stage had `CharGenPlaceholderPage`s there). Everything runs over one
`CharGenState` (§10 of retail-ui-data.md) that the screen makes when it opens and fills with `RandomizeCharacter`: the pages show it and
call its setters, and none of its rules is repeated here. The pure rules (page order, button tables, readouts, skill rows, formula text) are
`CharGenRules`.

**Reaching it.** Create on character management queues `UiModes.CharGen` (0x1000000B). `LoginScreens.Create` makes the real screen when the
context carries a `CharGenSetup` (the CharGen data of the dats, a source of dice, the Throne of Destiny flag; the Godot layer reads the data
at start, with a fixed seed in a scripted run), else the stand-in. `--retail-ui-start=chargen` starts there. Back on the first page, Exit and
the Escape action (a global message, action 39) ask `ID_CharGen_ExitWarning`; yes queues character management.

| Part | Layout enum / ids | What it does |
|---|---|---|
| Main screen | 0x10000039 / root 0x100003CC | Master page 0x100003D0 holds the six pages 0x100003D1-0x100003D6 (classes 0x10000039-0x1000003E); tabs 0x100003EF-0x100003F4 in the progress bar 0x100003CE; Back 0x100003C6, Next 0x100003C7, Finish 0x100003C8, Help 0x100003C9, Exit 0x100003CA, Random 0x100003CB in the bar 0x100003CF |
| Heritage | 0x100003D1 | Thirteen buttons (the heritage table in `CharGenRules`), picture 0x100003BE (state per heritage), text 0x100003C4 |
| Profession | 0x100003D2 | Seven profession buttons 0x100003D9-0x100003DF (not in template order: 0x100003DF is the third template), picture 0x100003D8, text 0x100003E0, six attribute rows 0x100003E6-0x100003EB (lock 0x100002EC, name 0x100002ED, slider 0x100002EE, number 0x100002EF), credits 0x100003E2, health, stamina and mana 0x100003E3-0x100003E5 |
| Skills | 0x100003D3 | List 0x100003F7 (template 0 a group header with text 0x100002F6, template 1 a skill row: name 0x10000301, level 0x10000302, up cost 0x10000303, down cost 0x10000306, arrows 0x10000304 and 0x10000305), credits 0x100002F3, skill box 0x100003FB and 0x100003FC |

**Navigation** (`SetProgressState`, 11.4186 0x004E7A10, 11.6096 0x004E86A0). Every page hides, the tabs go to Normal, the master page takes the
page's state (0x10000025-0x1000002A), the page shows with its tab in Highlight and draws itself again from the state. Next does nothing on the last page,
where Finish replaces it. **Retail never ghosts Back or Next**: the gates are in the pages (credits, locks, the Throne of Destiny), not in the
buttons. The Olthoi (heritages 12 and 13) have no profession, skills or town page: their tabs hide and the order skips the pages
(`CharGenRules.Resolve`). Random (`DoRandom`) draws the current page again (a heritage, a profession with its default attributes, the skills, the start
town, or on the summary page the whole character, after a warning).

**Heritage page.** A click calls `SetHeritageGroup`; Viamontian first asks the account for the Throne of Destiny and says
`ID_CharGen_ToDRequiredWarning` without it (every end-of-retail account has it, so the flag defaults to true). The text is a header in font colour 1
(`SetStringInfoWithFont`), the shared starting skills, the bonus-skills header, the heritage's bonus skills, a line feed and its description.

**Profession page.** A profession button calls `SetTemplate(n, true)` then clears the locks and shows the default attributes. A slider's message carries
thousandths; a tenth of it (at least 10) is the attribute, and a raise above `GetAbsRemainingCredits` is cut before the state's setter (with balancing) hears it. The number field
takes digits only and means 10-100 when it loses the focus. A lock freezes an attribute out of the balancing (slider and lock change state). Health is
endurance halved and rounded half up, stamina endurance, mana self. The template is fitted to the numbers after every change, so a hand-made
character shows as the custom profession.

**Skills page.** Four groups (specialised, trained, untrained that can be used, untrained that need training: `MinLevel` above 1), each skill in name
order inside its group (ordinal), priced by the SkillTable and shifted for the heritage (`CharGenRules.SkillCosts`: a skill the heritage trains for nothing costs 0 and
cannot be untrained). The arrows ask the state (`SetSkillLevel` refuses what the credits cannot pay) and the row moves to its new group; a step of 999 credits or more shows no
cost. In the user's dats the page's figures equal the state's charges for every heritage and skill (tests).

**Deviations and decisions** (documented defaults; a flag restores retail where noted):
- The heritage tabs: retail's handler lists no Lugian button, so after an Olthoi the tabs stay hidden until the page changes. Lifestone shows them by the
  character's heritage; `--retail-ui-glitches` (`UiRetailGlitches.CharGenHeritageTabs`) restores retail's.
- Retail's `NumberInputFilter` is assigned beside the attribute's name field in the decompile; Lifestone filters the number, the field it can mean.
- Typing in a number moves the slider's goal (property 0x85); the slider's smooth movement has no duration in the layout, so it catches up when the field loses the focus.
- The Penumbraen show the Shadowbound strings (retail's `Update` shares the case).
- Help is input action 0x7B (123). The Help button has no case in the screen's element handler (`gmCharGenMainUI::ListenToElementMessage`, 11.6096 0x004EA0E0): its click action (property 0x12) is 123, which reaches the screen's global-message handler as the Help key does (`ListenToGlobalMessage` 0x004E9C90), so one click is one request. Retail then runs `KeyStone::OpenHelp` (0x00557C50), the help plug-in of the Keystone browser that `KeyStone::Init` (0x00557930) loads from `keystone.dll` and `plugins\ACHelpPlugin.dll` beside the client; without them nothing happens. The help pages are not in the dats and Lifestone loads no third-party plug-in, so `RetailHelp` shows a modal message saying so, a **placeholder** in Lifestone's words, logged once; a second request while it is open does nothing (retail re-opens its one help window).
- A template outside 0-6 (the state's -1) shows no profession and logs an error (retail's code would fault).

**Loud TODOs** (logged once, category `retailui`): the help placeholder line, `TODO(retailui-chargen-data)` (the text retail shows for a step of 999 or more is a wide string at 11.4186 0x00794320, not read; taken as empty).

**Placeholders on screen.** `IUiPlaceholderScreen` lets a half-built screen say what is missing: the Godot layer shows its note at the top left (as it does for the
stand-ins), and each 3D character view's hole (appearance 0x100003BB, summary 0x10000406) wears a label while no source draws there (§20: a host that gives no view data).

**Checks.** `CharGenRulesTests` (no dats), `CharGenScreenTests` (the layout's elements and classes, every string, navigation, the Olthoi, the glitch flag, each heritage
and profession button, attribute credits, locks, typed numbers, skill credits over 160 random arrow clicks for every heritage with a skills page, the skill box, Random,
the missing view data) and the frames below. The frames are `chargen-heritage`, `chargen-profession` and `chargen-skills` (and the later pages, §20), taken after real clicks
on Create and Next (nothing synthetic), on a random character drawn with the scripted run's seed.

## 20. Character creation: the appearance, town and summary pages, the 3D character, Finish (G3 U5, second stage)

The last three pages replace the first stage's placeholders, over the same `CharGenState`; the 3D character is the avatars track's `CreaturePreview` in the portal
track's `CreatureModeView`, and Finish sends the create through the action API. Everything below is re-expressed from the 11.4186 decompile by function, with the
11.6096 address next to it (the rows are in docs/research/retail-addresses-m2.md §2; sources in docs/third-party/retail-ui-chargen.md).

| Part | Layout ids | What it does |
|---|---|---|
| Appearance (`CharGenAppearancePage`, `gmCGAppearancePage`) | 0x100003D4, class 0x1000003C | Female 0x100003A7, Male 0x100003A8, Face tab 0x100003A9, Clothes tab 0x100003AA; the face group 0x100003AE (spinners hair 0x100003AF, eyes B0, nose B1, mouth B2, skin B3) and the clothes group 0x100003B4 (headgear B5, shirt B6, trousers B7, footwear B8), each spinner holding the arrows 0x1000030A (back) and 0x1000030B (on); the wheel: nine spots 0x1000030F to 0x10000317, nine rings 0x10000318 to 0x10000320, the disk 0x1000030E and the shade slider 0x10000321; turn 0x10000323 and 0x10000324, zoom in 0x10000325 and out 0x10000326; the viewport 0x100003BB |
| Town (`CharGenTownPage`, `gmCGTownPage`) | 0x100003D5, class 0x1000003D | Sanamar 0x1000040B, Holtburg 0x1000040D, Yaraq 0x1000040E, Shoushi 0x1000040F; the text 0x10000409; the page's own states 0x10000034 to 0x10000037 show the town's name and map |
| Summary (`CharGenSummaryPage`, `gmCGSummaryPage`) | 0x100003D6, class 0x1000003E | The list 0x10000400 (templates: 0 a line with text 0x100002F9, 1 a heading with text 0x100000FE, 2 a pair with 0x100002FC and 0x100002FD), the name field 0x10000402, the how-to text 0x10000404, the viewport 0x10000406 |

**Appearance page.** The Face tab holds the state's headgear style and sets none (the head shows), shows the face spinners and moves the camera to the face; the
Clothes tab gives the held headgear back (only through this tab: a character left in the face half is created without headgear, as in retail), shows the clothes
spinners and moves the camera to the whole figure. The camera moves linearly over 0.6 s (the zoom sets a flag; each frame message moves the camera; the first frame
starts the clock). The cameras are in AC space and look along +Y: whole figure (0, -2.5, 0.95), the Olthoi's (0, -3.8, 1.15), the acid Olthoi's (0, -5.7, 1.65); face (0, -0.55, 1.65),
the Tumerok's (0, -0.85, 1.65), the Olthoi's (0, -1.85, 1.85), the acid Olthoi's (0, -3.05, 2.75) (`CharGenRules.BodyCamera` and `FaceCamera`). A turn button turns the
character a whole turn in 5 s (the same button again stops it; the other takes over; the heading wraps to 0-360). A spinner's arrows step the style
(round the list; the headgear also holds -1, none), write the state's field and select the part again; the spinner itself only keeps the style in range. Selecting a
part fills the wheel: the spot colours are the palette entry 208 (hair), 259 (eyes, one palette each), 176 (skin: the nose, mouth and skin share its one set) or 1312 (the
garments) averaged over the palettes of the part's PalSet (integer division); spots past the part's colours show the empty bullet and do nothing; the ring marks the chosen
spot. The slider's position is the shade (message 10: position x 0.001, clamped to 0-1) for the hair, the skin (nose, mouth, skin) or the garment; the eyes have no slider and
show the plug. The spot pictures and the disk are made as retail's surface calls make them (`CharGenSwatches`: the blank bullet with its opaque black replaced, the gradient ring multiplied
by the colour, the plug and the empty bullet copied) and given to the element as a generated image (`UiElement.SetGeneratedImage`); a bullet the host has not decoded yet is made on a
later frame. The Gear Knights and the Olthoi hide the clothes tab, the nose and mouth spinners, use their own texts and move the skin spinner up to y 90 (180 otherwise); entering the
Gear Knight heritage from another draws the appearance and clothing again at random, and so does leaving it.

**Kept from retail as observed:** opening the page sets the opposite gender first (the code does, on a random character).

**Glitches fixed by default** (each restored by `--retail-ui-glitches`; §14):
- *The camera* (`UiRetailGlitches.CharGenAppearanceCamera`). Retail's `gmCGAppearancePage::Update` (11.4186 0x0047E8F0, 11.6096 0x0047ECA0) puts the camera at the face and leaves the zoom flag alone, and it runs
  whenever the page is shown again (Back from the town page), on the page's Random and on a gender button. On the clothes half that shows the clothes spinners over a close-up of the head, and
  zoom-out does nothing (the flag says it is zoomed out) until zoom-in is pressed. Lifestone puts the camera by the zoom flag (face when zoomed in, whole figure otherwise); the Gear Knight and Olthoi
  branches still force the face half, as retail's.
- *The held headgear* (`UiRetailGlitches.CharGenHeldHeadgear`). The face half holds the headgear style and takes the hat off (`SetChoice`, 0x0047D4B0 / 0x0047D860); only the clothes half gives it back, so a
  hat left in the face half (Next, a tab, Finish), or rolled by the summary page's Random while the page is in the face half, is lost or replaced by the stale one. Lifestone gives the held hat back when the page
  is left (and before the create is sent), holds the state's hat again when the face half shows, and a hat cleared on the clothes half stays cleared.

**Town page.** A click picks the start area (town number less one: Holtburg 0, Shoushi 1, Yaraq 2, Sanamar 3, as the CharGen data lists them), highlights the town's button, puts the page
in the town's state and shows the description, a blank line and the how-to line; Sanamar needs the Throne of Destiny and says so without it. The page states of Sanamar (0x10000035) and
Shoushi (0x10000037) are retail's constants; Holtburg's (0x10000034, the heading reads "Holtburg" in the frame) and Yaraq's (0x10000036) are the two that remain (a test pins that each
state's heading is its town's name). The bundled ACE places a new character at the first location of start area 0 (the Holtburg Training Academy, interiors.md §6) whichever town is
chosen: the choice is retail's, kept and sent.

**Summary page.** Opening it fits the profession to the character (`FitTemplateToCharacter`), builds the list (profession, gender, heritage and start town as lines; the attributes with
health, stamina, mana and the skill credits left as pairs; then the specialised, trained, useable untrained and unuseable untrained skills, each in name order with its score), the how-to
text (the sample names of the heritage and gender, `CharGenRules.NamesToken`) and the character, gives the name field the keyboard (the vtable call at slot 21 is `TakeFocus`: the same slot
is `FocusOnShow`'s in `UIElement::OnVisibilityChanged`) and, until a name is typed, fills it with `ID_CharGen_NamePrompt` ("[ Name ]"), selected. The field takes ASCII letters, apostrophes,
spaces and hyphens (`TextFilters.Name`); each typed or deleted character sets the name entered and hands a non-empty text to `CharGenState.SetName` (formatted as `ACCharGenData::FormatName`
does); a text over 32 characters is taken back to the state's name and `ID_CharGen_NameTooLong` says so. **Glitch fixed by default:** retail hands the state a name only when the field is not empty
(`ListenToElementMessage`, 11.4186 0x0047BF40), so after "Bob" is deleted (select all and Delete, or backspacing) the state still holds "Bob" (or "B") and Finish creates a character under a name the empty field
does not show; Lifestone clears the state's name when an edit empties the field, so Finish says there is no name (`ID_CharGen_NoNameWarning`). `--retail-ui-glitches` (`UiRetailGlitches.CharGenEmptyName`) restores retail's. The names of the profession, gender, heritage and town come from four arrays of the
client that the decompile does not show (the data header gives only the first entries, "Custom" and "?"): Lifestone takes the CharGen data's names (and "Custom" for template 0, which the data calls
"Adventurer"), logged as `TODO(retailui-chargen-summary-data)`. **Glitch fixed by default:** retail names only heritages 1 to 4 and leaves "Heritage: " empty for the others;
`--retail-ui-glitches` (`UiRetailGlitches.CharGenSummaryHeritage`) restores it.

**Finish and the create** (`gmCharGenMainUI::DoFinish`, 11.4186 0x004E9170, 11.6096 0x004E9E00). The name is trimmed of "[", "]" and spaces and kept; with no name typed
(or an empty one) `ID_CharGen_NoNameWarning` says so; with attribute credits left (`remainingAtrbCredits`, offset 416 of the state, not the skill credits) `ID_CharGen_CreditWarning` asks first, and yes
finishes without the check; a create already waiting for its answer sends nothing more. Then `CharGenVerifier` checks the character (a character that fails, as one with a heritage the
account lacks, is logged as an error and said on screen in Lifestone's words, never sent) and `IActionApi.CreateCharacter` sends the intent (always exactly 55 skills, `CharacterCreateIntent.TryValidate`).
The answer (F643, `RecvNotice_CharGenVerificationResponse`, 0x004E9030 / 0x004E9CC0) is routed as retail routes it: Ok waits for the list; 3 says `ID_Character_Err_NameReserved`, 4
`ID_Character_Err_NameBanned`, 7 `ID_Character_Err_NameAdminDenied`, and every other result (2, 5 and 6, and any code retail does not name) `ID_Character_Err_NameDBDown`. A request that was not sent
(the offline session without a responder, a full list, no answer in time) is said in Lifestone's words, as a placeholder when the session is offline.
**Logging the new character in (`TODO(retailui-chargen-enter)`, closed).** On success retail finds the new character in its list the next time `Update` runs and logs it in
(`CPlayerSystem::LogOnCharacter`, 11.4186 0x0055F890). Lifestone selects the character, queues character management and sends the same Enter action as the Enter button
(`IActionApi.EnterWorld`, source Ui), so the player's arrival starts the game screen (`RecvNotice_BeginEnterWorld`). An Enter that cannot go (the offline stand-in, a refusal, a timeout)
is said on the character management screen in Lifestone's words (a placeholder when offline). The "Entering World" dialog is not shown for this path
(`TODO(retailui-chargen-enter-dialog)`). Owner confirmation of the behaviour is still pending, and a live create has not been run (it is set aside; the stand-in and the action log are the evidence).
`DoFinish`'s deletion of the window's dialogs and the focus
rules follow the runtime: a dialog's close now hides its window first, as retail's `DialogFactory::DialogDone` (11.4186 0x004773C0) does (taken to be the hide, the virtual at slot 26; `TODO(retailui-runtime)`, logged once when the first dialog closes, until the 11.6096 bytes confirm it), which activates the window behind it, so the
Finish button (it took the keyboard with the click) and the page are active again and a click on the name field gives it the keyboard.

**The 3D character** (`Cg3DViewModel`, `CharGenViewportBinder`; docs/avatars.md §13). Each of the appearance and summary pages makes its own `gmCG3DView`: `Cg3DViewModel` composes the state's
look (`CharGenState.ToLook`, `CharGenAppearance.Compose`) and poses it with a `CreaturePreview`, keeps the camera, the heading (180 degrees) and the heritage's backdrop (its environment Setup,
a single static part), and bumps a version whenever anything the host draws changed. The page hands it to the host (`ICg3DViewHost.Attach`, which `RetailUiLayer` implements): the
`CharGenViewportBinder` makes a `CreatureModeView` the size of the hole, one `MeshInstance3D` per part (meshes from an `ActorMeshLibrary` built for creature-mode lighting, per dress: a part's
texture swaps and modified palette are its `PartAppearance.VariantKey`; variants no part uses any more are released), a camera at the model's position looking along +Y (vertical field of view creature mode's own π/4 since retail-gap slice S16,
CreatureMode::CreatureMode 0x00454430, before it the game's 60 by default; near 0.1 m; a sharp view, mip LOD bias -1.4, gmCG3DView::Initialize 0x004EF3F0 calling UseSharpMode; section 23.5) and creature mode's light: ambient 0.3 and one distant light of intensity 2 towards the CharGen vector (0.3, 1.9, 0.65). The view renders only while its hole shows. The animation (owner
decision D60, which amends D54) is retail's: `gmCG3DView::StartAnimation` (11.6096 0x004EF290) clears the object's sequence and loops the view's animation DID from frame 0 at 30 fps (the human
heritages' 33-frame CharGen animation 0x03000001, a breathing loop of about 3 cm; heritages 12 and 13, the Olthoi, their own, which is also their rest: UIASSET 0x10000011 and 0x10000013, set by
`gmCG3DView::Initialize` 0x004EF3F0), and `StopAnimation` (0x004EF2D0) clears it and holds frame 0 of the rest DID (the human paper-doll pose 0x030003C0) at 0 fps. The pages call them where retail does:
the summary page's `InitializePage` (0x0047BFB0) starts it once (the character is composed, and starts playing, when the page is first shown and updated); the appearance page's `ZoomOut` (0x0047D400) starts it
and `ZoomIn` (0x0047D2B0) stops it, both at once as the zoom begins (the page's zoomed-in flag changes at that moment, not when the 0.6 s camera move ends); the appearance page's `Update` (0x0047ECA0, run when
the page is shown and after a gender or heritage change) starts it when zoomed out and stops it when zoomed in. `SetSelection` (0x0047E610) does not touch the animation: a selection while zoomed out keeps the
loop going. The idle emotes are never played, as in retail. `CreaturePreview.Advance` steps the object each frame (`CPhysicsObj::update_position`: nothing under 1/30 s, one step of the whole elapsed time up to
2 s), so the pose changes with the clock and wraps at the animation's end; a held rest pose bumps no version and costs nothing to step. There is no seam or option: the animation is the only behaviour
(`TODO(retailui-chargen-anim)` is closed). The frames runner pins the loop for a review frame (`Cg3DViewModel.PinAnimation`, not in retail): a frame of a character that plays (the clothes half, the summary) shows the pose
**0.5 s into the loop, frame 15 of the 33**, whatever the script did before it; the face half, zoomed in, shows the rest pose; each frame's log line says which (`pose=`). `--retail-ui-checks` judges the poses: the
zoomed-in face view's is the same half a second later; the clothes view's and the summary view's differ between two times.
**`TODO(retailui-chargen-light)`:** retail's lights are D3D lights, whose direction is the way the light travels, so the CharGen vector (0.3, +1.9, 0.65) is taken to travel along +Y and light the figure's front
(the character faces -Y, to the camera); read as pointing towards the light (as portal space's `TODO(portal)` reads its vector) it would light the back. One constant in the binder
(`LightTravelsAlongVector`); unverified against retail.

**Loud TODOs** (logged once, category `retailui`): `TODO(retailui-chargen-view)` (a host without view data: no character, no colour swatches; also a shade disk drawn for no colour),
`TODO(retailui-chargen-summary-data)`, `TODO(retailui-chargen-enter-dialog)`, `TODO(retailui-chargen-11-6096)`, `TODO(retailui-chargen-light)`.
**An assumption about 11.6096** (`TODO(retailui-chargen-11-6096)`, logged once when character creation opens): `CharGenNames` assumes 11.6096 keeps 11.4186's `CharCase` values (`CASE_UPPER` 0, `CASE_LOWER` 1, `CASE_EITHER` 2; the 11.6096 PDB is not public) and `CharGenState` assumes the `startAtrb` global is initialised to 1 (Strength) as in the 11.4186 data. Both are re-expressed from 11.4186; confirm them in the 11.6096 bytes.

**Checks.** `CharGenViewTests` (the state's look, the composition and the preview for every kind of heritage, the heritages' animation and rest DIDs, the loop and its wrap, the held rest pose and the pinned frame, the new object for a new body, the backdrop, the
cameras), `CharGenAppearanceTests` (the halves and the headgear, the zoom's straight line and end, the turn, the arrows, the wheel's colours and pictures, the shade, gender, the Gear
Knights and the Olthoi, Random, the character the view shows, no view data), `CharGenSummaryTests` (every element and string, the towns and their texts and headings, the list, the sample names, the
name filter and the 32-character limit, Finish's warnings, the create and its answers, the intent's 55 skills and its verification for every heritage and gender, the return to character management), and the
frames: the appearance face and clothes halves, the towns, the summary, the name-in-use message, character management after a successful create, and an Olthoi's appearance and summary (25 frames in all).
The frames runner reads each 3D hole's own picture back (the creature-mode view's texture) and fails when it is flat. Not checked: the light's sign against retail.

## 21. The in-game shell (G4)

The game mode (`gmGamePlayUI`, mode 0x10000008) is the end-of-retail floating-window shell (D36). Each slice of m2-plan §6.6 adds its part below.

### 21.1 The GamePlay root (g1)

**The screen.** `GamePlayScreen` (`Client/RetailUi/Screens/GamePlayScreen.cs`) replaces G6's `PlayGameScreen` and the game-mode stand-in. It is made in every session, live or the offline
stand-in. Its constructor does what `gmGamePlayUI::gmGamePlayUI` (11.6096 0x004EACA0) does first: `ForceDisplayResolution(false)` (`Device::ForceDisplayResolution`, 11.6096 0x0043A990), so
the shell follows the window; then it builds the mode root 0x10000495 of `classic_gameplay` (layout enum 0x10000006, LayoutDesc 0x21000005) at the full window through
`UiElementManager.CreateRootElement` (retail-ui-data §2) and finds the children `gmGamePlayUI::SetupChildren` (11.6096 0x004EAB50) finds. Its destructor (`gmGamePlayUI::~gmGamePlayUI`,
11.6096 0x004EAF30) forces the display again; here the next screen (character management) does it. The screen returns to character management when the server sends the character list again
(a logoff), as `PlayGameScreen` did.

| Window | Id | Property | Place at 1920x1080 | Later slice |
|---|---|---|---|---|
| Root (a Field, z level 1) | 0x10000495 | `Root` | (0,0)-(1919,1079) | |
| SmartBox (`gmSmartBoxUI`) | 0x1000049A | `SmartBox` | (0,0)-(1919,1079), fills the screen | g5 (selection indicator) |
| SmartBox viewport | 0x10000436 | `SmartBoxViewport` | the whole window; the layout hides it, the screen shows it | |
| Spew box (`gmSpewBoxUI`, UI class 0x10000016; its list is 0x10000049) | 0x10000046 | `SpewBox` | (735,20)-(1184,91) | g2 (id confirmed, §21.2) |
| Main chat (`gmMainChatUI`, 11.6096 0x004CDD60) | 0x10000601 | `MainChat` | (0,980)-(409,1079) | g2 |
| Floating chats 1 to 4 | 0x10000505, 0x1000050E-0x10000510 | `FloatingChats` | stacked at the left, hidden until toggled | g2 |
| Stacked vitals (`gmVitalsUI`, 11.6096 0x004C0A60) | 0x100005FA | `StackedVitals` | (880,0)-(1039,57) | g3 |
| Side-by-side vitals | 0x100006D5 | `SideBySideVitals` | (730,0)-(1189,25); hidden for now (`TODO(g4-vitals-layout)`: the layout shows both, they overlap, retail shows one by a setting) | g3 |
| Radar (`gmRadarUI`, 11.6096 0x004D95D0) | 0x100006D2 | `Radar` | (1800,0)-(1919,139) | g3 |
| Toolbar (`gmToolbarUI`, 11.6096 0x004BE550) | 0x10000603 | `Toolbar` | (1610,980)-(1919,1079) | g4 |
| Panel host (the floating panel) | 0x100005FF | `Panel` | (1610,608)-(1919,979) | g4 |

The other windows of the root (the keyboard and admin windows, the indicators 0x10000611, the power bar, the combat panel, the environment panel, the examination window) keep the layout's state
and are not found by id yet.

**The SmartBox and its viewport.** In retail's SmartBox the 3D scene is drawn into the viewport's own surface, above the root's art. Lifestone draws the world behind the UI, so the world
is the SmartBox's picture: the viewport's hole is the whole window and the surfaces around it draw only what they hold. Two deliberate changes to the layout follow from it. The screen shows the
viewport (`TODO(g4-smartbox-viewport)`: which retail function does is not read; `gmSmartBoxUI::PostInit`, 11.6096 0x004D77C0, is the likely one). The root paints an opaque dirt backdrop over
the window that retail's 3D view covers; the screen clears the root's image (`UiElement.ClearImage`), or the shell would hide the world. A press on the hole goes to the world (G5 picking); a press
on a window does not (`GamePlayScreenTests`). **Portal space** draws in that viewport: `PortalTunnelViewportSource` (Game/PortalSpace; `Main` registers it through
`RetailUiLayer.RegisterViewportSource(0x10000436, ...)`) gives `RetailViewportHost` the tunnel's texture while the tunnel shows, and the host draws it in the hole, as a child of the viewport's
surface node when it has one, else behind the surfaces. While the hole shows, the tunnel layer's own full-window picture is hidden (`PortalTunnelView.DrawnByViewport`), so the tunnel is
drawn once; with no shell (explore mode, the login screens) the layer draws it as before. The view still follows the window, not the hole (`TODO(g4-tunnel-hole)`; the same thing while the hole is the
window).

**`GameViewRect`** is the SmartBox's window rectangle (`gmSmartBoxUI::RecvNotice_UpdateGameView`, 11.6096 0x004D6F20) in window pixels while the shell is up (`GamePlayScreen.GameViewBox`
times the scale; an edge on the UI's edge is the window's edge, since a window is not always a whole number of UI pixels), else the whole window. The SmartBox fills the screen, so it is the
whole window and `WorldLens` applies no offset (D40 as amended); a SmartBox that did not fill it would move the rectangle, and the hook is there.

**The shell is composited before the world shows.** Retail builds the game screen before it draws. `UIFlow::UseNewMode` closes every dialog with the old screen, so the "Entering World" dialog
is gone in the frame the shell is made, and the 1 ms composite slice would paint a 1920x1080 shell over several frames while the world (no longer hidden by a forced display) showed bare. Two things
prevent it. (1) **The hold:** while the current screen is a `GamePlayScreen` that is not yet painted (`ShellPainted`, set by `RetailUiLayer` when the root shows and nothing is left to paint or
copy; `ShellHoldsWorld`), the layer keeps the world hidden behind its black backdrop (`WantsWorldHidden` stays true) and paints with a 3 ms slice and uploads tiles in a 3 ms slice (the frame that builds the shell does neither; §21.10); it gives up after 800 frames, loudly
(`TODO(g4-shell-paint)`). No frame shows the world without the shell (checked per frame). (2) **The warm-up** (`ShellWarmUp`, Game/RetailUi): in play mode, from the first login screen on (§21.10; it began at character management before live-gate fix 3), a second element runtime builds and paints the gameplay root once on the side at the real scale through the layer's own image source, so the images are decoded
and cached and the glyphs made; nothing is drawn, no sound plays. It registers the same element classes as the real shell (`GamePlayScreen.RegisterClasses`, so it builds the same tree and logs no false "no runtime" TODO, R7) and stops when the mode leaves the login screens (R14). Measured by `--play-checks` at 1280x720: without it the first shell waits 435 ms (88 frames, the images decoding on workers) and
the arrival's portal space plays under the backdrop; with it the wait is about 30 ms (3 frames), and a second entry after a logoff about 20 ms. The offline stand-in session (no world to enter) does not warm.

**Placeholders.** Every window above is still without content. The game screen is an `IUiPlaceholderScreen`: its note (the host's line at the top left, `PlaceholderNote`) names the windows
without content ("the in-game shell's spew box, chat, vitals, radar, toolbar, panels, indicators, selection have no content yet"), and one line is logged once (`retailui`, a warning,
`TODO(g4-shell)`). A slice that fills a window calls `GamePlayScreen.MarkWindowBuilt("<name>")` (the names are `GamePlayScreen.InitialPlaceholders`), which takes it off the note. The windows
keep retail's art from the layout meanwhile. G6's status line (`PlayStatusLine`) stays until g2.

**Checks.** `[uicheck]` (12 new, `--retail-ui-checks`): the game mode is the shell with the display released and no frame shows the world without it; at 1920x1080 the root and the SmartBox fill the screen, the
radar, main chat, toolbar and stacked vitals sit at the places above; the root's backdrop is not painted; the viewport hole is the whole window and shows; `GameViewRect` is the whole window; a source for
the viewport is told the hole and drawn across it; the note names the placeholders (frame: `cache/retail-ui-checks/gameplay-1920x1080.png`). `--play-checks` (3 new): the game screen is the shell with its
windows, shown over the world; it was composited before the world showed (no bare-world frame); portal space draws in the SmartBox viewport. Client tests: `GamePlayScreenTests`. Review frames of a play-checks
run: `--play-checks --play-frames[=DIR]` (§21.9; the read-back is slow, so that run is not a timing run).

**The play camera's angle (M5 6 v1).** In play mode the world camera's vertical field of view follows the window:
`RetailLens.VerticalFovDegrees(90, width / height)` (retail's 90-degree preference over the aspect less 0.1) is applied at the start and again on every size change of the root window (`Main.ApplyRetailFov` / `OnWindowResizedForLens`), as retail recomputes it each frame in `SmartBox::RenderNormalMode` (11.6096 0x00453B40). 800x600 gives 72.97 degrees, and 1280x720 and 1920x1080 give 53.64 (the same 16:9 aspect, the same lens). One INFO line `[camera] the window was resized; ...` is written per half second of a drag at most, and the last size is always logged. `--fov` and explore mode keep their fixed angle. Not built: the portal tunnel's own lens is built once from the camera's angle at the start (`PortalTunnelView.Create`, `SetLens`), so a window resized before a portal jump draws the tunnel with the old angle (`TODO(cam-fov-resize-tunnel)`); the world lens reads the camera's current angle and is right. `TODO(cam-fov-resize)` is closed.

### 21.2 The spew box and the chat windows (g2)

Code: `Client/RetailUi/Chat/` (`GameSpewBox`, `GameChatWindow`, `GameChat`, `ChatTextTypes`); `GamePlayScreen.Chat` makes them and registers them on the router
(`UiLoginContext.Notices`, the host's `UiNoticeRouter`), so every notice goes through §11's router: text type 26 to the spew box, every other type to the chat windows.
**Each world entry starts the chat empty** (R1): retail's chat log is an element of `gmGamePlayUI` and dies with it, so the shell replays only the lines since the session entered `EnteringWorld` (`ChatLog.EntryMark`, set by the reducer; `GameChat.EntryLines`), not the whole session log (the log itself keeps its history for the scenarios). Test: `ReducerChatTests`.
Tests: `GameChatTests`. The exe reads behind the masks and colours are docs/research/retail-addresses-m2.md section 1.5 (D55).

**The spew box** (`gmSpewBoxUI`, 11.6096 0x004D6710 for `PostInit`, 0x004D6D00 for the notice). Window 0x10000046 is the element of UI class 0x10000016 (the class `GetUIElementType` returns), a child
of the SmartBox, and holds the list 0x10000049; `TODO(g4-spew-id)` is closed. It keeps text type 26 only and queues the string; each frame (global message 3) it makes one row per queued string from element
0x1000004A of layout enum 0x10000012, sets the trimmed text, sizes the row to the list's width and then to its text's height, **deletes the top row when its text is identical** (so a repeated notice replaces
rather than adds), inserts the new row at index 0 (newest on top), deletes rows past the **maximum** (master property 0x10000028 of the list; 4 in the data; 1 without it), and scrolls to the top. An element
message 0x10000003 from a row deletes it (the layout's media send it; not seen in the stand-in's runs yet). The window and its list are made mouse-invisible so the world below stays clickable (retail's two calls
in `PostInit` read as that; unverified). **The portal-space notice:** the portal director posts "In Portal Space - Please Wait..." at the start of the tunnel and at each roll segment; the D32 placeholder line
(`PortalNoticeLine`) now only shows when no shell is registered (explore mode): its `Shell` hook sends the notice through the router and hides the line while the spew box is registered. The first post of an
arrival comes before the shell exists (the tunnel starts about 100 ms before the game screen is painted), so the line shows it for that moment and the spew box takes the next roll segment's. `PlayStatusLine`
(the stage text) is hidden by play mode while the shell is up and still shows over the login screens.

**The chat windows** (`ChatInterface`, 11.6096 0x004F4A30; `gmMainChatUI`, `gmFloatyChatUI`). The main chat 0x10000601 and the four floating chats (0x10000505, 0x1000050E-0x10000510, hidden until toggled; how
they are toggled is not built) each have a log (the text 0x10000011 and its scrollbar), an entry (the text 0x10000016), the "new text" indicator (the button 0x1000048C), a Send button (0x10000019) and a
window id (property 0x1000007E: 1 and 8 the main chat, 2 to 5 the floating chats). A window shows a line when its **text-type mask** has the line's type: ids 1 and 8 every type but 26, id 2 speech, tells and
emotes (types 2, 3, 4, 12), id 3 types 10, 11 and 18, id 4 type 19, id 5 types 27 to 30. Lines are coloured by type from the exe's table (the log's property 0x1B, built in code; `ChatTextTypes.ColorOf`). A new
line starts with a line break (not the first); the log is cut back to 7,500 glyphs at a line break once it passes 10,000; the view follows new lines while it is at the end, else the indicator lights. "At the end" is `UIElement_Text::IsAtVerticalEnd` (11.6096 0x004695E0, 11.4186 0x00469350): the LAST GLYPH is in view (`IsPositionInView` at count - 1; an empty text is at its end), not "the paper's bottom is in view". The port first used the paper test, which is false right after the chat's own line break is appended (an empty line opens below the view), so a log stopped following after its first page and the indicator came up (M3 3.1 fix B, found in the fight's chat); `UiTextElement.IsAtVerticalEnd` is fixed. The order in `GameChatWindow.Append` already matched `ChatInterface::RecvNotice_DisplayFinalStringInfo` (break, `IsAtVerticalEnd`, text, truncate, `ScrollToPosition(count)` or the indicator). Tests: `GameChatTests.A_log_filled_past_one_page_while_at_the_end_keeps_following_new_lines` and `A_log_scrolled_away_from_the_end_keeps_its_place_and_shows_the_indicator`.
The fade, the keys, time stamps, text tags, the floating chats' opening and closing and the Chat tab's masks are §21.2.1 (`TODO(g4-chat-opacity)` and `TODO(g4-chat-options)` are closed).
**The font** (`ChatInterface::RecvNotice_FontSettingsChanged` 0x004F50C0; `ChatFontRules`, `GameChat`): every window's log is set in the Config tab's chat font when the chat is made (`ChatInterface::PostInit`
0x004F4A30) and again at each change of `UI.ChatFontFace` or `UI.ChatFontSize` (`gmClient::GRPCallback_OnFontPreferenceChanged`, sent to every window by `CM_UI::SendNotice_FontSettingsChanged` 0x00479FF0).
The choices name the font `Chat_<face>_<size>` (faces Arial, CourierNew, PalatinoLinotype, Tahoma, TimesNewRoman; sizes Tiny, Small, Medium, Large, XL: the 11.4186 tables `UI_ChatFontFace_Choices_2` and
`UI_ChatFontSize_Choices_2`, whose XL the file writes as XLarge) in the EnumIDMap that enum 0x10000001 of master group 2 (UNIQUEDB) names: map 0x25000012, `UI_ChatFonts`, which holds all 25. The start values,
PalatinoLinotype and Small, are font 0x40000000. The text already in the log keeps its colours and tags and is laid out again in the new font (`UIElement_Text::ChangeExistingTextToNewFont` 0x00467000); new
text takes it (`SetFontDIDWithoutChangingExistingText` 0x00466FE0). The entry keeps its font, as retail's. A font the map lacks is a named error, logged once, and the log keeps its font. Tests: `ChatFontTests`.
**The maximise button** (`gmMainChatUI::HandleMaximizeButton` 0x004CDAC0, from the main chat's listener 0x004CDA80 on a click of 0x1000046F; `GameChatWindow.HandleMaximizeButton`): nothing unless the
window has the button and both its maximum (0x3C) and minimum (0x3E) height properties. A click grows the window by half its parent's height: it keeps its top when that is in the parent's upper half and its
bottom is inside the parent, else it starts half the parent's height higher (not above 0); the height stops at the parent's bottom, and `ResizeTo` keeps the window's own bounds. The button enters state
0x10000047, and the old top and height are kept. A second click restores them, the height within the two bounds and the top between 0 and the parent's height less the minimum, and the button enters
0x10000048. Both resizes go through the main chat's own `ResizeTo` (`gmMainChatUI::ResizeTo` 0x004CDD10, `ChatInterface::ResizeTo` 0x004F4640): a log that showed its last line before
the resize is scrolled to it after. The 11.4186 decompile names the frame's slots one off; the 11.6096 bytes settle which bound each comparison reads. Tests: `ChatTextShellTests`.

**The session's lines.** `GameChat` shows every `ChatReceived` line (and those already in `GameState.Chat` when the shell is made) through `ChatLineText`: the type is the server's chat type (0 to 33; anything else
is system text), speech and tells are composed as English literals ("Name says, ...", "You say, ...": retail composes them from its string table, `TODO(g4-chat-format)`), emotes use type 12. A line
of the mod's machine channel (`#lifestone/1`, never shown; the state track keeps its JSON out of the chat already) is dropped here as well. Type 26 goes to the spew box. A player's brackets stay (chat text is
not parsed as the string meta-language).

**The entry.** Enter in the entry (`UiTextElement.AcceptInput`, raised by the Accept action) or a click on Send runs `ProcessCommand` (`ChatInterface::ProcessCommand`, 11.4186 0x004F5100): an empty entry
does nothing; else the line joins a history of 100 and the entry clears. `GameChat.Submit` sends plain text and `@` server commands as `Actions.Talk(text, ActionSource.Ui)` (retail's `OnChatCommand` ends in
`DoSay` and `CM_Communication::Event_Talk`); a Talk the action layer refuses (offline, not in the world) is reported in the chat. A line that starts with `/` is a command, run by `ChatCommands` (the slash commands paragraph below). The stand-in server (`StandInWorld`) hears plain Talk back as the player's own speech, as ACE echoes it, so the Talk completes; `StandInVisit.Speech` lets a visit script what others say.

**The slash commands (M5 6 u2).** A line that starts with `/` is a command. Retail turns the leading `/` into `@` and runs `DoCommand` (11.6096 0x0057EFF0): the line is split on spaces and tabs, the first word is looked up case-blind in the table that `InitializeCommands` (0x005827F0) fills, and the other words are the arguments, joined with single spaces (`JoinArgs`, 0x00576890). A name that is not in the table is tried as a channel (`DoChannelCommand`, 0x00578270); failing that the whole line goes to the server as Talk, so ACE's own `@` commands are reached. `GameChat.Submit(text, windowId)` hands every line to `ChatCommands.Submit` (`RetailUi/Chat/ChatCommands*.cs`, pure: no dats, no Godot), which takes it as `OnChatCommand` (0x005821A0) does (S05): a `/` or `@` line runs the table (`@tell`, `@afk` and the rest work with `@`); a `:` or `;` line becomes `@emote` and the rest (`:waves`); plain text typed in a floating chat (window id 2 to 5) is local speech whatever the focus, and in the main chat (1 or 8) goes by the talk focus (`ChatCommands.Say`). Every action is `ActionSource.Ui`.

Built, with the table's names and aliases:
- tell `/tell /t /send /whisper /w` (`DoTell`; 11.4186 0x00577E40, no 11.6096 address in the symbol table): the words are joined and trimmed, then a leading `+` is dropped; the name is what precedes the first comma (a comma cannot be the first character), and the text follows it, trimmed. With no comma: the type-26 line "Use comma after the name for targeted chat.". Sends `Actions.Tell(name, text)` and remembers the name for `/retell`.
- reply `/reply /r /rp` (`DoReply`, 11.4186 0x00577910): empty text gives "You must specify the text you wish to say!"; no teller gives "Someone must @tell you first!" (both type 26); otherwise a Tell to the last player who sent this one a tell (`GameChat` keeps it from the `ChatKind.Tell` lines of others). Retail replies by id; Lifestone by name.
- retell `/retell /rt` (`DoReTell`, 11.6096 0x005789A0): a Tell to the last tellee; with none, "You must first provide a name using @tell". Retail's text for an empty message is not read (the reply's is used).
- say `/say /s` (`DoSay`, 0x005820C0): no text is retail's "You must specify the text you wish to say!" (type 26); else `PublicChat` (0x00581F70), as a plain line (its poses below). emote `/e /em /emote /me` (`DoEmote`, 0x005798A0): `Actions.Emote`; an empty emote does nothing.
- poses (`PublicChat` 0x00581F70, `RemoveTextBetween` 0x00581E50, `Pose` 0x00581190; `ChatCommands.Pose.cs`): local speech (plain text in a floating chat, the main chat's All focus, `/say`) walks the line
  for `*word*` and `<word>` pairs. A word the ChatPoseTable knows (`ChatPoseTableData`, `DBObj::GetByEnum(7, 2, 0x11)`, 0x0E000007: the word compared case-blind, its command exactly;
  `ChatPoseTable::InqChatPoseCommand` 0x005718A0) is acted out: the command's motion starts as an emote key's does (`string2command` 0x006B5B60, `MotionCommandTable.TryFromRetailName`, then the Action
  API's movement intent), the others' line goes as SoulEmote 0x01E1 with `%p` made "his" for gender 1 or no gender, else "her", and the player's own line shows as "You line" in type 12 (no space before an
  apostrophe). ACE sends the soul emote back to its sender (`EnqueueBroadcast`), and `HearSoulEmote` (0x0057DDF0) drops the player's own, so the pose shows once. Only a started motion takes the
  word and its marks out of the line (`Pose` answers true for that alone); every command of the user's table is one `string2command` knows. What is left, trimmed, is Talk; nothing left sends nothing.
  The walk is retail's iterator's: a missing closing mark ends it, and an unknown word leaves the walk at its closing mark. Retail glitch: each round runs the `*` pass once and the next round starts
  where the `<` pass stopped, so the `*word*` poses after a round's first are skipped up to the `<...>` that pass found, or to the end; by default the next round starts at the nearer of the two passes'
  places, so every pose acts, and `--retail-chat-commands` restores retail's loop (G8). Without the table (a rig without dats) no word is a pose, said once. Tests: `ChatPoseTests`, `ChatPoseTableDataTests`, `ChatTextShellTests`.
- afk (`DoAFK`, 0x0057C1C0): `/afk` and `/afk on` send the mode only when the server's flag is off, `/afk off` only when it is on; `/afk msg <text>` sets the message alone, GameAction 0x0010 with no mode change (`IActionApi.SetAfkMessage`; cut at 0xC0 characters) and shows "New AFK message set: <text>" (type 0). Any other word gets a short usage line (retail's help text is not copied: `TODO(g4-chat-help)`). The grammar is `msg`, not `/afk <message>`.
- recalls `/lifestone /lif /ls` (`DoLifestone`, 11.4186 0x0056FC70) and `/marketplace /mar /mp` (`DoMarketplace`, 0x00570AB0): `RecallLifestone` and `RecallMarketplace`; any argument gives "Please see @help <name> for more information on how to use this command." (type 26). A Lifestone deviation: `@lifestone <verb>` whose first word is one of the server mod's verbs (`ToolsWire.Verbs`: `status`, `where`, `place`, `quest` and the rest; docs/protocol.md) goes to the server as Talk, as typed, so the mod's Player-level command still works from the chat.

What comes of an action: `GameChat.Update` reports a Refused, ServerError, TimedOut, NotImplemented (a loud stub, such as a message the offline stand-in does not answer) or Cancelled handle as "Lifestone: <prefix> (<detail>)." (the server's own refusal is already in the chat as its WeenieError line), and says "you are at your lifestone", "in the marketplace" or "away from the keyboard" / "back at the keyboard" when the handle is Confirmed. These Lifestone lines are the shell's own, not retail's.

**The rest of retail's table (S05 chat-commands).** `ChatCommands.Table.cs` holds `InitializeCommands`' names (`ChatCommands.RetailNames`) and runs each family's file. A row's function that returns false makes `DoCommand` print "That is not a valid command." (`HandleFailureEvent(0x26)`, type 26); retail prints it after a line of the command's own too (G3), Lifestone only when the command printed none. A help-only row (`commands allegiances channels chatting death status text mr pr`), a name the table lacks, and a channel name with no text go to `DoChannelCommand` and then to the server as Talk, the line's first character turned into `@`. Offline, the stand-in looks the word up in ACE's handler table (`StandInAceCommands`, the `[CommandHandler]` words of ACE@95ef426d) as `CommandManager.GetCommandHandler` does for a Player account: a word missing from it gets "Unknown command: <word>", type Help (`GameActionTalk.cs` 86); a staff word gets nothing (NotAuthorized); a Player word such as `pop` is refused as not built (`TODO(stand-in-ace-commands)`), since the stand-in has none of ACE's handlers. While an autopilot is wired, `help ? status clear` answer the autopilot first (docs/commands.md); no autopilot name collides with the table (a test pins the list).
- **The group channels** (GameAction 0x0147 ChatChannel {u32, text}, `CM_Communication::Event_ChannelBroadcast` 0x006A4E50; `ChannelIds`, `ChannelSystem::GetChannelID` 0x005D0190): `/a` (before TurbineChat) and `/ab` the allegiance broadcast 0x02000000, `/c /co-vassals` 0x01000000, `/m /monarch` 0x4000, `/p /patron` 0x2000, `/v /vassals` 0x1000, `/f /fellowship /fellow /fellows /g /group /party` the fellowship 0x800 (so `/g` is the fellowship, not General), and the names `DoChannelCommand` knows (`/av /advocate`, `/sentinel`, `/abuse`, `/admin`, `/audit`, the three societies, `/olthoi /ol` the Olthoi channel 0x40000000 while TurbineChat is off); Help 0x400 is never sent. The channel hack's rows with no text print "You must specify the text you wish to broadcast!". `IActionApi.ChatChannel` is confirmed by ACE's own echo (an empty sender), a ServerError on WeenieError 0x050F, 0x0414, 0x0423 or 0x0535, Sent after 5 s of silence.
- **The chat rooms** (TurbineChat 0xF7DE, top level; `TurbineChatCodec`, read and written as ACE's `TurbineChatHandler` and `GameMessageTurbineChat` do: ACE's size words are each 8 too many and its dispatch word 1, so the parser reads field by field and decides by the blob type). `StartupTurbineChatSystem` (0x0057FCC0) adds `/a /guild /gu`, `/general /cg`, `/trade /ct`, `/lfg /clfg`, `/roleplay /crp`, `/society /soc`, `/olthoi /o` when the character list's UseTurbineChat word is nonzero (`CharacterListState.UseTurbineChat`); the room ids are 0x0295's (`GameState.ChatRooms`). `SendTurbineChat` (0x0057E820): TurbineChat off or room 0 is "Turbine chat is not available." (type 0, then 0x26 from a command); not listening is WeenieError 0x0551 naming the channel; an empty text or one `IsMessageSafe` (0x0056FB20) refuses (`<tell:` in any case, a line break) is the 0x26 line from a command and nothing from the focus; then `IsMessageSpam` (11.4186 0x0056F330: one per second, the first never spam, a refused line still counts) gives "You must wait Ns before communicating again!" (type 0) with the seconds left (retail always says 0: G2). A room command with no text prints the 0x26 line (retail prints it twice: G3). The allegiance room 0 is "You are not in an allegiance!" (0x0414; retail adds the 0x26 line: G3). `IActionApi.TurbineChat` is confirmed by the player's own line in the room (ACE echoes to listeners), a ServerError on ACE's rejection line, Sent after 5 s (ACE answers a non-Olthoi's Olthoi line with nothing). Listening to the Olthoi room is `CPlayerSystem::IsOlthoi` (0x00560F80: the heritage, PropertyInt 0xBC, is 12 or 13; `ChatOlthoi.IsOlthoi`), which also enables the Olthoi focus row and disables the others but All and Selected.
- **Listening**: `/join NAME` and `/leave NAME` (`DoJoinChat` 11.4186 0x0056F510, `DoLeaveChat` 0x005705C0; Allegiance, General, Trade, LFG, Roleplay, Society or Soc) send GameAction 0x0005 SetSingleCharacterOption (options 0x1B, 0x23-0x26, 0x2E; the rows of `PlayerOptionTable`) and apply the bit locally at once to the server's word (the session-local overrides of section 21.8 stay); ACE joins or leaves the room and answers 0x051B or 0x051C. As `PlayerModule::SetHear*Chat` (0x005D45C0 and its siblings), nothing is sent and nothing said when the option is already so. `/allegiance chat on|off` sets 0x1B; `/consent on|off` 0x10 (AcceptLootPermits) with retail's line, which shows either way.
- **Squelch and filters** (`ChatCommands.Squelch.cs`): `/squelch` and `/unsquelch` (`ProcessSquelchArgs` 0x0057AA00: `-reply`, `-account`, `-CATEGORY` of `LogTextTypeFromString`'s names, then the name) send ModifyCharacterSquelch 0x0058 {add, 0, name, type, default 1 = all} or ModifyAccountSquelch 0x0059 (`-All` and `-Assessment` are accepted too: type 1 and type 16); alone they list the DB (`DoSquelchQuery` 0x0058B0F0: the header, "none" or a blank line and one "  Name: NAME (account)  TYPES" row per entry as `ConvertSQToPString` 0x0058A8B0 builds it, "All message types" for type 1). A bad category or a missing target is its own line with no 0x26 line (`DoSquelch` returns true). `/filter -CATEGORY` and `/unfilter -CATEGORY` send ModifyGlobalSquelch 0x005B; `/filter` alone lists the globals (`DoGlobalSquelchQuery` 0x0058AED0, through `ConvertSQToPString`); `/messagetypes` the legal categories; `/chat on|off` the speech type (2), `/notell on|off` tells (3; retail squelches for any other single word: G6). The received squelch DB (GameEvent 0x01F4) is `GameState.Squelches`, cleared at each world entry (`LogOnCharacter`); `ChatSquelch.Hides` is the client's second filter (speech, tells, emotes by the speaker; a channel line by its type; a room line by the speaker with type 1), and the combat lines naming a squelched defender are skipped (closes `TODO(m3-squelch-combat)`). The squelch list window is section 23.17.
- **Allegiance** (`DoAllegiance` 0x0057E2B0): `boot NAME [-account]` ("-account" anywhere in the name), `info NAME`, `chat on|off|kick NAME[, reason]|gag NAME|ungag NAME` (the kick splits at the first comma; no comma is "No reason given."), `broadcast TEXT` (and `/ab`), `ban list|add|remove`, `officer list|clear|remove NAME|set 1-3 NAME` (the level first, read as C's `strtol` with base 0), `title list|clear|set 1-3 TITLE`, `hometown` (and `/alh /ah`), `motd [set TEXT|clear]` (and `/motd`), `name [set|clear]`, `lock off|on|toggle|check|bypass [NAME]|clear` (ACE's AllegianceLockAction 1-6), `house guest|storage open|close` (AllegianceHouseAction 2-5). ACE's AllegianceInfoResponse (GameEvent 0x027C) is printed by the reducer (`GameStateReducer.Allegiance.cs`, `ClientAllegianceSystem::Handle_Allegiance__AllegianceInfoResponseEvent` 0x0056AF70), and the stand-in answers 0x027B.
- **House** (`DoHouse` 0x005816E0; closes `TODO(villa-house-subcommands)`): `open|close`, `recall|re` (and `/hor /hr`), `mansion_recall|ma|alleg_recall` (and `/hom /hoa`), `guest add|remove NAME|remove_all|list|show|add_allegiance|remove_allegiance`, `storage add|remove NAME|-all|remove_all|list|show|add_allegiance|remove_allegiance`, `boot NAME|-all|boot_all|remove_all`, `abandon` (two yes/no questions, then AbandonHouse), `available TYPE` (and `/hslist TYPE`: cottage 1, villa 2, mansion 3, apartment 4), `hooks on|off`. `house remove NAME` is `boot`. Names go through `JoinArgsAsName` (a leading `+` is dropped), as in the consent, permit and allegiance names. GameEvent 0x0271 is printed as `Handle_House__Recv_AvailableHouses` (0x00586BD0) prints it: every location received, five spaces then `DisplayListOfCoords`' (0x00586AA0) "N.NS, N.NE" (|lcoord - 1024| x 0.1 + 0.5 per axis), and the 400 note when the total is above 400. The guest list (GameEvent 0x0257 UpdateHAR) is not printed yet (`TODO(s05-house-har)`).
- **Character**: `/age` and `/birth` send QueryAge 0x01C2 and QueryBirth 0x01C4 with the target 0 (a u32, the same bytes as ACE's empty string); the age answer (0x01C3) prints "You have played for AGE." (type 0). `/consent who|clear|remove NAME`, `/permit add|remove NAME`, `/pkarena /pklarena /pklite` (the PK status of the description first: 0x055F, 0x0560, 0x0507), `/die` (a yes/no question, then Suicide), `/loc` ("Your location is: " and `Position::ToString` 0x005AA3E0: `0x%08X [%f %f %f] %f %f %f %f`, the cell, the origin and the rotation W, X, Y, Z, in type 0), `/corpse` (position 14's coordinates), `/version` ("Using Turbine Chat." first while TurbineChat is on, then Lifestone's version, said to be Lifestone's), `/clear [all]`, `/index`, `/clist /on /off NAME` (admin channel messages; ACE answers players nothing), `/speaker` (retail's no-longer-in-use line, type 0). `/title` refuses a title of 99 characters or more (retail's test counts the terminator against 100) and its lines are type 0.
- **Commands that post to other windows** (the commands parse the words and post retail's notice; the window writes its own lines). A shell without the window answers on screen with the window's named TODO (`TODO(social-layout)`, `TODO(s18-window-lock-layout)`, `TODO(m4-vendor-window-missing)`).
  - `/friends` (`DoFriends` 0x0057C9D0): the first word, case-blind, picks `add` and `remove` (`DoFriendsAdd` 0x00579D80, `DoFriendsRemove` 0x00579E50, each with `JoinArgsAsName` of the rest), `online`, or no word (the whole list); `/friends_add` and `/friends_remove` are those two directly. No name is "You must specify the name of the friend you wish to add." (or "remove."), `-all` (case-blind, the whole name) removes every friend, and any other first word is "Invalid friends command specified."; each line is type 0x1A. The notices (`CM_Social::SendNotice_ChatCommand_*`, `IFriendsChatCommands`) reach the friends tab (section 23.18.3), which writes the lists and the WeenieErrors. `/friends old` sends retail's top-level message 0xF7CD {u32 0, empty String16L} on the control queue (`Proto_UI::SendFriendsCommand` 0x00547810; `IActionApi.FriendsOld`, docs/protocol.md section 5.8) and prints nothing itself; ACE's `FriendsOldHandler` answers the system line "That command is not used in the emulator.", which the chat shows and which confirms the action (Sent after 5 s of silence).
  - `/lockui` (`DoLockUI` 0x00571180): any argument is "Please use @help lockui for proper usage." (type 0x1A); else the lock the radar's button toggles flips (`GameWindowLocks.ToggleLock`, section 21.4) and nothing is printed.
  - `/fillcomps` (`DoFillComponents` 0x00570B20): more than two words is "Please use @help fillcomps for proper usage."; `clear` (case-blind) sends retail's clear, GameAction 0x0224 {0, -1}, empties the book's desired components (`PlayerModule::ClearDesiredCompList` 0x005D3A00) and says "Component list cleared.". ACE's `HandleSetDesiredComponentLevel` drops wcid 0 as not a spell component, so its stored list would come back with the next login: Lifestone then sends 0x0224 {wcid, 0} for each row the book listed, which ACE removes. That second part is an ACE-gap fill, not retail's behaviour. Else a category word (`SpellComponentCategoryFromString` 0x0056F040: scarab, herb, powderedgem or powder, alchemicalsubstance or potion, talisman, taper, pea, each also plural) and then a number, or a number alone (`PSUtils::is_int32` 0x0056F7F0: C's `strtol` with base 0 over the whole word, no range error); a number at or below 0 is "Please specify a value greater than 0.", a word that is neither is "Invalid component type specified.", and a category followed by a word that is not a number fills that category with no limit. The fill is the vendor window's (section 23.11.2).
- `/title` names a floating chat (`GameChat.SetWindowTitle`, §21.2.1) and `/clear` empties a window's log or every window's (`GameChat.ClearChatBuffer`). The monarch and patron channel speakers are kept (`ChatCommands.LastAtMonarchName` / `LastAtPatronName`) and feed the chat windows' reply keys (§21.2.1).
- **The client commands** (`ChatCommands.Client.cs`; the hooks are wired by `GamePanels.S05.cs`, and a shell without one answers with the hook's named TODO: `TODO(s05-chat-options)`, `TODO(s05-layout-files)`, `TODO(s05-framerate-display)`, `TODO(s05-render-preferences)`, `TODO(s05-chat-files)`):
  - `/day` (`DoDay`, 11.4186 0x005706F0): flips the PersistentAtDay option (`LScape::SetDay`, then `PlayerModule::SetPersistentAtDay`) through `GameOptions`, the option's one owner; the sky follows the option (section 21.8). "Let there be light!" or "Normality has been restored." in type 0x1A. Words after it are not read.
  - `/endurance` (`DoEndurance` 0x0057D3C0): retail's paragraph about the attribute in type 0, read at run time from the user's `acclient.exe` (`RetailExeText.EnduranceHelpText`, 0x007DF318, a paragraph that keeps its line breaks inside; the break at its end is trimmed, as `AddTextToScroll` trims every line's leading and trailing breaks; nothing of it is in the repository). Without the exe a Lifestone line says why (`TODO(s05-endurance-exe)`).
  - `/framerate` (`DoFrameRate` 0x005715A0): any word is "Unexpected arguments to @framerate" (type 0x1A); else the SmartBox's display flips (`CM_UI::SendNotice_SetFramerateDisplay` 0x0047A450, `gmSmartBoxUI::RecvNotice_SetFramerateDisplay` 0x004D7240; `GameFramerateDisplay`): the text element 0x10000047 of the SmartBox shows `ID_SmartBox_FPS` each frame (`UpdateFPSMeter` 0x004D7000, `UseTime` 0x004D7A90) with the frame rate (`SceneTool::UpdateFPSCounter`, 11.4186 0x0043E510: 20 over the sum of the last 20 frame times, here those of the UI's frame message) and the degrade multiplier, two decimals each. Lifestone computes no degrade multiplier: with automatic degrades on the field reads n/a (`TODO(framerate-degrade)`, logged once), with them off it is the Config tab's degrade bias, saved but not applied (section 21.8.1).
  - `/render` (`DoRenderOption` 0x0057EE30, `GraphicsOptions::HandleRenderOption` 0x00455D50): `radius N` (5 to 25) sets `Render.LandscapeDrawDistance` and `fov N` (10 to 160) `Render.FieldOfView` (`UIPreferences::ModifyPreference`; the number is C's `atoi`), with retail's status line in type 0x1A ("Landscape radius set", "Radius must be between 5 and 25", "Must specify a radius" and the field-of-view three). No option or `usage` prints the usage text in type 0 and the command is false; an option the function does not know does nothing. Those are retail's only two switches, and both are client preferences the Config tab shows: the field of view applies at once, the radius as the Config tab's draw distance does (section 21.8.1). A radius that is not one of the draw-distance menu's values (3, 5, 8, 11, 15, 25) is stored as typed and the menu shows its first row, Very Low, as retail's does (`UIOption_Menu::Refresh` 0x00484020 selects the row whose value is the current one, else row 0).
  - The layout files (`DoSaveUI` 0x00570DC0, `DoLoadUI` 0x00570F20, `DoSaveAutoUI` 0x00571080, `DoLoadAutoUI` 0x00571100): `/saveui [NAME]` and `/loadui [NAME]` (more than one word is the usage line, a name over 16 characters "The file name must be 16 characters or less.", type 0x1A), `/saveautoui` and `/loadautoui` (any word is the usage line). They post `CM_UI::SendNotice_SaveUI` and `SendNotice_LoadUI` (0x0047A300, 0x0047A110) to the game screen (`GamePlayScreen.SaveLayoutFile` and `LoadLayoutFile`; `gmGamePlayUI::RecvNotice_SaveUI` 0x004EC290 and `RecvNotice_LoadUI` 0x004EC2C0), which writes or reads the layout file of section 21.8 through the same keeper and store: `NAME.txt`, `UI-Default.txt` for no name, and for `#auto` the character's own file at the window's size, the one kept between logins (`CreateScreenLayoutPath` 0x004EB320). Nothing is printed; a missing file changes nothing. A name with a folder, a drive or ".." is Lifestone's refusal line.
  - `/log [FILE]` (`DoSetOutput` 0x0057F200): the words joined are the file, `.txt` added when it has no extension (`PSUtils::get_extension` 0x0040CE00); the open copy closes first with "Chat log NAME closed." (`CloseLogFile` 0x0057BA90, its last line in the old file), then "Copying chat to NAME.  Run command again with no arguments to turn off logging." or "Failed to redirect to file NAME!" (type 0). No words close the copy and then say "Chat output now directed only to the screen." (no longer copied), or with none open ask "Please specify a file to append chat messages to.". While a copy is open every line that is not type 26 is appended to it after the language filter, with its time stamp (`AddTextToScroll` 0x005649F0); a line of more than 2,048 characters with its line end stays in the file alone and the screen shows "Wrote long string (N characters) to log file instead of to the screen." in its type, with no override destination, so each window's mask decides where it shows. The copy is the process's (`ChatFiles`, as retail's `s_pLogFile`), so it stays open across world entries; the process's end closes it with its closing line (`ClientCommunicationSystem::OnShutdown` 0x0057BBA0; `ChatFiles.Shutdown` from the UI layer's exit, through the chat while a world is entered so the line has its time stamp). The Godot store keeps the copy's file open from its first line to its close and flushes each line.
  - `/loadfile FILE` (`DoLoadFile` 0x005826F0, `LoadFile` 0x00582590): no name is "You must provide a file name.", a file that cannot be opened "Cannot open file NAME" (type 0x1A). Each piece `fgets` reads (a line, or 1,023 characters of a longer one; the file is text, so CR LF reads as LF) loses its line end, has `%DATE%` replaced by the local date as `strftime("%Y-%m-%d-%a")` writes it (`MakeLoadFileVariableSubstitutions` 0x00581450), is shown in type 0 and is then taken as a line typed in the same window, so a plain line is said aloud by the talk focus.
  - **Machine safety** (Lifestone's, no retail flag): retail's `/log` and `/loadfile` open any path typed. Lifestone takes a bare file name only (no folder, drive, "..", wildcard, or a dot or space at the end; `ChatFiles.IsBareName`) and keeps both in `user://chatlogs/` (`GodotChatFileStore`; in memory where the layouts are, `--layout-store`); a file over 1 MiB is not read, and files that load files run at most 8 deep (retail recurses until its stack ends). Each refusal is a Lifestone line.
- `/help` and `/?` answer Lifestone's own usage lines, marked as Lifestone's; retail's help paragraphs and `/emotes`' list are the exe's and are not copied (`TODO(g4-chat-help)`).

The generic path: the command-only messages are one allow-list (`Lifestone.Net` `CommandActions.Table`: 60 rows, each with ACE's reader and the retail command that sends it; field shapes checked, a string that another field follows must be ASCII), sent by `IActionApi.CommandAction(CommandMessage)` (Sent once sent; ACE answers with chat lines) and `IAcSession.SendCommandAction`. Messages another slice's window sends (swear, break, friends, fellowship, trade, the component levels) are not rows. Differences from retail: a space before the comma is dropped from the name (retail keeps it); reply and the Selected focus go by name, retail by id.

The received lines (`ChannelLineText`): GameEvent 0x0147 ChannelBroadcast as `Handle_Communication__ChannelBroadcast` (0x00571960) composes it ("[Fellowship] You say, ..." for the player's own echo, "[Fellowship] NAME says, ...", "Your follower NAME says to you, ..." and the rest, each in its type 8 to 19), and a room's line as `ChatRoomTracker::GetChatFormat` (0x005CE730): "[General] NAME says, "TEXT"" in type 27 (an empty display name stays empty) (Trade 28, LFG 29, Roleplay 30, the societies 32, Allegiance and Olthoi 18). The window masks route them (window 3 types 10, 11, 18; 4 type 19; 5 types 27 to 30). Retail wraps NAME in a Tell tag; Lifestone writes the plain name (the tags are S06's).

**The retail quirks flag** `--retail-chat-commands` (`UiRetailGlitches.ChatCommands`, part of `--retail-ui-glitches`): G1 the focus rows 7 to 12 test the allegiance listen option and send the allegiance chat type (`OnChatCommand`'s shared tail), G2 the spam line says 0 seconds, G3 a failing command prints the 0x26 line after its own, G4 the squelch tab's squelch buttons read enabled with an empty name after a refresh, G5 the squelch list stops at the first empty entry, G6 `/notell` with a stray word squelches tells, G7 `/squelch` with no target (no name, or `-reply` before any tell) still sends ModifyCharacterSquelch or ModifyAccountSquelch with an empty name after its line (`ProcessSquelchArgs` returns true), G8 `PublicChat`'s rounds go on from the `<` pass's place, so a line's `*word*` poses after a round's first are skipped up to the next `<...>` (the poses, above), G9 `/framerate`'s flag is the process's while the display is made again at each world entry, so after a new entry the first `/framerate` only clears the flag, G10 `/render` reads its option from the second word (`HandleRenderOption` reads `argv[1]` of the words after the command), so `/render radius 10` changes nothing and `/render x radius 10` sets the radius, G11 `/saveui` and `/loadui` count the name's terminator against 16, so a 16-character name is refused although the line allows it. Each is fixed by default.

**The talk-focus menu** (retail has no channel tabs). The popup menu 0x10000014 holds one row per focus in retail's order (`gmMainChatUI::InitTalkFocusMenu`, 11.6096 0x004CE8C0): a squelch row, then Monarch
(5), Selected (2), Patron (4), All (1), Vassals (6), Fellows (3), Allegiance (7), General (8), Trade (9), LFG (10), Roleplay (11), Society (12), Olthoi (13); the focus is in each row's property 0x1000000B and the
texts are `ID_Chat_*` of the game string table. All is local Talk. Selected sends plain text as a tell to the last speakable target (`OnChatCommand` case 2: `Event_TalkDirect` to `GetLastSpeakableTarget`). Retail sets that target in `gmMainChatUI::RecvNotice_SelectionChanged` (0x004CECC0): the selected object whose item type is creature (`PublicWeenieDesc::IsTalkable`, item type 0x10) and that is not the player; it stays the target when the selection moves on. `GameChat.SelectedProvider` (`Func<uint>`, as `GameSelection`'s) feeds it each Update and each Submit. Retail sends nothing when there is no target (its Selected row is disabled); Lifestone says "you must select a creature to tell first". S05: the channel rows send (Fellows, Patron, Monarch and Vassals their group channel; Allegiance to Society their room; Olthoi the Olthoi room), and `ChatTalkFocus` holds the rows' enables as `SetTalkFocusEnabled` (0x00589EB0) is driven: All always, Selected with a target, Fellows (S08) and Patron, Monarch, Vassals (S07) by `ChatTalkFocus.SetEnabled`, Allegiance by a nonzero allegiance room, General to Society by TurbineChat and the room's listen option (`EnableChatTalkFocuses` 0x0056F400), Olthoi by `IsOlthoi` (the chat rooms, above). `GameChat.RefreshFocusRows` puts each row in state 1 or 13 (`ResetAllTalkFocusMenuButtons` 0x004CE110) on the rooms and option notices, and falls back to All when the current focus is disabled (`EnableSelection` 0x004CED10); a disabled row is ignored when chosen (`HandleSelection` 0x004CE1B0). When the rooms arrive with a nonzero allegiance room and the player chose Allegiance before, it is the focus again (`Handle_Communication__Recv_ChatRoomTracker` 0x0056F2A0). The allegiance tab drives the Patron, Monarch and Vassals rows (section 23.18.1); the Fellows row stays disabled until the fellowship tab drives it, and until any tab drives a group row `TODO(s05-focus-group-rows-s07-s08)` is logged once. The squelch row toggles the speakable target's squelch (`ToggleSquelchOnCurrentSpeakableTarget` 0x004CDEA0: ModifyCharacterSquelch by id and name, all types, the opposite of `IsSquelched(id, "", 1)`, so a target squelched for one type only is squelched for all). Not built: the Selected and squelch rows' text swap with the target's name and the chat button's text (`TODO(g4-chat-focus-row)`; the button text element is not found in the main chat's layout yet), and `UseTime`'s once-a-second radar-radius rule. The reply key and the history keys are unchanged (S06).

**Overlap with the vitals.** The spew rows are drawn at the box's top (y 20 to 91 at 1920x1080), and the stacked vitals window (880,0)-(1039,57) draws over the first rows; with several rows the lower ones show below it. The layout's own anchors put them there (the window at (735,20) and the vitals at (880,0), both from the layout's data; the vitals' saved place, which retail applies over the layout, is not built: `TODO(g4-vitals-place)`), so the overlap is retail's and stays (g3a). At 800x600 (review R18) the spew box is (175,20)-(624,91) and the stacked vitals (320,0)-(479,57): the same overlap of the box's first rows, nothing else touches (the radar starts at x 680, the main chat ends at x 409 and the toolbar starts at x 490); it is the layout's own, checked by `At_800_by_600_the_chat_and_the_toolbar_leave_a_gap_and_the_vitals_cover_the_first_rows_of_the_spew_box_as_the_layout_has_it`. The ghost glyphs the g2 review frame showed where rows moved are fixed (21.3).

**Checks.** `--play-checks` (3 new, 61): the spew box shows the portal-space notice while the tunnel plays and no chat window does; a stand-in speech line reaches the main chat (`StandInVisit.Speech`); a typed line is
sent as Talk and answered ("You say, ..."). Review frame of a `--play-frames` run: `03-shell-spew-and-chat.png` (the check posts four spew notices for it). `--retail-ui-checks`: the placeholder note
no longer names the chat. Client tests: `GameChatTests` (13) and one stand-in test.

#### 21.2.1 The floating chats, the fade, time stamps, text tags and the chat keys

Code: `Client/RetailUi/Chat/` (`UiChatWindowElement`, `GameChatWindow.Keys.cs`, `GameChatWindow.Fade.cs`, `ChatEntryRules`, `ChatTextTags`, `ChatWindowSettings`), `Text/UiTextTag.cs`, `GameChat`'s delivery path.
Tests: `ChatWindowRulesTests`, `GameChatWindowsTests`, `UiTextTagTests`. Addresses are 11.6096.

**The windows** are the element classes 0x10000050 (`gmFloatyMainChatUI`, the main chat 0x10000601, window id 8) and 0x10000040 (`gmFloatyChatUI`, floating chats 0x10000505 and 0x1000050E to 0x10000510,
window ids 2 to 5), both `UiChatWindowElement`: their input actions reach the `GameChatWindow` over them first (`ChatInterface::OnAction` 0x004F62F0, `OnChildAction` 0x004F61F0). Each window owns its surface (0xCD), as its log does.

**Opening and closing.** The main chat's buttons 0x10000522 to 0x10000525 fire the floating chats' toggle actions 0x10000114 to 0x10000117 (their click action, property 0x12), which the floaties hear as their
visibility toggle (0x57, type 1); Alt+1 to Alt+4 fire the same actions through map 0x10000009 (it must stay registered in the world: S04). This path existed before S06: a click on the button already opened
its window (the gap review's "never opened" was not so; `GameChatWindowsTests` pins it). S06 adds what lacked: the button follows its window (state 6 shown, 1 hidden: `gmMainChatUI::RecvNotice_SetPanelVisibility`
0x004CD9F0), the floaty's close button 0x1000052A hides it (`gmFloatyChatUI::ListenToElementMessage` 0x004CEFA0), its title text 0x100004D9 (`SetWindowTitle` 0x004CF710; set by S05's `/title` through
`GameChat.SetWindowTitle`), and the visibility and title are kept for the next entry.

**Persistence (a documented deviation).** Retail keeps each window's mask, place, visibility and title and the two opacities in the character's gameplay options on the server (`PlayerModule::GetChatOptionStructure`
0x005D6450); Lifestone does not encode that archive (`TODO(m5-options-block-gameplayoptions)`), so as D33 keeps the masks in the layout file (`LS-CHATMASK`), the opacities, the floaties' visibility and their
titles go to `LS-CHAT-<world>-<character>.txt` through the same store (`OPACITY <default> <active>`, `SHOWN <TAG> 0|1`, `TITLE <TAG> <text>`), read once at the world entry in `UpdateFromPlayerModule`'s order and
written at every change. The Chat tab's changes reach the windows at once; its Apply writes the opacities to that file and the masks to the layout file (`GameChat.CommitOptions`, `GameChat.MasksApplied`). Until then every other write of the two files (the log off, the world exit, a size change, a floating chat shown, hidden or titled) keeps the applied values (`GameChatWindow.KeptTextTypeMask`, `ChatWindowSettings.Opacities`).

**The fade** (`ChatInterface::ListenToGlobalMessage` 0x004F44A0): a window is active while the mouse is over it or its entry has the focus; its opacity moves toward the active opacity (active) or the default one
(idle) by 0.05 of the gap between them each frame (the 11.4186 decompile's float 0.050000001), and stops there. The step is per frame, as retail's. The main chat starts at 1.0/1.0 (`gmMainChatUI::gmMainChatUI`
0x004CDD60), the floaties at 0.5 idle and 1.0 active (`ChatInterface::ChatInterface` 0x004F51B0, D55); each move of a Chat tab slider sets its own opacity on every window and leaves the other (`GameChat.ShowDefaultOpacity` and `ShowActiveOpacity`, as `gmFloatyMainChatUI::RecvNotice_GameplayOptionChanged` 0x004D31D0 calls `SetDefaultOpacity` or `SetActiveOpacity` alone): the main chat's idle 1.0 changes only when the default slider moves or the active one goes below it (`SetActiveOpacity` lowers a higher default, and a later raise leaves it lowered, as retail's). The opacity is the window's own surface's alpha
(`UISurfaceObject::SetMaterialOpacity` 0x00695040), so the log, which has its own surface, stays opaque. Retail glitch: only the main chat hears new opacities at once (the floaties at the next world entry;
`gmFloatyMainChatUI::RecvNotice_GameplayOptionChanged` 0x004D31D0); Lifestone gives every window them at once, and `--retail-chat-floaty-opacity` restores retail.

**Time stamps** (`ClientSystem::AddTextToScroll` 0x005649F0): with Display Time Stamps on (options word 2, bit 0x40; `PlayerModule::DisplayTimeStamps` 0x005D4A00), every line but type 26 starts with the local
time as `%#H:%M:%S ` ("9:05:03 ") in text type 12's colour. One path delivers every line (`GameChat.Deliver`: the language filter hook first, S23's, then the stamp); type 26 reaches the spew box and every chat
window whose mask has bit 26 (the Chat tab's Error filter; no default mask has it), and a destination window id sends a line to that window alone (`RecvNotice_DisplayFinalStringInfo` 0x004F52A0).
A string-table notice is resolved first when a language filter is set, so the filter reads it too. Each line is stamped once, at its arrival: the lines a new shell replays carry the time they arrived
(`ChatLine.Time`), not the time the shell was made. `GameChat.ClearChatBuffer` is retail's clear notice (0x004F3BC0) for S05's `/clear`: it empties the log and leaves the new-text indicator as it was.

**What a typed line does** (`ClientCommunicationSystem::OnChatCommand` 0x005821A0): a `/` or `@` line is a command (`DoCommand` takes both; `ChatCommands.Run`, and a command the client does not know goes on
to the server as an `@` line); plain text from the main chat (window 1 or 8) follows the talk focus, and plain text from a floating chat is always public speech.

**Text tags** (`UIElement_Text::InqGlyphs` 0x00469130). Retail composes speech and tell lines in the client (`Handle_Communication__HearSpeech` 0x00572070, `HearDirectSpeech` 0x00572370): a player's name
(id 0x50000001 to 0x6FFFFFFF) is written `<Tell:IIDString:<id>:<name>>name<\Tell>`; ACE writes no tag. Every text element parses tags as retail's scan does: a candidate from `<` to the next `>` is a start tag
when `TextTagFactory::MakeTag` (0x00478880) takes it (the type and format names are EnumMapper 0x18's, read from the dats: 0x10000001 Tell; 1 DID, 2 IID, 3 IIDEnum, 4 IIDString); with a tag open, the next
candidate closes it whatever it says. After a tag, the next character is drawn without the `<` test (retail's index arithmetic), so a tag written right after another shows as text. An id is read as
`wcstoul` with base 0 reads it (`PSUtils::is_uint32` 0x00478BD0: decimal, `0x` hex or leading-0 octal, the whole text, within 32 bits). Tags draw nothing; the glyphs between carry the tag, and a Tell tag's take
the tag colour. `UiTextElement.PreParsedText` rebuilds the tags around their glyphs (`GetPreParsedText` 0x004668A0, `GlyphList::InqText` 0x00473920; `TextTag::BuildStartTag` 0x004793E0 writes
`<Type:Format:0x%08X:name>` and `BuildEndTag` 0x00479590 `<\Type>`): the entry sends and keeps that. An IIDEnum tag (`TextTag_IIDEnum::ParseStartTag` 0x00479030) is
`<Type:IIDEnum:<id>:<enum name>>`: the id up to the first `:`, then a name EnumMapper 0x18 knows (`UiTextTag.Enum`); it is rebuilt with the id in hex and the enum's name (`BuildStartTagData` 0x00478F90),
or not at all for the enum 0. A click on a tagged glyph raises `UiElementManager.TextTagClicked` (`TextTag_IIDString::HandleClick` 0x00478C40); the main chat starts a tell to the name
(`@tell <name>, `) unless its entry has the focus (`gmMainChatUI::RecvNotice_TextTag_IIDStringClick` 0x004CDA80). A click on a DID, IID or IIDEnum tag sends a notice
retail has no listener for (`ECM_UI::SendNotice_TextTag_DIDClick` 0x00693620, `IIDClick` 0x00693670, `IIDEnumClick` 0x006936C0), so nothing happens; the first of each format is noted once in the log.
**Olthoi speech** (`ChatOlthoi`; `HearSpeech`, `HearDirectSpeech` and `HearEmote` 0x0057D9B0): a speech, tell or emote from someone else whose name has no `^` (ACE's mark for words never swapped) and whose
side of the Olthoi line (a `&` in the name, ACE's Olthoi mark) differs from the player's (`IsOlthoi`) shows as "Name line", untagged, in the line's own type, unless the player has NoOlthoiTalk (PropertyBool
0x81). The line is rolled from ten (`Random::RollDice(1, 10)`; `GetRandomOlthoiText` 0x00682710 for an Olthoi speaker, `GetRandomHumanText` 0x00682870 for a human heard by an Olthoi): they are literals of
the exe, read from the user's own `acclient.exe` beside the dats (`RetailExeText.OlthoiSpeechLines`, `HumanSpeechLines`: the addresses only), and without them the words stay, said once. A soul emote is never
swapped (`HearSoulEmote` adds the `^`), nor is ranged speech (`HearRangedSpeech` 0x0056F300 hands it to `HandleRangedTalkEvent` 0x0058AD90, which tests the squelch and the range only). A
swapped tell does not set the last teller; one that keeps its words for want of the exe's lines does. Tests: `ChatOlthoiTests`, `ChatTextShellTests`. Retail glitch: the tags are parsed in the whole composed line, so a player's message can carry a
working link or hide text shaped like a tag; Lifestone parses the client-written head only and draws the message as written, and `--retail-chat-message-tags` restores retail.

**The keys.** The main chat registers map 0x1000000D at 3010 (above the focused entry) and map 0x1000000A at 1000 (`gmMainChatUI::PostInit` 0x004CEDA0); the floaties neither. Tab (Enter/Exit Chat Mode,
0x10000024) toggles the entry's focus; Enter (Begin Chat Mode, 0x10000023) focuses it and selects its text. In the focused entry, taken before the entry edits: Enter sends and leaves chat mode unless Stay in Chat
Mode is on (options word 1, bit 0x800; `HandleEnterKey` 0x004F5F30; ACE's default word has it off, so by default the keys move the character again after a line is sent: retail's, not a Lifestone change);
Ctrl+Home and Ctrl+End and Page Up and Down move the log; Up and Down walk the history (`SelectCommandFromHistory` 0x004F4690: Down past the last line clears the entry); Escape leaves. Unbound by default (S03's
keyboard window binds them): Reply, Monarch-Reply and Patron-Reply (the assisted tell `ID_AssistedTell` with the last teller, @monarch or @patron speaker; the last two are the speakers of the received @monarch and @patron channel lines, `ChatCommands.NoteReceived`; with no speaker yet the key does nothing,
as Reply with no teller), Start Command (`/`) and Tell to Selected (a selected player). A typed space turns `/r `, `/rp `, `/reply ` (and `@`), `/mr ` and `/pr ` into `@tell <name>, `
(`HandleTextReplacements` 0x004F5D30). The `@tell` line is a command like `/tell`, so it sends a Tell (ACE has no `tell` command of its own).

**Checks** (`PlayChecks.PanelS06.cs`, run by the lead on the stand-in): the floaty button and close, Alt+1, the masks, the tell link through the mouse path, time stamps, Enter and Tab, Enter sends and leaves,
Up recalls, the Chat tab's filter, the fade. Review frame `chat-windows` (`PanelFramesPlan.ChatWindowsFrame`): floating chat 1 over the main chat with the tagged line and a stamped line. PLACEHOLDER: the
speaker is the stand-in's "Stand-in Player Speaker" (0x50000F06, `StandInServer.Say`, `TellPlayer`), no real player.

### 21.3 Spew ghost and the vitals (g3a)

**The ghost** (`TODO(g4-spew-ghost)`, closed). The spew box (0x10000046) is a window with a surface of its own and no art: its rows are bare glyphs over a transparent surface. `UIRegion::DrawHere` (11.6096 0x006A08B0) erases a region's
dirty pieces only when the element's property 0x51 (`ElementShouldEraseBackground`) is set (`UIRegion::EraseSelf` 0x0069FFE0), and the layout sets it on neither the window nor its list, so a repaint blended the new glyphs over the old
(rows that moved or were replaced). `GameSpewBox` now sets the flag on its window (`UiElement.SetShouldEraseBackground`, `UIRegion::SetShouldEraseBackground` 11.6096 0x00464A80), so each dirty piece is cleared to transparent first. The compositor stays
exactly retail's (existing tests pin that a non-erasing element's pixels stay). Retail's own mechanism is not found: `gmSpewBoxUI::PostInit` (11.6096 0x004D6710) makes two virtual calls after `UIElement::PostInit` (slot 2 with 1 is `SetVisible`, the
slot `gmFloatyVitalsUI::UpdateFromPlayerModule` calls with its window's visibility; slot 22 with 0 is probably the click-through the box already has), neither an erase, so why retail does not ghost is open (`TODO(g4-erase-exe)`). The test
(`GameSpewGhostTests`) plays four notices into the real shell and compares the incrementally painted surfaces with the same scene painted whole; it failed before the fix, at a pixel inside the spew box's surface.

**The shell root erases too** (G7 ghost fix). The same class of ghost showed on the root itself: the tools panel (0x7F000100, a child of the shell's root 0x10000495 with no surface of its own) stayed painted after F7 closed it, though `IsOpen` and `IsShown` were false. The root has no art (g1 cleared its backdrop, §21.1) and does not erase, so hiding a child dirtied its box (`UIRegion::SetVisible` calls `MakeRootDirtyHere`, which was right) and the compositor repainted that box over the old pixels: the hidden child draws nothing, and nothing cleared the piece. The inspector, a root of its own, never ghosted. `GamePlayScreen` now sets `SetShouldEraseBackground(true)` on the root, so each dirty piece is cleared to transparent and the visible children are drawn again over it; the compositor is untouched (the tests that pin a non-erasing opaque surface stay green). Floating windows parented to the root that paint into its surface (the tools panel; any later one) are covered; the panel host, the options and character pages (inside the host) and the floating chats did not ghost before the fix (the test showed no difference; why was not traced), and `ShellHideGhostTests` checks all of them against a whole paint. The retail cause stays open (`TODO(g4-erase-exe)`).

**The vitals** (D16; `GameVitals`, `VitalsWindow`; `gmVitalsUI`, 11.6096 0x004C0AB0). Each floaty window (stacked 0x100005FA, side by side 0x100006D5) holds the meters 0x100000E6 (health), 0x100000EC (stamina), 0x100000EE (mana) and the labels
0x100000EB, 0x100000ED, 0x100000EF. `Update` sets each meter's position (property 0x69 directly: retail's `Update` does not use the smooth goal 0x66, so there is no smoothing) to current over maximum and its label to the string
`ID_Vitals_VitalBarLabel` (table enum 0x10000001; it renders as "cur/max") with the variables `ID_Cur_0` and `ID_Max_0` (the hashes of "CUR" and "MAX"; the research's names `Cur_0` and `Max_0` are the globals' names, not the variables'). It does
nothing until the PlayerDescription has arrived, and runs for every `QualitiesChanged` (`OnQualityChanged` 0x004C0E70, `RecvNotice_PlayerDescReceived` 0x004C0E80); both windows update, the hidden one too. A vital's maximum is
`PlayerQualities.TryGetVitalLevels`, retail's `CACQualities::InqAttribute2nd` (11.6096 0x005927F0 / 0x00592D20): the vital's start and ranks plus the secondary-attribute formula (health half of Endurance, rounded up as char gen's `HealthOf` does; stamina Endurance; mana Self) over the attributes **with their enchantments applied** (`InqAttribute2ndBaseLevel` 0x00592A20 asks `InqAttribute` with `raw` false), plus PropertyInt 379 (`0x17B`) for health, and then the enchantment registry's modifiers for the vital itself. Checked against a live ACE: a fresh level-1 test character (Endurance and Self 55, vital ranks 0) has currents 28, 55, 55 at login, which is the formula with no enchantments; the live gate's buffed one (raw attributes 55, currents 50, 100, 100) is the formula over Endurance and Self enchanted to 100. The current value is not enchanted.

**Enchantments** (`EnchantmentRules`; `PlayerQualities.Enchantments` keeps the description's registry in wire order: multiplicative, additive, cooldown, vitae). The rule is `CEnchantmentRegistry::EnchantAttribute` (11.6096 0x005953E0) and `EnchantAttribute2nd` (0x005954E0): the multiplicative list, then the additive list, are culled for the stat (`CullEnchantmentsFromList` 0x005952E0: the type has the kind's bit, attribute 0x1 or secondary attribute 0x2, and names several stats (0x2000) or its key equals the stat's); the culled ones duel by spell category (`CEnchantmentRegistry::Duel` 0x00595120, `Enchantment::Duel` 0x005CBC10: the higher power level stays, at equal power the one that started later), so layered duplicates of one spell and two spells of one category count once; the survivors apply in order (`Enchantment::Enchant` 0x005CBC40: additive adds, else multiplicative multiplies); the vitae applies first to a secondary attribute; the result is kept at 1 or at the floor (attribute 10, secondary attribute 5; the base decides which) and rounded half up. Client tests (`EnchantmentRulesTests`): the category rule with layered duplicates and two categories, additive and multiplicative order, ties, the vitae, and a vital at 28 with a +22 buff = 50. The messages that change the registry after the description are decoded and applied (M3 1.2 s1; `TODO(g4-enchantment-updates)` is closed), so a buff cast or ended in the world shows at once. Closed in M3 2.2: `TODO(g4-quality-filter)` (a1: the portal's per-vital enchantable table, 0x1000000C, is read from the dat as the quality filter 0x0E010001 and applied in `EnchantAttribute2nd`, §23.2) and `TODO(g4-enchantment-affects-skills)` (a2: `EnchantmentRules.AffectsKey` matches the attack and defence skill groups by the type bits 0x10000 and 0x20000 and the skill lists of `Enchantment::AffectsAttackSkills` and `AffectsDefenseSkills`, §23.2). A zero maximum shows an empty meter where retail would divide by it. The registry's start time is the wire's start time plus the arrival time (`Enchantment::UnPack` 0x005CBF70 adds the clock); the duel compares those. A timed enchantment replaces the timed entry of the same spell at any layer (`AttemptToReplaceSpellInList` 0x00594B70). Retail prints the expiry line itself, in the client (`NotifyOfEnchantmentRemoval` 0x00569460: " penalty" for the vitae, spells below 0x8000, and 02C3 and 02C5 only); Lifestone carries `EnchantmentChanged.Notify` and leaves the line to a layer with the spell table.

**The window choice.** `UpdateFromPlayerModule` of each wrapper (stacked 0x004CFD50, side 0x004D15C0) shows its own window by `PlayerModule::SideBySideVitals` (0x005D4070: bit 21, 0x200000, of `PlayerModule::options_`): the stacked window when
the bit is clear, the side-by-side window when it is set. `options_` is the PlayerDescription's first options word (`PlayerDescriptionMsg.Options1`, now kept as `PlayerQualities.CharacterOptions1`). Until the description arrives the stacked window shows.
The choice is logged (info, once per window: "the character's options 0x... choose the stacked (0x100005FA) window"). **What ACE stores:** ACE's default `CharacterOptions1` for a new character is 0x50C4A54A (the value the net project's wire writers
already use), whose bit 21 is clear, so a character that never changed the option gets the stacked window; the stand-in uses that default (`StandInPlayerStats.AceDefaultOptions1`). What a test character has stored shows in the log line at login.
Not built (`TODO(g4-vitals-place)`): each window's saved place and size (options 0x10000080 to 0x10000089). The lock state (`UpdateLockedStatus`) is built: section 21.4.

**The reducer's vital key.** A PrivateUpdateAttribute2ndLevel names the vital by its current's secondary attribute (2 health, 4 stamina, 6 mana, the ids `gmVitalsUI::Update` reads the current value by); the state keeps a vital under its maximum's
id (1, 3, 5: the description's and PrivateUpdateVital's key). The reducer now maps 2, 4 and 6 to 1, 3 and 5, so a current update reaches the record the meters read (it had been stored under a key nothing read).

**The stand-in.** `StandInVisit.Stats` (`StandInPlayerStats`, on by default) sends a PlayerDescription as the player is created: Endurance 120, Self 100, health ranks 5, so health 52 of 65, stamina 120 of 120, mana 75 of 100 (Lifestone-authored
placeholders). `StandInVisit.VitalUpdates` sends current-value updates after the unhide; `--play-checks` sets health to 41.

**Checks.** Client tests (`GameVitalsTests` 5, `GameSpewGhostTests` 1): the option bit and ACE's default, the maximum's formula, the meters and labels from a scripted description and a vital update (and skipped until known), both values of the option
choosing the window. `--play-checks` (2 new, 63): the vitals at the stand-in's values in the stacked window with no update yet; the health update to 41 of 65 on the meter and the label. `--retail-ui-checks` (67): the placeholder note no longer names
the vitals. Review frame (gitignored, `--play-frames` run at 1920x1080): `cache/g4-frames/g3a/03-shell-spew-and-chat.png`.

### 21.4 The radar (g3b)

**The window.** 0x100006D2 is class 0x10000010 (`gmRadarUI`, registered by `gmRadarUI::Register`, 11.6096 0x004D97E0): a 120x140 window that owns its surface, with the ring art and the cone (field 0x1000003F, 120x120), the
four compass tokens (fields 0x10000040 north, 0x10000041 east, 0x10000042 south, 0x10000043 west), the lock button 0x10000619 (top left), the drag button 0x100006A3 (the move handle, top right: hidden by `PostInit` 0x004DA990 and
shown by `UpdateLockedStatus` while the UI is not locked) and the coordinates strip, text 0x1000003E (property 0x10000036; the container 0x10000035 and the X and Y texts 0x10000037 and 0x10000038 are absent from the end-of-retail
layout). `PostInit` makes the radar mouse-visible (`UIElement::SetMouseVisible` 0x00461F10), so a click anywhere on it is the radar's and never reaches the world. Its properties:
radius 50 (0x1000002D) and the centre struct (0x1000002E: 0x1000002F = 60, 0x10000030 = 60). Blips are not images: retail draws single pixels into the surface. `UiRadarElement` is the class; the compositor gained one hook,
`IUiRegionView.DrawOverChildren`, called after a region's children (`gmRadarUI::DrawChildren` 0x004DA380 draws the children, then `DrawObjects`, then the marker). `GameRadar` (`Client/RetailUi/Radar/`, `GamePlayScreen.RadarUi`)
is the behaviour; `RadarRules`, `RadarPalette` and `RadarShapes` hold retail's rules with no UI in them.

**Update.** `UseTime` (0x004DA500): every **0.025 s** of the UI clock (D55 read, docs/research/retail-addresses-m2.md section 1.6; the next due time is the current time plus the interval), and only with the player present, it sets the
range (`CPlayerSystem::GetRadarRadius` 0x0055E5A0: **75 m** when the player's cell is a land cell, **25 m** otherwise), turns the compass tokens (`UpdateCompassTokens` 0x004D9CC0: when the heading changed, each token goes to
(sin a * orbit + centre x, cos a * orbit + centre y) less half its size, a = heading in radians plus 180, 90, 0 and 270 degrees for north, east, south, west; the orbit is the distance from the centre to the token's centre in the
layout; so the radar is player-up and the letters rotate), collects the blips and marks the radar dirty (retail marks it on every update; `GameRadar` only when a blip, the heading's tokens or the selection changed, which paints the same
pixels). The player's position is the session's last server position, or the live physics body's when the play mode gives it (`PlayMode`).

**Which objects.** `AddObject` (0x004DA660) tracks an object that is not the player, is not hidden from the UI (object description bit 0x80), has a radar behaviour of 2, 3 or 4 (`InqShowableOnRadar` 0x0058D080; a description
that sent none has 0 and is never shown) and has a shape. `DrawObjects` (0x004D9FE0) then drops one with no position, farther than the range less one metre (a squared test, "greater or equal" drops it) or landing outside the
radar's pixel square. The pixel: the object's position in the player's frame (`SmartBox::convert_to_player_space` 0x00452DE0, x right, y forward), x = (int)(x * radius / range + centre x), y = (int)(centre y - y * radius / range):
50 / 75 pixels a metre outdoors, 2 indoors. **Intensity:** 1.0 when the object is under 5 m above or below the player, else 0.65 (red, green and blue scaled as floats, alpha kept). The selected object's blip also gets `DrawSelected`
(0x004D8C40).

**Shapes** (offsets from the blip's pixel; `GetBlipShape` 0x004D87C0 gives the shape, the draw routines at 0x004D8890-0x004D90D0 the pixels): cross (4) = the point and its four edges, for everything but the cases below; X (3) = the point and the four
diagonals, when both the object and the player are player killers (or both PK-Lite); hollow (2) = the eight neighbours without the point, an allegiance member; triangle (5) = the point and the three pixels under it, a fellowship's
leader; inverted triangle (6) = the point and the three over it, a fellowship's member; point (1) and X-in-box (7, hollow plus four pixels at 2,2) are never returned. The selection mark is a square outline 7 pixels across (four bars,
20 pixels). The player's own marker is bright green: the centre, its four edges and the four pixels two out (a plus with a two-pixel arm), drawn last.

**Colours** (`GetBlipColor` 0x004D8350; the floats are 11.6096's, read with D55): a hidden object is white; a server blip-colour byte 1 to 10 picks blue, gold, white, purple, red, pink, green, yellow, cyan or bright green (any other
non-zero byte is the default white); else a portal is purple, a vendor yellow, an attackable creature that is not a player gold, any other non-player white; a player is white, cyan for an admin (unless a hidden admin), red for a player killer,
pink for PK-Lite, gold for a free-PK; a fellowship's leader and members are bright green over all that. So NPCs and life stones have no colour of their own in the client: the server sends their byte (ACE sets yellow for NPCs, blue for life
stones). The bits are the PublicWeenieDesc's (the names ACE gives them are the same); `WorldObject` offers them as plain values (`DescriptionFlags`, `ItemType`, `RadarBlipColor`, `RadarBehavior`) because the retail UI may not name the net layer.

**Under the mouse** (`DrawObjects` 0x004D9FE0, `ListenToElementMessage` 0x004D8210). Each update walks the drawn blips in list order and picks the one nearest the mouse whose squared pixel distance is at most **0x24 (6 pixels)**; a
tie keeps the earlier. The pick names the radar's tooltip with `GetObjectNameWide` and `NAME_APPROPRIATE` (`ACCWeenieObject::GetObjectName` 0x0058F510, `RetailObjectName`, section 23.5: the plural of a stack, the material in front,
a hidden admin's leading '+' dropped). The pick also switches the radar's tooltips on (property 0x4B, which `UIElement::MouseHover` 0x00462600 needs); no pick clears both. The tooltip is the engine's
(element 0x10000395 of layout 0x21000041, the hover delay, 10 s); the option `ShowTooltips` does not gate it (only the world's hover name reads it). A click (any button: `UIElement::MouseUp` sends 0x19 for each) on the radar selects the
object under the mouse (`ACCWeenieObject::SetSelectedObject` 0x0058D110, through the play mode's selection, `GameSelection.SelectRequester`); a click on an empty part neither selects nor clears.

**Coordinates** (`UpdateCoordinates` 0x004D98E0, each update once the description is known). With the option `CoordinatesOnRadar` (word 1, 0x400000, on in ACE's default word, now honoured) and the player outdoors
(`CPlayerSystem::InqPlayerCoords` 0x00560E00, `JournalRules.TryGetMapLocation`) the strip shows `"%.1f%s,%.1f%s"` of north-south then east-west, with no space after the comma (`42.1N,33.6E`; exactly zero has no letter); indoors, or with
the option off, it hides. The text is rewritten only when the coordinates change. Before the description the strip is as the layout made it (shown, empty).

**The lock** (`PlayerModule::LockUI` 0x005D4330: options word 2 bit **0x01000000**, off in retail's and ACE's default word 2; `GameWindowLocks`, `WindowLockRules`, `PanelControllers.WindowLocks`). The radar's lock button toggles it
(`SetLockUI` 0x005D4340, then global message 13, `UiGlobalMessageIds.LockUiChanged`); the `@lockui` command (`ClientCommunicationSystem::DoLockUI` 0x00571180) calls the same `GameWindowLocks.ToggleLock` (the shell sets `ChatCommands.UiLock`, section 21.2). At the description and on each change
every lockable window runs its `UpdateLockedStatus`: locked, the eight drag and resize bars hide and the eight plain "locked" borders that share their boxes show; unlocked, the other way round. The windows: the main chat
(`gmFloatyMainChatUI` 0x10000601), the examine window, the stacked and the side-by-side vitals, the environment panel, the panel host, the toolbar, the indicators, the power bar, the combat floaty (each class's `PostInit` and
`UpdateLockedStatus`, listed in `WindowLockRules.Windows` and pinned to the layout by `GameWindowLocksTests`), and the SmartBox, whose eight resize bars hide and which has no locked set. The radar: the lock button takes state 0x10000063
(locked, image 0x060074B7) or 0x10000064 (unlocked, 0x060074B8) and the move handle hides or shows. The four floating chats (`gmFloatyChatUI`) never register for the lock (`PostInit` 0x004CEF70), so they stay movable, as in retail. The lock
button shows nothing before the description (its base state has no media) and blinks out while held (its pressed state 3 has a sound and no image), both retail's art. The lock is sent alone at once, as retail sends it (GameAction 0x0005 {0x33, value},
`CPlayerModule::OnChanged` 0x0059B8F0; `GameOptions.TrySet`, section 21.8). A toggle before the description is sent as well, as retail's: `gmRadarUI::ListenToElementMessage` (0x004D8210) sets the lock whenever a player system exists, the single option carries no
word, and ACE's `GameActionSetSingleCharacterOption` has no world guard; the windows follow it at once, as each window's `UpdateLockedStatus` reads `PlayerModule::LockUI` with no test of the description (`gmRadarUI::UpdateLockedStatus` 0x004D82E0), and again at the description, whose words replace the model's. A toggle the send refuses puts the lock button's look back (its pressed state has no image). A window or border the layout lacks is `TODO(s18-window-lock-layout)`. `gmRadarUI::MoveTo` (0x004D8E00) keeps the radar inside the screen.

**Fixed glitches** (each flag part of `--retail-ui-glitches`): `--retail-radar-coordinates` (retail's last written pair starts at 0.0, 0.0, constructor 0x004D9400, so a first cell reading exactly 0.0, 0.0, global column and row 1019,
leaves the strip empty until the player crosses a cell; Lifestone writes the first always); `--retail-radar-tooltip` (retail sets the name of each nearer blip in turn, so two blips of different names under the mouse close and reopen the
tooltip every update; Lifestone sets the final pick's name once); `--retail-radar-blank-pick` (retail picks before `DrawBlip` 0x004D9690 reads `ClientUISystem::m_bRadarBlank`, so a blanked radar still names and selects its hidden blips;
Lifestone picks nothing while `GameRadar.Blank`); `--retail-radar-lock-press` (the lock button's resolved states are 3, 0x10000063 and 0x10000064 only, with no Normal, so a press released off the button leaves it in the imageless pressed
state until the lock next changes, `UIElement_Button::UpdateState_` 0x004720B0; Lifestone puts the lock's look back). Not flagged: retail's list order churns on a removal (`RemoveObject` 0x004D8FF0 moves the last entry into the hole), ours is
the session's object order, which differs only for two names at exactly the same distance.

**Not built (named TODOs):** `g4-radar-creature-slot` (the creature test reads the ItemType where retail calls a virtual of the weenie object that was not read), `g4-radar-look` (`UpdateRadarLook`),
fellowship and allegiance (`IRadarRelations.None`: the session keeps neither). The "radar blank" client flag is `GameRadar.Blank` (nothing sets it).

**The stand-in.** Its objects now carry what the radar reads (`StandInObject.DescriptionFlags`, `BlipColor`; every one has behaviour 4, show always, and a portal the portal bit; placeholders, the stand-in's weenies carry no data). The
play checks' visit adds five far objects south of the player (a creature, a vendor, a life stone, a player killer, a player) so the radar shows every colour.

**Checks.** Client tests (32: `RadarRulesTests` 26, `GameRadarTests` 6 with dats, and the placeholder-note tests changed): the range outdoors and indoors, the cut at the range less one metre, the pixel of a blip for headings 0 and 90 and across
a landblock seam, the intensity, the colour and shape of an NPC, creature, portal, life stone, vendor, player, player killer, PK-Lite, admin and fellowship members, the shapes' pixels, the palette, the window, the compass tokens at heading 90, the
selection mark, the surface's pixels, and the 25 ms interval. `--play-checks` (1 new, 64): the stand-in portal's blip is a purple cross two pixels left of the centre (and the guard's gold one two pixels right). Review frame (gitignored, `LIFESTONE_PLAY_FRAMES` run at
1920x1080): `cache/g4-frames/g3b/03-shell-spew-and-chat.png`, and the radar at 4x: `04-radar-4x.png`. The mouse, the coordinates and the lock: `RadarRulesTests` (the pick, the texts, the name rule), `GameRadarMouseTests` 13 and
`GameWindowLocksTests` 7 with dats (the tooltip opening and closing, a resting mouse, the near name once and the churn flag, the click with either button, the blank radar and its flag, the strip by the description, the cell and the option,
the 0.0 cell and its flag, the lock button's click and states, the radar kept on screen, the window table against the layout, the look from word 2, the toggle sent and stored by the stand-in with the vitals choice untouched, a locked
window that does not move, the press released off the button and its flag). `--play-checks` (10 rows, `PlayChecks.PanelS18.cs`, the lead runs them) with three frames in the `extra` folder: `radar-tooltip`, `windows-locked`,
`combat-box-tooltip`. The shell's frames now show the coordinates strip, the lock button and the move handle (retail's look).

### 21.5 The toolbar, the panel host and the indicators (g4)

**The panel host** (`GamePanelHost`, `Client/RetailUi/Panels/`; window 0x100005FF, `gmFloatyPanelUI`) has sixteen pages, children of the page frame 0x10000180. Each carries its panel id (property 0x10000029) and its toggle
action (0x57). `gmPanelUI::SetupChildren` (11.6096 0x004BD670) finds them and hides each; `gmPanelUI::PostInit` (0x004BDCA0) shows the window only when a panel is shown (`m_currentlyShownPanel`), so **the host is
hidden at login** (the layout shows every page stacked, which is why the earlier frames showed the last, a spellbook-like page). A page opens when a toolbar button (or a key) fires its action; retail's page then
toggles itself and tells the shell (`ListenToElementMessage` 0x004BD300, `RecvNotice_SetPanelVisibility` 0x004BD380, which `SetPanelVisibility` re-expresses: one page at a time, an overlay page remembering the page
below it, property 0x10000049). **Deviation:** Lifestone registers the host window for the pages' actions in the pages' place (`UnregisterElementForAllInputActions` on each page), because a tabbed page (a `UiPanel`)
shows itself again whenever it is hidden, so hiding a page that must not open looped without end. The host answers the action by the page's kind:

| Panel id: page | Element | Opened by | M2 (M3 2.2: the six Built pages are marked) |
|---|---|---|---|
| 7 inventory | 0x1000018B | toolbar 0x100001B1 (action 0x19) | **Built in M3 2.2** (§23.4, §23.5); in M2 NeedsGameplay: "Inventory, backpack and paperdoll" |
| 12 social | 0x1000018F | 0x10000197 (0x0D) | **Built** (§23.18: the allegiance tab, §23.18.1, the fellowship tab, §23.18.2, the friends tab, §23.18.3, and the squelch tab, §23.17); before, "Fellowship, allegiance and friends" ("Not in Lifestone M3") |
| 11 skill | 0x1000018E | 0x10000199 (0x13) | **Built in M3 2.2** (§23.2); in M2 "Skills and attributes" |
| 25 quest | 0x10000559 | 0x1000055A (0x10000127) | **Built by the quest page slices** (§23.14: contracts, journal, page list); until then "Contracts, journal and quests" ("Not in Lifestone M3") |
| 16 map | 0x1000018C | 0x1000019A (0x16), F10 | **Built** (§23.15: the map tab; §23.15.1: the house tab); until then "Map" ("Not in Lifestone M3") |
| 13 spell | 0x10000190 | 0x10000198 (0x10) | **Built in M3 2.2** (§23.6); in M2 "Spellbook and components" |
| 2 book, 4/5 effects, 1 abuse, 14 assistance, 15 vitae, 8 net, 9 game | 0x10000182, 0x10000184/5, 0x10000181, 0x10000189, 0x1000018A, 0x10000187, 0x10000188 | keys, the indicators' clicks | NeedsGameplay, named in `GamePanelHost.Pages`; **4, 5 and 15 Built in M3 2.2** (§23.3); **2 Built** (§23.19) |
| 10 options | 0x1000018D | 0x1000019B (0x1A) | hook for g6 (`SetPageHandler(10, ...)`); until then a logged `TODO(g6-options)`, no message |
| 3 character | 0x10000183 | key action 0x05, the burden indicator | hook for g6 (`SetPageHandler(3, ...)`, `TODO(g6-character-info)`) |

A NeedsGameplay page opens the retail message dialog ("Not in Lifestone M2: <panel>", `NotInM2`, §11), logged as a placeholder. The names are Lifestone's English; the pages' contents (spellbook, inventory, ...) are the
gameplay milestone's. The same action closes a page g6 has shown. g6 shows its page with `SetPanelVisibility(panelId, true)`.

**M3 2.2 (§23.1).** Opening a page now answers by what has a controller: a page with a `GamePanels` controller is Built (the host's handler shows it with `SetPanelVisibility`), and a page with none shows the retail message dialog "Not in Lifestone M3: <panel>" (`NotInM3`, §11), logged as a placeholder. Built by M3 2.2: pages 11, 4, 5, 15, 7 and 13; the options page (10) and character information (3) are Built by their g6 handlers; the rest are Built by their own sections (the quest page, 25, since §23.14, the map, 16, since §23.15, the social page, 12, since §23.17 and §23.18, the books page, 2, since §23.19, the abuse, assistance and link pages, 1, 14 and 8, since §23.23, and the mini-game page, 9, since §23.24), so no page answers "Not in Lifestone M3" now. The toolbar's Examine button answers it too; its four combat-mode buttons stopped answering it in M3 3.2 (§23.8).

**The toolbar** (`GameToolbar`, window 0x10000603, `gmFloatyToolbarUI`). The seven panel buttons (0x10000197 social, 0x10000198 spells, 0x10000199 skills, 0x1000055A quests, 0x1000019A map, 0x1000019B options, 0x100001B1
inventory) have no handler in retail: each is a button whose click action (property 0x12) is its page's toggle action, so they work through the host above. The action buttons are heard by `gmToolbarUI::ListenToElementMessage`
(0x004BFB20): the four combat-mode buttons 0x10000192-0x10000195 (`ToggleCombatMode`; the layout shows the one for the current mode), Examine 0x100001A5 (`ExamineObject` or a target mode) and Use 0x1000019D
(`UseObject` or a target mode): since M3 3.2 a press of a combat button is `ClientCombatSystem::ToggleCombatMode` (11.6096 0x0056D610: from non-combat it asks `IActionApi.SetCombatMode(ActionSource.Ui)` for `GetDefaultCombatMode`'s mode, 0x0056C050, from any other mode for non-combat; §23.8), and the layout shows the button of the current mode (`gmToolbarUI::RecvNotice_SetCombatMode` 0x004BE2A0, live on `CombatModeChanged`); Examine (M5 7 S6, D136) examines the selected object, or with nothing selected enters the examine target mode (`ClientUISystem::SetTargetMode` 0x005656E0: the pointer is UICURSOR 10, and the next left click on an object in the world or an item list examines it, `ExecuteTargetModeForItem` 0x005658D0; any press ends the mode on the next frame, `OnAction` 0x00565930 and `UseTime` 0x00565F90; Escape ends it); Use (retail-gap S01, section 23.16) uses the selected object through the item use, `ItemHolder::UseObject` (11.6096 0x005898B0), as the double click does, or with nothing selected enters the use mode (`TARGET_MODE_USE`, UICURSOR 12 at (14, 14): the next object clicked is used; `gmToolbarUI::ListenToElementMessage` 0x004BFB20 case 0x1000019D). The use-target mode and the pointer over an object are section 23.16's (`m5-target-mode-use-target` and `m5-target-cursor-over-object` closed). The selection display, the stack slider
and the 18 shortcut slots are the hotbar of section 23.12 (M4 3.2 h2): the item lists of `gmToolbarUI::InitShortcutArray` (11.6096 0x004BE9E0, `GetChildRecursive` in this order): 0x100001A7 to 0x100001AF (the toolbar window's top row at y 58, nine cells of 32 px: the bar the player sees in the lower right) are slots 1-9, and 0x100006B7 to 0x100006BF (the second row at y 90, below the floaty's 100 px and clipped away) are slots 10-18. Each list is one cell (property 0x10000015 = 1) over its own item-cell template. The environment panel (0x100005FD) is hidden by the layout and stays so
(retail shows it for the environment; nothing in M2 does). 0x10000613 is the floaty power bar `gmFloatyPowerBarUI` (class 0x10000053), retail's only receiver of the power bar notices; the SmartBox strip 0x10000044 is plain `gmPowerbarUI` and stays hidden (§23.8.1).

**The indicators** (`GameIndicators`, window 0x10000611, `gmFloatyIndicatorsUI`) hold six buttons by class: 0x100000F8 link status (class 0x10000003, action 0x09 -> the net page), 0x100000F5/6 effects (0x10000002, ghosted),
0x100000F4 vitae (0x10000006), 0x100000F7 burden (0x10000001, action 0x05) and 0x100000F3 mini-game (0x10000004). Only the link indicator has content (`UiLinkStatusIndicator`, registered for class 0x10000003 as
`gmUIElement_LinkStatusIndicator::Register`, 11.6096 0x004E73A0; a `UiButton`): `PostInit` (0x004E7360) enters link state 1 (element state 17); `UseTime` (0x004E7450) reads the link when more than 4 seconds passed and,
in link state 3, flashes between states 18 and 19 every 0.75 s; `UpdateLinkState` (0x004E73C0) chooses the link state from the seconds since the last server packet: connected and at most 5 s is 1 (state 17), at most 20 s is
2 (18), at most 40 s is 3 (19), else, or not connected, 4 (20); `SetLinkState` (0x004E7270) shows element state 16 plus the link state, whose images are the layout's. The thresholds are doubles and the interval is
4 s (read from the exe, D55; docs/research/retail-addresses-m2.md §1.7). The reading comes from `IGameSessionView.SecondsSinceLastServerPacket` (a plain accessor over the network layer's `LinkStats.LastReceivedTimestamp`;
the retail UI may not name `Lifestone.Net`): the time since the last admitted datagram. An offline stand-in session is in process, with no datagram to lose or wait for, so it reads as connected and just heard (retail has no offline session). Not built (named
TODOs): the 15 s no-drop-kick cap (`g4-link-nodrop`). The mini-game indicator is set by the mini-game page (§23.24). The effects, vitae and burden indicators are built (M3 2.2 a3, §23.3): `UiStateIndicator` buttons lit from the enchantment registry and the load. A click on an indicator fires its action, and the host answers it: the link indicator's opens the link status page (§23.23), which shows the packet loss and the ping (`g4-link-units` is closed: the loss's units were read from the exe, and the indicator has no tooltip in retail). The portal storm indicator (class 0x10000005) is not in this window: its one instance is in layout 0x21000015, which the end-of-retail root never reaches (§23.23).

**Placeholder note.** "toolbar", "panels" and "indicators" are off the note; "selection" (g5) was the one left (g5b built it: §21.7).

**Checks.** Client tests (`RetailUi/Shell/GameShellG4Tests`, 30 cases): the host hidden at login with every page hidden, each gameplay panel button and each combat/use/examine button opens the message naming its panel
(table-driven, through the mouse path), OK closes it and the button opens it again, a press after the mouse rested on a tabbed page's button ends (the loop regression), the options button's hook and the page it shows,
overlay pages, every panel button names a page and every page has its action, and the link indicator at 0, 6, 25 and 45 s (states 17, 18, 19, 20), the flash, and the thresholds. `--play-checks` (4 new): the host is
hidden and the shell has no toolbar/panels/indicators placeholder; the inventory button opens the message and OK closes it; a combat button opens it; the link indicator with the stand-in (17) and with 25 s and 45 s of
silence. The check "portal space draws in the SmartBox viewport" tolerates the hand-over frame (the hidden host made the shell paint in one frame, before the viewport's picture existed; the tunnel layer's own picture still
draws it). Review frame (gitignored): `cache/g4-frames/g4/04-shell-toolbar-and-message.png`. `GameShellG4Tests.Every_panel_key_of_the_real_key_map_opens_its_built_page_or_the_NotInM3_message_naming_it` (named for the NeedsGameplay message in M2) feeds F12 (Inventory) and F10 (Map) of the real key map (map 0x10000009 registered with the log-off key, as `PlayMode` does) through `UiInputRouter` to the "Not in Lifestone M2" dialog; only those two NeedsGameplay pages have a plain key in the real map (Options, F11, is a hook page).

### 21.6 Selection (g5)

There is no separate section: the plan's g5 (the click that selects) is docs/avatars.md §18 and what the shell does with it is built by g5b, in §21.7.

### 21.7 Selection and the vivid target indicator (g5b)

Picking (the click that selects) is docs/avatars.md §18; this part is what the shell does with `PlayMode.Selection`. `GameSelection` (`Client/RetailUi/Selection/`, made by the screen; play mode gives it `SelectedProvider` = the selection and
`ProjectorProvider` = `RetailUiLayer.SelectionProjector`, as it does for the radar) follows the selected id each shell frame and drives the toolbar's selection display and the indicator. Engine-agnostic; the game side only feeds the two providers.

**The toolbar's selection display** (`gmToolbarUI::HandleSelectionChanged`, 11.6096 0x004C0010; field 0x1000019E, name text 0x1000019F, health meter 0x100001A1, mana meter 0x100001A2, stack slider 0x100001A3/0x100001A4). With nothing selected the field stays visible and shows its base image (the blank target panel): `HandleSelectionChanged` sends the base state 0 through the field's slot 13, `UIElement::SetState` 0x00464FA0, and the stack box and slider (slot 2, SetVisible) are the things hidden. On a change: the name is cleared and the stack box and slider hidden; if the health meter was showing it is hidden and `QueryHealth(0)` is sent (the Action API's "deselect" form: the server stops answering); then, for a
known object, the name (`WorldObject.Name`) is shown with the field, and **for an attackable object** `Actions.QueryHealth(guid, ActionSource.Ui)` is sent (`CM_Combat::Event_QueryHealth`, 0x006AAAA0; D16). The answer (`CM_Combat::DispatchUI_QueryHealthResponse`,
0x006AA900, which the session publishes as `HealthUpdated`) reaches `gmToolbarUI::RecvNotice_UpdateObjectHealth` (0x004BDDA0): when it is for the selected id the meter is shown with its position (property 0x69) at the fraction (0 to 1; retail shows no numbers). From M4 1.3 the meter follows every 0x01C0 for the selected guid, pushes included, and is never a local guess (`gmToolbarUI::RecvNotice_UpdateObjectHealth` 0x004BDDA0; the selection change is `HandleSelectionChanged`, above). ACE sends a 0x01C0 with every 0x01B1 and 0x01AD (`DamageHistory.cs`) and one per 5 s while the selected creature lives (`Player_Tick.cs`), so the meter moves on the hit itself. The stand-in sends the same heartbeat (`StandInWorld.HealthHeartbeatSeconds`, section 35). The old `TODO(m4-health-from-01B1)` (moving the meter from 01B1's damage share) is moot for that reason; it stays named in `GameSelection.OnHealth`'s remarks, since retail's own use of 01B1's share is not known (review 1.3-R4). The
check "attackable" is `SelectionRules.QueriesHealth`: the object description's attackable bit (0x10, the radar's), not the player (`TODO(g5b-attackable)`: retail's own test is a few virtual calls whose names the decompile lost; ACE answers only for a creature, so another
object would time out). An object missing from the session's table shows nothing and logs `TODO(g5b-unknown)`. Named in M3 4.2 p2: `TODO(p2-use-button-state)` (the Use button is state 1 with no selection, and 0xD ghosted for a non-usable object; the dat's state 0x1000000B pause falls back to state 0). Auto-target (`ClientCombatSystem::AutoTarget` 0x0056C9D0, from the 0x01B2 and 0x01B4 handlers in melee or missile mode with `PlayerModule::AutoTarget` 0x005D3E90 on and nothing selected) selects the player's CurrentAttacker when the attack was within 15 s, else `CPlayerSystem::SelectNext`; the attacker is the CurrentAttacker instance id (ACE sends its 0x02D9 before the notice), and without it the closest-compass path runs; the triggers and the selection are `AutoTargetTriggers` (§23.8). Not built (named): the mana meter and `CM_Item::Event_QueryItemMana` for an owned item (`TODO(g5b-item-mana)`), the Use button's state, the name's formatting (title, PK colour).

**The stack split (retail-gap S10).** `GameStackSplit` (`Client/RetailUi/Selection/`, built by the S10 seam `GamePanels.S10.cs` through `GameStackWiring`, a second controller of page 7, and handed to `GameSelection.Split`)
re-expresses the stack half of `gmToolbarUI`. `PostInit` (11.6096 0x004BF710) hides the entry box 0x100001A3 (a Text element, digits only: `NumberInputFilter` 0x00466520) and the slider 0x100001A4 (a Scroll bar);
this closes `TODO(p2-stack-initial)`, whose note was wrong. `HandleSelectionChanged` (0x004C0010) for a stack above one shows "N plural" (the appropriate name: `ACCWeenieObject::GetObjectName` 0x0058F510, the plural name or
the name with "s", "es" after a lower-case s, the material in front: `RetailObjectName`, section 23.5), or "N Pyreals (of T)" for a carried coin stack (its weenie class is the DID of enum 0x10000002
in group 12, `WClassIDHelper::IsCoinstack`; T is CoinValue, PropertyInt 20). The box shows the whole stack (one for a vendor's shop item of the types 0xDC41CB0, the vendor window's `OpenVendor`), the slider sits at the
right end (property 0x86 = split / stack), the field goes to state 0x1000000C, and no health is asked for. `ListenToElementMessage` (0x004BFB20): the box's focus selects all; its focus loss reads the digits (decimal,
saturating; retail's `wcstoul` base 0 reads a leading zero as octal: `--retail-stack-entry-octal`), clamps to 1 and the stack, rewrites the text when clamped and announces a change (`Changed`, retail's
`CM_UI::SendNotice_StackSliderChanged` 0x0047A550); the slider's message 10 sets 1 + trunc(position x stack / 1000). Escape in the box puts the amount back and drops the focus (`ListenToGlobalMessage` 0x004BF170; the
box's 0xCB is false in the dats, so `GameStackSplit` drops it; Enter commits through the focus loss, 0xCC true); the digit keys go to the box, not the shortcut bar, while it has the focus. `BeginTyping` is the split key's
(`RecvNotice_SplitStack` 0x004BDF30, action 0x1000002D: the world keys' split key, `GameWorldKeys.BeginStackSplit`, section 10.1). A new stack size of the selected stack runs the second half again (`RecvNotice_ItemAttributesChanged` 0x004C0580); nothing else does, so
in retail a selected coin stack's "(of T)" goes stale when coins arrive in another stack. Lifestone rewrites the name with the fresh total and keeps the split (`GameStackSplit.CoinTotalStale`); `--retail-stale-coin-total`
keeps retail's stale total. The name drops a leading "+" of an object with the HiddenAdmin description bit 0x40 (`GetObjectName`'s last rule). `AmountFor` is `ItemHolder::GetObjectSplitSize` (0x00587D30): the split for the
selected stack, the whole stack for anything else. A merge selects the stack it merged into (`ItemHolder::AttemptMerge` 0x00588720 ends with `SetSelectedObject(mergeTo)`), so the toolbar shows that stack and its split.
Closes `TODO(g5b-stack)`.

**One selected object (retail-gap S10).** A click on a cell of the pack list, the side-pack column, the player's own cell or the container window's row makes its object the play mode's selection
(`ACCWeenieObject::SetSelectedObject` 0x0058D110 through `GameSelection.SelectRequester`), and those four lists follow `GameSelection.Changed` (`UIElement_ItemList::RecvNotice_SetSelectedItem` 0x004E41F0): this closes
`TODO(m3-selected-object)` for them. The spellbook and the spell bars keep their own selection (`TODO(m3-selected-object)` stays there); the paperdoll's slots and the vendor's shop list are their windows'.

**The vivid target indicator** (`VividTargetIndicator`, 11.6096 constructor 0x004F7720, `Initialized` 0x004F78A0, `OnDraw` 0x004F6EF0, `SetSelected` 0x004F6980, `SetOnScreenColor` 0x004F61B0, `SetOffScreenImage` 0x004F6140, `CopyImage` 0x004F6A70; an embedded member of
`gmSmartBoxUI`). Elements, found among the SmartBox's children: the frame 0x10000038 with its corners 0x10000039 to 0x1000003C (12 x 12; the layout anchors them to the frame's corners, so resizing the frame places them) and the arrow 0x10000045 (24 x 24); all plain fields, hidden at
`Initialized`. Pictures: the 13 entries of the enum group 0x10000009 (`EnumIdMaps`, `UiServices.EnumMaps`; indices 1 to 4 the corners, 5 to 12 the arrows), tinted per target colour, cached by colour, and set with `SetGeneratedImage`. **Tint:** `s_BlitMethod` is 4 in the exe (docs/research/retail-addresses-m2.md §1.8),
`SurfaceWindow::BlitAndColor` with the colorize mode: each pixel keeps its brightness (largest channel) and takes the colour's hue and saturation, alpha untouched (`VividColorize`). The colour is the target's radar colour (`gmRadarUI::GetBlipColor`, `RadarRules.ColorOf`: gold for an attackable creature, purple
for a portal, ...).

It draws only when it is enabled, the character option is on and the target is shown: **enabled** is `VividTargetIndicator::SetEnabled` (0x004F6CE0), which portal space drives (`PortalCues.SelectionIndicatorOff` when the tunnel comes up, `On` at `WorldFadeOut`/`Arriving`; `PortalSpacePresenter.SelectionIndicatorEnabled`, copied to
`Indicator.Enabled` by play mode each frame; closes `TODO(portal): G4's vivid target indicator`); the **option** is `PlayerModule::VividTargetingIndicator` (0x005D3EE0), bit 15 of the options word (`PlayerQualities.VividTargetingIndicator`; clear until the PlayerDescription arrives); the **target** is not the player and not an
object the player holds or wields (`SetSelected`; its one more ignored kind, "weenie type 2", is unread: `TODO(g5b-vti-ignore)`). A change of the option or the cue hides it at once.

*On screen* (`ObjectSelectStatus` 1; the projector's rectangle with `onScreen`): the frame is the rectangle grown outward by one corner (12 px), at least 8 pixels from the view's edge, spanning at least the corners (`VividTargetMath.OnScreenFrame`). *Off screen* (status 2): the arrow's picture
by the heading's sector (0 ahead, clockwise: [338,23) 6, [23,68) 7, [68,113) 9, [113,158) 12, [158,203) 11, [203,248) 10, [248,293) 8, [293,338) 5) and its position on the border from the heading's tangent against the half view, clamped 8 pixels inside (`OffScreenPosition`; `min_dist` is 8.0, §1.8).
**Approximation:** retail's heading is the sphere centre's in the viewer's frame (`SmartBox::GetObjectBoundingBox`, 0x00452E60); the shell has only the projected rectangle, so it is that rectangle's angle on the screen, and an object behind the camera (an empty rectangle) points straight back, 180 degrees (`TODO(g5b-heading)`).
The box is the Setup's selection sphere (picking's `TODO(g5-pick-bounds)`: a human's is large, so the corners sit well apart).

**Integrated with g6.** The indicator reads the option through `GameOptions.VividTargetingIndicator` (the session-local bit 15 the options panel flips in the session's override of `PlayerQualities.CharacterOptions1`, section 21.8), so toggling it in the panel hides and shows the indicator at once (`GameSelectionTests`, one test).

**Placeholder note.** "selection" was the last name on it: the note is gone and the screen logs no placeholder line.

**Checks.** Client tests (`RetailUi/Selection/`, 46): `VividTargetMathTests` (the sectors, the frame, the arrow position, the heading, the colorize) and `GameSelectionTests` over the real layout and the stand-in (select, QueryHealth, the answer as a fraction, deselect clears, a changed selection, an answer for
another object ignored, an unknown object, the corners round the projected box and following it, the arrow outside and behind, the portal cue and the option hiding it, a missing projector, the 12 source images resolve and the corners are 12 x 12, the rules). `--play-checks` (6 new, 75): the shell has the display, selecting the stand-in
drudge (a placeholder attackable creature ahead of the player) shows its name, the stand-in answers `QueryHealth` (0.6, a placeholder value) and the meter shows the fraction, the indicator is drawn for it, clearing clears all three, and the portal cue holds the indicator off while the tunnel shows. `--retail-ui-checks`: the placeholder check now expects no placeholders.
Review frame (gitignored): `cache/g4-frames/g5b/05-shell-selection-and-vivid-indicator.png` (1920x1080: the gold corners round the drudge, its name and the red health meter in the toolbar).

### 21.8 Character information, options and logging out (g6)

Sources: the sources research (§11 to §14, §16) and the 11.4186 decompile read for each function below (addresses are 11.6096); the exe reads are docs/research/retail-addresses-m2.md §1.9.

**Character information** (`GameCharacterInfo`, `Client/RetailUi/Panels/`; page 3 of the host, 0x10000183, `gmCharacterInfoUI`). Retail's page is a **text report** in the text element 0x1000011D, not a list of skills and vitals (those are the Skills page and the vitals
window). `gmCharacterInfoUI::Update` (0x004BB420) rebuilds it each time the page shows (`ListenToElementMessage` on a visibility message) and when the qualities change, from the player's description: `UpdatePlayerBirthAgeDeaths` (0x004B98D0: birth date from
PropertyInt 0x62 as C's `%c` in the "English" locale the client sets at start, `M/d/yyyy h:mm:ss tt`, the house tab's format: `RetailTimeText`, §23.15.1), time played from 0x7D, deaths from 0x2B: none, one, two or "N times", then, when Enlightenment (PropertyInt 390) is above 0, `ID_CharacterInfo_Enlightenment_Tiers` with ENLIGHTENMENT set to it: a block 11.6096 adds after the deaths line, absent from the 11.4186 body 0x004B8CB0), `UpdateEnduranceInfo` (0x004B9B40: "Natural" and "Drain" resistances from Strength + Endurance and the regeneration bonus from Strength + 2 * Endurance, each one
of None, Poor, Mediocre, Hardy, Resilient or Indomitable by the thresholds 200/260/320/380/440 and 200/346/470/580/690), `UpdateInnateAttributeInfo` (0x004B9400: the six starting attributes), `UpdateFakeSkills` (0x004B9550: chess rank 0xB5, default 1,400, and fishing skill 0xC0),
`UpdateAugmentations` (0x004B9C90) and `UpdateLoad` (0x004B9640: "not overburdened", or the burden over capacity and the skill penalty, `EncumbranceSystem::EncumbranceCapacity`, `Load` and `LoadMod`), with a blank line between them. The strings are `ID_CharacterInfo_*` of table 0x10000001; their
variables are the uppercase names without `ID_` (DATE, DURATION, RESIST, REGEN, STRENGTH and the other attributes, CHESS, FISHING, BURDEN, PENALTY, DEATHS: found by hashing candidate names against the renderer's missing-variable reports). A line whose quality the description lacks is left out; nothing is invented.
**The augmentation lines (retail-gap S15; `CharacterInfoAugmentations`).** `UpdateAugmentations` (0x004B9C90, read in 11.4186 at 0x004B9000) appends, each only when its PropertyInt is above 0: the three masteries (354 melee, 355 ranged, 362 summoning; MASTERY is the client's literal name, "Unknown" for an id it lacks), then always the luminance header (with nothing under it when the character has no luminance augmentation, as retail), the luminance lines (333 to 336 capped: a base line of at most 5 and a spec line of the rest; 338, 342, 343, 365 the count; 339 and 340 five times it; 344 twice it; retail skips 337 and 341), then the 43 augmentation lines in retail's order (the innate attributes 218 to 223, the resistances 240 to 243, 327, 244 to 246, the specialisations 224 to 228 and 293, 229 to 238, the infusions 294 to 297 and 328, the skilled 300 to 302, 309, 310, 298, 299, 326), NUM_AUGMENTATIONS the count where the line has one. `UpdateLoad` ends with the carrying line when 230 is above 0: NUM_AUGMENTATIONS and ADDITIONAL_LOAD = 20 x the count (the capacity already counts them, `EncumbranceSystem::EncumbranceCapacity` 0x004FD7A0). ACE sends all of these at login except 293. **The played time** is `TimeUtils::QueryDuration` (0x00685170; `DurationText`): the seconds split by unsigned division into years (365 days), months (30 days), weeks, days, hours, minutes and seconds, a zero part an empty variable, rendered from `ID_DurationFormat` of STRINGTABLE enum 2, whose numbered labels and choice blocks pick each unit's singular or plural and drop the separators of empty parts (§23.2.2): 93,784 s reads "1 day 2 hours 3 minutes 4 seconds". If that string does not render, the played line is left out, as any string of the page that does not render, logged once (`TODO(g6-character-info-strings)`).
The page opens from key action 0x05 and the burden indicator, through the host's hook.

**Options** (`GameOptionsPanel`, `GameOptions`, `PlayerOptionTable`, `UiOptionCheckbox`, `Client/RetailUi/Options/`; page 10, 0x1000018D, a four-tab `UiPanel`). The Character tab (class 0x10000027, `gmCharacterSettingsUI`, list 0x100001FA) is built as
`InitOptions` (0x004A05B0) builds it: for each section a header (list template 0), its toggles (template 2: a row holding the check box 0x10000219 of class 0x10000035, `UIOption_Checkbox`, registered as `UiOptionCheckbox` after `UIOption_Checkbox::Register` 0x00487000) and a separator
(template 1). All **49** `PlayerOption` toggles are listed in retail's order with their `ID_PlayerOption_*` labels (table 0x10000003); each option's word and bit are the PlayerDescription's two option words (ACE's `CharacterOptions1` and `CharacterOptions2`: bit 21 of word 1 is `SideBySideVitals`, as
`PlayerModule::SideBySideVitals` 0x005D4070 tests). A click changes the box only (`m_current`); Apply (0x100001FC) saves the changed options, Reset (0x100001FD) restores the saved values, Defaults (0x100001FE) sets every option's default (`PlayerModule::GetDefaultOptionValue` 0x005D3A30: on for the 16 ids 0x00, 0x02, 0x06, 0x08, 0x0A, 0x0D to 0x0F, 0x14, 0x15, 0x19, 0x1B, 0x23 to 0x25 and 0x2A,
which give the words 0x50C4A54A and 0x8700; ACE's new character has 0x948700, with ShowHelm, ShowCloak and ConfirmVolatileRareUse on as well); Apply and Reset are ghosted while nothing differs (`PlayerOptionPage::OnOptionChanged` 0x004F3430). **Apply sets the options and the server gets them (M5 D32).** Retail's `UIOption_Checkbox::Apply` (0x00487020) calls `PlayerModule::SetOption` for each changed box; `GameOptions` is retail's `CPlayerModule` (how a change is sent, below). The server stores the two words and returns them in the next PlayerDescription (ACE `GameActionSetCharacterOptions.cs:45-190`), so an option set in one login is set in the next. `GameOptions` fires `Changed` for every option it sets and for every option whose bit the model changes (a description, the stand-in's answer), so the vitals follow with nobody calling Apply. A change that waits for the 0x01A1 (a non-auto-save option), made outside the world or before the description, is refused at once with "the options were not set: <why>", since the block needs both words; the boxes keep the change and Apply stays enabled. An auto-save change goes to the Action API, whose 0x0005 tracker says whether it may leave.

**How a change is sent** (`GameOptions.Apply`; `PlayerOptionPage::SaveCurrentValues` 0x004F3370, `CPlayerModule::OnChanged` 0x0059B8F0). Each changed option sets its bit. An **auto-save** option (`CPlayerModule::IsAutoSaveOption` 0x0059B600: the 21 ids 0x00, 0x01, 0x02, 0x0F, 0x10, 0x11, 0x12, 0x19, 0x1B, 0x23 to 0x27, 0x2A, 0x2B, 0x2E, 0x2F, 0x31, 0x32 and 0x33) goes at once as GameAction 0x0005 `{option, value}` (`IActionApi.SetCharacterOption`, `SetSingleOptionTracker`; retail's `CM_Character::Event_PlayerOptionChangedEvent` 0x006A2330). ACE's `GameActionSetSingleCharacterOption` stores the bit and runs its side effects: the look again for ShowHelm and ShowCloak, the chat rooms for the Hear options, and appear offline. Any other option is set at once in the player's words (`IActionApi.SetSessionOption`, the read model's session-local override, so every reader of the model follows) and marks the options unsaved (retail's `m_bDirty`, with the time of the first change since the last block). **The 0x01A1 waits, as retail's does** (`GameOptions.SaveToServer`, `CPlayerModule::SaveToServer` 0x0059B670): it goes with both words at the next option page's Apply, before that Apply's own changes are set (`PlayerOptionPage::SaveCurrentValues` 0x004F3370 saves first; the Character tab's Apply, the Config tab's `GameConfigTab` and the Chat tab's `GameChatOptionsTab` at its page's `Committed`), at every log off before the F653, whoever asks for it (`CPlayerSystem::LogOffCharacter` 0x005642C0 saves first; `GameOptions` registers the save with `IActionApi.BeforeLogOff`, which `LogOff` runs before it queues the F653), or 480 s after the first unsaved change (`GameOptions.UseTime`, called by the shell each frame; `CPlayerModule::UseTime` 0x0059B720). When the block lands the model takes its words as the server's and drops the overrides they hold; a change set after the block was asked for stays on top and waits for the next one. A block the Action API refuses keeps the change waiting. **IgnoreFellowshipRequests and FellowshipAutoAcceptRequests exclude each other:** turning one on turns the other off, and that implied change is sent first ({0x12, 0} then {0x02, 1}), as retail's inner set sends before the outer one. With two or more 0x0005 in one Apply, the asked words stay the readers' answer until the model holds them all, so no reader sees half-applied words. The stand-in stores a 0x0005 as ACE does (`StandInWorld.Options.cs`); it sends no look for ShowHelm or ShowCloak (`TODO(s23-standin-helm-objdesc)`).

**The toggle keys** (`OptionToggleKeys`; `CPlayerSystem::OnAction` 0x00562600, input map 0x10000008 registered at priority 1000 by `CPlayerSystem::RegisterInputMaps` 0x0055EAA0). Each action of the map flips its option through `GameOptions.Toggle`. The world keys register the map (section 10.1) and hand every action to `OptionToggleKeys` (`OptionEffectsController.Toggles`, which `GamePanels.S23.cs` gives the keys as `GameWorldKeys.OptionToggles`); it resolves the action from the option table (`PlayerOptionTable.ByToggleAction`, the one table) and registers nothing, so the map has one sink. The dat's action map holds exactly 49 actions in map 0x10000008: the 48 page options' and 0x1000012F "Your cloak is visible.", which retail does not handle: the 11.6096 `OnAction` (0x00562600) switch sends it to its default case, which answers false, so the key does nothing there either (noted once in the log). 0x1000012D (UseMouseTurning) is in `OnAction`'s switch but not in the map. 0x10000075 (DisableMostWeatherEffects) is in the map with class 0, so no key can be bound to it. No default key map binds any of these actions.

**The 52 options and their owners** (`PlayerOptionTable`: each row's id from `PlayerModule::GetOption` 0x005D4AF0, ACE's `CharacterOption`; A = auto-save, sent as 0x0005). "Server" means retail's client does nothing beyond storing and sending it. One row is not honoured, DisableHouseRestrictionEffects (owner "none": Lifestone's physics has no house barrier for it to quiet); changing it logs `TODO(g6-option-effects)` once.

| Option | Word, mask | Id | A | Key | Owner | Effect in Lifestone |
|---|---|---|---|---|---|---|
| ViewCombatTarget | 1, 0x80 | 0x07 | | 0x10000078 | S23 | the camera tracks the attack target in melee and missile (section 23.8) |
| SalvageMultiple | 2, 0x80 | 0x22 | | 0x10000093 | built | the salvage window (`gmSalvageUI::IsItemSuitable` 0x004CBC30) |
| MainPackPreferred | 2, 0x4000 | 0x29 | | 0x1000011D | S23 | a pick-up goes to the main pack, else the open side pack (`GamePlaceRules.PlaceInBackpack`) |
| VividTargetingIndicator | 1, 0x8000 | 0x0E | | 0x1000007F | built | the vivid indicator (section 21.7) |
| ShowTooltips | 1, 0x100 | 0x08 | | 0x10000079 | S23 | the world view's name tooltip (`WorldHoverTooltip`, over the cursor's hover object) |
| CoordinatesOnRadar | 1, 0x400000 | 0x14 | | 0x10000085 | built | the radar's coordinates |
| SideBySideVitals | 1, 0x200000 | 0x13 | | 0x1000013E | built | the vitals window swaps |
| SpellDuration | 1, 0x800000 | 0x15 | | 0x10000086 | built | the effects pages' countdowns, cleared when the option turns off |
| DisableMostWeatherEffects | 1, 0x10000 | 0x04 | | 0x10000075 | S23 | no weather sky objects |
| DisableDistanceFog | 2, 0x200000 | 0x30 | | 0x1000012C | S23 | no fog, from the next fog tick |
| PersistentAtDay | 2, 0x1 | 0x05 | | 0x10000076 | S23 | the landscape lit as at day fraction 0.5 |
| DisableHouseRestrictionEffects | 1, 0x2000000 | 0x16 | | 0x10000087 | none | not built: Lifestone's physics has no house barrier (`ACCWeenieObject::CanMoveInto` 0x0058E870) |
| UseCraftSuccessDialog | 1, 0x80000000 | 0x1A | | 0x1000008B | built | the craft chance dialog (and ACE `RecipeManager`) |
| ConfirmVolatileRareUse | 2, 0x40000 | 0x2D | | 0x10000123 | built | the rare gem confirmation (and ACE `Gem`) |
| DisplayTimeStamps | 2, 0x40 | 0x21 | | 0x10000092 | built | chat time stamps |
| FilterLanguage | 2, 0x20000 | 0x2C | | 0x10000120 | S23 | banned chat words become **** (`GameChat.LanguageFilter`) |
| ShowHelm | 2, 0x100000 | 0x2F | A | 0x1000012A | server | sent as 0x0005, so ACE sends the look again |
| ShowCloak | 2, 0x800000 | 0x32 | A | (0x1000012F, unhandled) | server | as ShowHelm |
| IgnoreAllegianceRequests | 1, 0x4 | 0x01 | A | 0x10000072 | server | ACE `Player_Allegiance` |
| IgnoreFellowshipRequests | 1, 0x8 | 0x02 | A | 0x10000073 | server | the exclusion; ACE `Player_Fellowship` |
| DisplayAllegianceLogonNotifications | 1, 0x8000000 | 0x18 | | 0x10000089 | server | ACE `Player_Allegiance` |
| FellowshipShareXP | 1, 0x40000 | 0x0F | A | 0x10000080 | built | the fellowship window's create (`gmFellowshipUI::CreateFellowship` 0x0048FA10) |
| FellowshipShareLoot | 1, 0x100000 | 0x11 | A | 0x10000082 | server | ACE `Fellowship` |
| FellowshipAutoAcceptRequests | 1, 0x20000000 | 0x12 | A | 0x10000083 | server | the exclusion; ACE `Fellowship` |
| AcceptLootPermits | 1, 0x80000 | 0x10 | A | 0x10000081 | server | ACE `Player_Death` |
| UseDeception | 1, 0x200 | 0x09 | | 0x1000007A | server | ACE `Player` |
| AllowGive | 1, 0x40 | 0x06 | | 0x10000077 | server | ACE `Player_Inventory` |
| IgnoreTradeRequests | 1, 0x20000 | 0x03 | | 0x10000074 | server | ACE `Player_Trade` refuses the request; the 11.4186 client reads it only to toggle it (`CPlayerSystem::OnAction`) |
| DragItemOnPlayerOpensSecureTrade | 1, 0x4000000 | 0x17 | | 0x10000088 | built | a drag onto a player (`ItemHolder::AttemptPlaceIn3D` 0x00589430) |
| DisplayDateOfBirth, DisplayAge, DisplayChessRank, DisplayFishingSkill, DisplayNumberDeaths, DisplayNumberCharacterTitles | 2, 0x2 / 0x20 / 0x4 / 0x8 / 0x10 / 0x2000 | 0x1C to 0x20, 0x28 | | 0x1000008D to 0x10000091, 0x1000011B | server | ACE `AppraiseInfo` |
| ToggleRun | 1, 0x400 | 0x0A | | 0x1000007B | S23 | run by default, applied at once to the rig and the scripted movement |
| AdvancedCombatUI | 1, 0x1000 | 0x0C | | 0x1000007D | built | the floaty power bar (section 23.8.1) |
| AutoTarget | 1, 0x2000 | 0x0D | | 0x1000007E | S23 | the attacker or the closest creature is selected (section 23.8) |
| AutoRepeatAttack | 1, 0x2 | 0x00 | A | 0x10000071 | S23 | an attack repeats only with it (section 23.8) |
| UseChargeAttack | 1, 0x10000000 | 0x19 | A | 0x1000008A | server | ACE `Player_Melee` |
| LeadMissileTargets | 2, 0x8000 | 0x2A | A | 0x1000011E | server | ACE `Creature_Missile` |
| UseFastMissiles | 2, 0x10000 | 0x2B | A | 0x1000011F | server | ACE `Creature_Missile` |
| StayInChatMode | 1, 0x800 | 0x0B | | 0x1000007C | built | the Enter key |
| HearAllegianceChat | 1, 0x40000000 | 0x1B | A | 0x1000008C | built | an allegiance line is refused with 0x0551 while it is off (`SendTurbineChat` 0x0057E820 from `DoTurbineChat_Allegiance` 0x0057F8B0 and `OnChatCommand` 0x005821A0); no talk focus reads it (`EnableChatTalkFocuses` 0x0056F400 sets the other five), so the allegiance focus follows the room; ACE joins or leaves the room |
| HearGeneralChat, HearTradeChat, HearLFGChat, HearRoleplayChat, HearSocietyChat | 2, 0x100 / 0x200 / 0x400 / 0x800 / 0x80000 | 0x23 to 0x26, 0x2E | A | 0x1000010E to 0x10000110, 0x10000112, 0x10000125 | built | the chat foci (section 21.2); ACE joins or leaves the room |
| AppearOffline (off the page) | 2, 0x1000 | 0x27 | A | none | built | the friends tab |
| UseMouseTurning (off the page) | 2, 0x400000 | 0x31 | A | 0x1000012D | server | the 11.4186 client reads it only to toggle it; no window sets it (the Gameplay tab's Use Mouse Turning Settings sets the client preference `Input.UseMouseTurning`, section 21.8.1) |
| LockUI (off the page) | 2, 0x1000000 | 0x33 | A | none | built | the window locks |

**The client effects built here.** *Run by default*: a ToggleRun change reaches the rig's movement controller and the scripted movement's binding at once (`PlayerMovementController.SetRunByDefault`, `PlayMode.OptionEffects.cs`; `ACCmdInterp::RecvNotice_PlayerOptionChanged` 0x0058C100), so a held or released run key keeps its meaning. The offline player takes retail's default word, which runs. A change while a scenario's own walker holds the movement (a lease, `MoveIntents.BindOver`) reaches the player's controller at once and its binding when the lease gives the movement back (`MoveIntents.UpdateRunByDefault`); the scenario's walker keeps its own option until then. The kept option is dropped when the lease cannot give the movement back (a host bound a new rig since), and none is kept while nothing holds the movement. *The sky* (`SkyDirector.AlwaysDaylight`, `FogUserDisabled`, `WorldOptionEffects`; applied at the sky's attach and on each change, as `CPlayerModule::OnInitialize` 0x0059B6A0 and `OnChanged` do): PersistentAtDay lights the landscape with the day group's lighting at day fraction 0.5 (`LScape::set_landscape_lighting` 0x00505F30) and refreshes at once (`LScape::SetDay` 0x00505D40). The time of day, the fog and the sky objects keep the real time. DisableDistanceFog reads the fog disabled from the next fog tick (`LScape::UseTime` 0x005062E0, `RenderDeviceD3D::SetFFFogUserDisabled` 0x005A4010, which gates every fogged pass). DisableMostWeatherEffects turns the weather sky objects off (`SmartBox::EnableWeather` 0x00451E10), and `--weather=off` still turns them off. *MainPackPreferred* (`CPlayerSystem::PlaceInBackpack` 0x0055E5E0, whose one owner is `GamePlaceRules.PlaceInBackpack`, section 23.10): a pick-up prefers the inventory page's open side pack unless the option is on, read as the options page holds it (`GameDropState.Options`, so a change on its way counts). Every way into the pack uses it: the world keys, the world drop on the player, the toolbar's inventory button and the container window's double click. *ShowTooltips* (`WorldHoverTooltip`; `UIElement_SmartBoxWrapper::RecvNotice_SmartBoxObjectFound` 0x004E6760): when the object under the pointer changes, the world viewport's tooltip becomes its appropriate name (`RetailObjectName`, section 23.5; `ACCWeenieObject::GetObjectName` 0x0058F510, name type 2). An unknown or UiHidden (0x80) object counts as none. During a drag the tooltip restarts at the mouse. The hover object is the pointer's hover search (`UiCursorState.FoundObject`, section 23.16), which `OptionEffectsController` gives the tooltip; a tooltip given none logs `TODO(s23-world-tooltip-hover)`. *FilterLanguage* (`ChatLanguageFilter`, `TabooTableData`; `ClientSystem::AddTextToScroll` 0x005649F0): the line breaks at the line's two ends are trimmed (a break inside stays), then each word, split at spaces, is checked against the TabooTable (`DBObj::GetByEnum(17, 2, 0x14)`: group 2, enum 17, which resolves to 0x0E00001E; audience 1, check type 1; `TabooTable::CheckCensors` 0x00683050, `StringMatchesFilter` 0x00682600, re-expressed exactly: after a star the scan resumes at a mismatch without rewinding the text, so "*aab" does not match "aaab"), and a banned word becomes `****`. A table record the decoder does not know is logged once (`TODO(s23-taboo-table-layout)`) and read as no table. The user's table holds 32 audiences, each with one rejection type of 266 patterns. It loads on the first filtered line, and its load time is logged. `OptionEffectsController` sets `OptionEffectsController.FilterLine` as the shell's `GameChat.LanguageFilter` (section 21.2.1), which filters every line first; a shell with no main chat logs `TODO(s23-language-filter-hook)` when the option is on. A missing table leaves lines unchanged (`TODO(s23-taboo-table-missing)`). *SpellDuration*: the effects pages clear their countdowns when the option turns off while they show.

**Two glitch flags** (both in `--retail-ui-glitches`): `--retail-language-filter-substrings` restores retail's filter, which stars a banned word's text everywhere in the line, inside longer words too (`PStringBase<unsigned short>::replace` 0x0040D870 searches with `wcsstr`). The default stars whole words. `--retail-option-stale-text` restores retail's stale text: the effects pages' countdowns freeze when SpellDuration turns off (`EffectInfoRegion::Update` 0x004F2860 and 0x004F3160 write nothing then), and the world tooltip keeps its name until the pointer moves to another object. By default both clear at once.

The combat window's three boxes (auto-repeat, auto-target, view combat target) go through `GameOptions.TrySet` and so take the same routing.

The Gameplay Options tab (class 0x10000029, `gmGameplayOptionsUI::ListenToElementMessage` 0x0049E390) has seven buttons: **Exit to Character Selection** (0x10000203) is the logout below; **Exit Game** (0x10000617) asks nothing, as retail: its handler broadcasts the quit-the-app action 0x10000027 and `gmGamePlayUI::HandleKeyPress` 0x004EAA80 sets the quit, the confirmation and the end at once, so `GameLogout.ExitGameNow` queues the epilogue (`UiModes.Epilogue`), which sends Quit and closes the application (D-S03-4);
the other five are built in section 21.8.2 (`TODO(g6-options-buttons)` closed). The help button 0x10000205 fires action 0x7B through its property 0x12; with no map's registrant taking it, `GameplayOptionsButtons` answers with `RetailHelp`'s placeholder message, the one character creation gives (§19). F1 is bound in map 0x10000009, which the shell's world keys register (section 10.1), so in the shell F1 opens the About panel (M2 D41) and the button the help message. The Chat tab (class 0x10000042) holds the chat windows' settings, below
(`TODO(g6-chat-options)` closed); the Config tab (0x10000028) is the client's own preferences, built in section 21.8.1 (`TODO(g6-config-options)` closed).

**The Chat tab** (tab page 0x1000050C, class 0x10000042 `gmChatOptionsUI`, registered by `gmChatOptionsUI::Register` 0x0049FF00; `UiChatOptionsPage`, an option page of §21.8.1 over its option widgets,
with its controller `GameChatOptionsTab` and the sources in `ChatOptionRows`). `InitOptions` (11.6096 0x0049FF20) builds the list 0x1000050D from its templates (layout 0x2100002B): the header
`ID_ChatOption_GeneralOptions_Section`; the default (idle) opacity slider (0x10000080, `UIOption_Slider`) and the active opacity slider (0x10000081, with `ID_UI_Value_Transparent` and `ID_UI_Value_Opaque` at
its ends); then for the main chat and floating chats 1 to 4 a separator, a header and the window's filter list (`UIOption_CheckboxBitfield64`, class 0x10000044, `AddCheckboxBitfield64Option` 0x0049F020: the
window's text types, option 0x1000007F with the window id; Gameplay (floaties only), Combat, Magic, Area Speech, Tells, Allegiance, Fellowship, General, Trade, LFG, Roleplay, Society, Error, each a set of
text types; labels and tooltips of table enum 0x10000006); a last separator. A filter is checked when any of its types is shown; a click sets or clears all of them. Its check shows in state 6 the list's
image 0x10000082 when all of its types are shown and 0x10000083 when only some are (`UIOption_CheckboxBitfield64::Refresh` 0x00485D80 through `UIElement::SetMediaImageForState` 0x00463D10, which
`UiElement` keeps per element because Lifestone's descs are shared). A glitch fix: a click redraws the check's image; retail's click (`ListenToElementMessage` 0x00485EA0) applies without `Refresh`, so a partly set filter cleared and checked again keeps the partial image until the next Reset, Defaults or reload, and `--retail-option-bitfield-check` restores that (`UiRetailGlitches.OptionBitfieldStaleCheck`, value 1 << 60, in `--retail-ui-glitches`). The sliders' names, tooltips and defaults are the option collections' (enum group 2, value 21 for the names, value 22 for the defaults:
0.5 and 1.0, the same as the windows' constants; `GameplayOptionInfo`); the slider runs 0.0 to 1.0 (`UIOption_Slider::UIOption_Slider` 0x00485310; its ten stops are not read where they are used, so the
position does not snap). The sliders are linked: the active opacity never drops below the default one (`OnOptionChanged` 0x0049F890). The page's rules are §21.8.1's: each change reaches the windows at once
(`UIOption_CheckboxBitfield64::Apply` 0x004863B0 through `PlayerModule::SetChatWindowOption` 0x005D66C0, which the window hears in `ChatInterface::RecvNotice_GameplayOptionChanged` 0x004F3D40); Apply keeps
the changes and writes the chat settings and the layout's masks; Reset, and leaving the tab or closing the options page, put back what was not applied; Defaults sets the defaults at once, kept only by Apply.
Apply and Reset are ghosted while nothing is changed. An earlier version applied nothing before Apply; retail's widgets apply at once, so that rule is superseded. The tab shows the main chat's stored
opacities, or the defaults while none was applied (retail's slider shows its option's default while the main chat keeps its constructor's 1.0). The tab's controller registers on page 10, so it refreshes
the Character tab at each show as the page's own handler did. Its rows are built when the tab first shows or is first used, not in the shell's staged build (each unit under 8 ms, §21.10). Tests:
`GameChatOptionsTabTests`.
Review frames: `10a-gameplay` to `10d-config`, one per tab.

**Logging out** (`GameLogout`, `Client/RetailUi/Panels/`). The Exit button sends `CM_UI::SendNotice_EndCharacterSession(1)`; `RecvNotice_EndCharacterSession` (0x004ECB30) calls `MakeLogoutConfirmationDialog` (0x004EC330) with `ID_Client_EndCharacterSessionConfirm` ("This will exit your character from the game world. Are you
sure?", table 0x10000001): a type 1 confirmation (property 0x8E = 1) in the immediate queue (0xC3 = 1: both read from the exe, §1.9) with the text in 0xC5, refused while one is open. No closes the dialog and stays. The floaty indicators window's log-off indicator (0x100000FA) asks the same confirmation (`gmFloatyIndicatorsUI::ListenToElementMessage` 0x004D3BF0 sends the notice, then the base `gmIndicatorsUI` handler sends it again, which the open dialog refuses: one dialog; `GameIndicators.EndCharacterSession`).

**The end step** (`EndSessionRules`, `Client/RetailUi/Panels/`; `gmGamePlayUI::UseTime` 0x004EB030 and `EndSession` 0x004EAE40). Yes and the log-off key both end here. While the body has no ground contact (retail's transient state Contact, bit 0x1, which the movement contract gives as `InContact`: Contact alone, so a body on a steep slope may log off) the log off is refused with retail's English literal "Cannot log off while in mid-air." as text type 26, which only the spew box shows; each request is checked once, so a later one is checked again. Once a log off is sent, a second request (the key again, the panel's Yes) sends nothing until it completes (Lifestone keeps the log off's handle; retail's `m_endingSession`). While the logout confirmation is open the key sends nothing (`EndSessionKey.HeldByQuestion`): `RecvNotice_EndCharacterSession` (0x004ECB30) asks with the end requested and not confirmed, the next `UseTime` sets `m_endingSession` without ending, and the key's request is skipped until the question's close (`RecvNotice_CloseDialog` 0x004EB180) clears the flag; the question's Yes then logs off. Two glitch fixes, on with no switch (§14): retail's question close clears `m_endingSession` whatever was sent, so its Yes after a log off the key already sent runs `CPlayerSystem::LogOffCharacter` (0x005642C0) a second time, where Lifestone sends nothing; and on the key's path retail's flag stays set for the rest of `gmGamePlayUI`'s life, so after a log off that never finished the key does nothing again, where Lifestone checks a later request afresh once the log off's handle has timed out (`ActionPolicy.LogOffSeconds`). The Action API's own `LogOff` is not gated (the autopilot, the MCP and the tools panel; ACE's `CharacterHandler.CharacterLogOff` has no airborne rule), and Exit Game is not gated (retail's quit-on-logout queues the epilogue before the air check). In portal space retail's player stays in the world: `SmartBox::HandlePlayerTeleport` (0x00452190) only marks the teleport pending, `CPhysicsObj::leave_world` (0x005160A0, which clears Contact) is called only for a deleted, picked-up or parented object or a cell's teardown, and a destination whose cells are not loaded puts the player in the lost cell, which keeps its transient state. So the log off reads the Contact the body had when it teleported: `PlayerMovementController.InContact` is the body's Contact alone, which the lost cell keeps. Only a placement's transition sets Contact, so a body not yet placed in this entry, or waiting for its first landblock, is refused as retail's player object is (`EndSession` reads `transient_state & 1` of `SmartBox::smartbox->player`). Retail with no player object at all sends nothing and leaves `m_endingSession` set; Lifestone has no such state (the session's `InContact` is true while no body is bound, so a headless session logs off). `GameLogout.Refused` and `EndSessionKey.Refused` count the refusals. Retail's logoff sequence is otherwise met (DoD 11).
**Retail's Shift+Escape asks nothing** (`gmGamePlayUI::HandleKeyPress` 0x004EAA80 sets the request, the confirmation and the end together), so `TODO(g6-logoff-confirm)` is closed as retail-exact: `EndSessionKey` logs off at once and says so (docs/session.md section 26). The layout's toolbar has no logout button; the toolbar's options button and the Exit button are the way.

**The server's questions (M5 6 u1; D31).** `ServerConfirmation` (`RetailUi/Dialogs/`) shows GameEvent 0x0274 as a Yes/No confirmation (retail's dialog type 1: modal 0xAC, the default queue, the server's text as a literal, 0xC5), as `gmGamePlayUI::MakeGameplayConfirmationDialog` builds it for the handlers `RecvNotice_AlterSkill_ConfirmationRequest` 0x004EC700 (type 2), `..._AlterAttribute_...` 0x004EC7E0 (3), `..._Augmentation_...` 0x004EC8C0 (6), `..._YesNo_...` 0x004EC9A0 (7) and `..._CraftInteraction_...` 0x004ECA50 (5), reached from `ClientUISystem::Handle_Character__ConfirmationRequest` 0x00564E40 and `CM_Character::DispatchUI_ConfirmationRequest` 0x006A3BB0 (`CM_UI::Event_ConfirmationRequest`: address unknown). Types 2, 3, 5 and 6 add " Continue?". Yes and No each call `RespondToConfirmation(type, context, accepted, Ui)` once. GE 0x0276 (a replaced question, or the world exit) closes the dialog with no answer (`RecvNotice_AbortConfirmationRequest` 0x004EAA00). Two questions of different types queue, one dialog at a time. Retail instead refuses the second after overwriting the remembered type and context, so the answer to the first goes to the second question: a glitch. The default is the queue; `--retail-confirm-slot` (`UiRetailGlitches.ConfirmationSingleSlot`, also in `--retail-ui-glitches`) restores the drop. Types 1 and 4 (allegiance, fellowship) have their own windows in retail: a window that shows them claims its type (`ServerConfirmation.ClaimType(type, window)`: an open dialog of the type is withdrawn with no answer and its open questions are handed over). The allegiance tab claims type 1 (§23.18.1) and the fellowship tab type 4 (§23.18.2); an unclaimed type keeps the Yes/No dialog and `TODO(g6-confirm-social)`, logged once per type.

**The UI's busy count** (`UiBusyCount`, `UiElementManager.Busy`; `ClientUISystem::IncrementBusyCount` 0x00565610 and `DecrementBusyCount` 0x00565630). A counter; when it goes 0 to 1 or 1 to 0 retail re-evaluates the pointer (`UpdateCursorState` 0x005653D0), which tests the count **first**
(exe read, §1.9) and picks the busy pointer, cursor enum 14 or 15 over an object, ahead of every other pointer. Portal space's busy state raises the count for its whole sequence (`PortalSpacePresenter.BusyChanged`, wired in `Main`); `TODO(portal): G2 busy count` is closed. Since retail-gap S01 (section 23.16) the pointer is drawn: `UiCursorState` is `UpdateCursorState`, and the busy pointer's image is the dat's UICURSOR 14 or 15 (`g6-busy-cursor-image` closed); every use the UI sends holds the count until that use ends. Retail's other callers of the count (dat loads, the plugin API) are not built.

**Window positions** (D33, M5 6 u1; `TODO(g4-window-layout-save)` is closed). The floating windows' places and sizes, and the chat windows' text-type masks, are kept per world, character and window size in the client's layout file
`UI-<world>-<character>-<width>-<height>.txt` (`CreateScreenLayoutPath` 0x004EB320) under the host's store (Godot: `user://`, so `-IsolateUserData` isolates it). One line per window, `<TAG> X:%d Y: %d W: %d H: %d` (`SaveScreenLayout` 0x004EB9E0), for CHAT, FCH1-4, EXAM, VITS, SVIT, ENVP, PANS, TBAR, INDI, PBAR, COMB and RADA, plus Lifestone's `LS-CHATMASK <TAG> 0x<hex16>` lines (retail's reader skips lines that do not match). Read once at the world entry (`LoadScreenLayout` 0x004EB580: resize, then move) as soon as the character is known; written at log-off (`LogOffRequested`) and at the world exit (the shell's Dispose). The chat's `/saveui`, `/loadui`, `/saveautoui` and `/loadautoui` write and read named files of the same form in the same store (section 21.2). Nothing is written before the read, so a shell left in its first frames never replaces a saved layout. A missing file is INFO and the defaults; unreadable lines give one WARNING with the count, and the readable lines apply. The main chat has its own default place (`VideoChatPlace`; the owner's ruling of 2026-12-07, not a retail behaviour): while it stands at the layout's own place after the read (no file, or a file that saved that place), it is made 0.37 of the window's height with its bottom edge kept and as wide as it can be short of the player, 755x400 at 1920x1080 against the layout's 410x100. A window where that box would be narrower than the layout's keeps the layout's (800x600: 286 against 410), and a place the player chose and saved stays. `--retail-chat-size` keeps the layout's own; `--video-chat` sets the box over a saved place too. Retail's load does not clamp (11.4186 0x004EA8F0); Lifestone moves a window saved off the screen back inside (only a hand-edited file can have one). The chat masks start at retail's per-window defaults (`ChatTextTypes.DefaultMask`); the Chat options tab stays empty, so only code changes a mask for now. Not built: `<SBOX>` (read and ignored, `TODO(g6-layout-smartbox)`); a host that gives no store keeps the layout in memory only (`TODO(g6-layout-store)`). Retail's other store, the server's per-window options (0x10000086 to 0x10000089), is not used for the layout. Window locks have no lines: retail keeps the lock in options word 2 (bit 0x01000000), which the server stores, and
`GameWindowLocks` applies it (section 21.4).

**The vivid option and the indicator.** The vivid target indicator (section 21.7) reads this bit through `GameOptions` (the server's word, as the other options), so the panel's checkbox hides and shows it live.

**Checks.** The options' effects: `PlayerOptionTableTests` (the 52 ids, the 21 auto-save ids, the owners, and the dat's map 0x10000008), `GameOptionsRoutingTests`, `StandInOptionsTests`, `OptionEffectsControllerTests`, `PlaceInBackpackRulesTests` (MainPackPreferred's rows), `SkyDirectorOptionTests`, `TabooTableDataTests` (counts only; no pattern is written anywhere), `ChatLanguageFilterTests`, and the SpellDuration test in `GameEffectsPageTests`. `--play-checks` adds seven `s23-*` rows (`PlayChecks.PanelS23.cs`) and two review frames, `s23-always-daylight` and `s23-fog-off`. Client tests (`RetailUi/Shell/GameShellG6Tests`, 17): the option table (49 once each, the honoured rows by owner, VividTargetingIndicator, CoordinatesOnRadar (section 21.4), SideBySideVitals and AdvancedCombatUI (section 23.8.1) among them; defaults), the busy count, the resist words, the report from a scripted description (birth, played, deaths, endurance words, innates, chess, fishing, load, and a burdened load), the panel lists every option and ghosts none, an option with a client effect takes effect on Apply
and swaps the vitals window (Reset, Defaults, a later description keeps it), an option with no client effect is settable and its words go to the server, the vivid option flips its bit, the logout asks and No stays, Yes logs off (`Confirmed`, `Last`), Yes in the air is refused with the spew line, Exit Game asks nothing and queues the epilogue, also in the air (`Exit_Game_is_not_gated_by_the_air`), and the log-off indicator asks the confirmation; `EndSessionRulesTests` (10) cover the key: in contact, in the air, on unwalkable ground, no body bound, the Action API ungated, one log off at a time, the unplaced body, a refused press after a finished log off (`Sent` and `Last` unchanged; the live runners read `Sent`) and the open logout question holding the key; `StandInWorldTests` expects the key to log off without a TODO. The play check `the-log-off-is-refused-in-mid-air` (report-only in its first gate: a PASS or FAIL log line with `report_only`, not a result) rests the pointer on Yes, jumps, and presses Yes in the frame the body is first read off the ground (No when contact is back), then closes any question left open. `--play-checks` (5 new): character information opens with the report; the side-by-side option swaps the window; the ghosted-option row was replaced by one that sets an option and reads both words back (M5 6 k1);
the logout control asks first; No stays in the world (the visit's one log off is the key's, so Yes is covered by the client test). Review frames (gitignored): `cache/g4-frames/g6/06-character-information.png` and `07-side-by-side-vitals-and-logout-confirmation.png`.

#### 21.8.1 The Config tab (gmConfigUI; retail-gap slice S02)

The options page's fourth tab (tab button `0x1000020F`, page `0x10000213`, class 0x10000028 `gmConfigUI`, 11.6096 0x0049E680 to 0x0049EE20) holds the client's own preferences, not the character's: sound,
camera, graphics, textures, input and the chat font. Code: `Client/Preferences/` (the model and the file), `Client/RetailUi/Options/` (`UiConfigPage`, `UiOptionPage`, the widgets, `ConfigPageRules`,
`GameConfigTab`, registered in `GamePanels.S02.cs`), `Game/scripts/Preferences/` (load, apply, brightness).

**The rows** (`gmConfigUI::InitOptions` through `PlayerOptionPage::AddHeader`, `AddSeperator`, `AddToggleOption`, `AddToggleWithSliderOption`, `AddSliderOption`, `AddMenuOption` and `SetSliderLabel`,
0x004F3390 to 0x004F37E0) are 39 items of the list `0x10000200`'s eight templates (layout `0x2100002B`): 6 headers, 27 options, 6 separators.

| Section (table 0x10000003) | Options (template) | Defaults button value |
|---|---|---|
| `ID_Sound_SoundSection` | sound features (menu: Stereo, Mono); effects, ambient and interface sound (toggle with slider); play sound only when active (toggle) | Stereo; on, 1.0 each; on |
| `ID_Camera_CameraSection` | stiffness (Soft..Hard), adjustment speed (Slow..Fast), field of view (Narrow..Wide) (labelled sliders); align to slope (toggle) | 0.45; 40; 90; on |
| `ID_Graphics_GraphicsSection` | display resolution (menu of sizes, confirmed); full screen; sync to refresh; brightness (Dark..Bright); automatic degrades; graphics performance (Speed..Detail); degrade distance (Close..Far) | 800x600; on; off; 0; off; 0; 50 |
| `ID_Graphics_TextureSection` | landscape and environment texture detail, texture filtering, landscape draw distance (menus); building detail textures; multi-pass alpha | Medium, High, Trilinear, Medium (8); on; off |
| `ID_Input_InputSection` | mouse look sensitivity (slider, no labels); invert mouse look; use mouse turning | 0.55; off; off |
| `ID_UI_UISection` | chat font face, chat font size (menus) | Palatino Linotype; Small |

The Defaults values are the 11.4186 decompile's `SetDefaultValue` bit patterns. The 11.6096 build pushes the same 30 values (27 rows, the three sound sliders' second value): each `ConfigRow` names its push's operand address (`DefaultAt`, `SliderDefaultAt`, 0x0049E6A0 to 0x0049EA80), and `ConfigDefaultsExeTests` reads them from the user's `acclient.exe` (`RetailExeValues`, the pinned build, read-only) and finds every one equal. Nothing read from the exe is in the repository.

**How it behaves** (the widgets: `UIOption_Checkbox` 0x35, `UIOption_CheckboxSlider` 0x36, `UIOption_Slider` 0x37, `UIOption_Menu` 0x38; the page: `OptionPage` and `PlayerOptionPage`):

- A change applies at once: a toggle's click, a slider's own position message (value = lower + (upper - lower) x position), a menu's selection. Apply only saves (every option's saved value = the live one); Reset
  restores the changed options' saved values; Defaults sets every option's default. Apply and Reset are ghosted while nothing is changed.
- Leaving the tab or closing the options page undoes every change not applied (`PlayerOptionPage::OnVisibilityChanged` 0x004F3340). Lifestone's element runtime tells only the element whose own flag changed,
  so the options page's close reaches the tab through its controller (`GameConfigTab.OnHidden`).
- The display resolution asks to confirm (`ID_Option_ConfirmChange`, table 0x10000004) on the second frame after the change, with 10 seconds (`DIALOG_CONFIRM_TIME`, acclient.c:40233); No or the time-out puts the
  old size back, Yes commits the whole page (the confirmed slot is `SaveCurrentValues`). A selection while the question is open only redraws. Reset and Defaults never ask.
- A landscape or environment texture detail menu applied with its **saved** value or its new value at VeryHigh (0) shows `ID_Option_HighResChange` (`RecvNotice_UserPreferenceChanged_Menu` 0x0049EE20),
  Reset and the revert included, as retail.
- Global message 12 (the Gameplay tab's Mouse Turning button, section 21.8.2; `UiGlobalMessageIds.MouseTurningDefaults`) sets stiffness 0.95, adjustment speed 50, sensitivity 0.7, no slope alignment, inverted mouse look and mouse turning, says each change in the
  chat (type 7) and commits (`SetMouseTurningDefaults` 0x0049EB70). The six lines are the executable's literals and are not in the repository: the Godot host reads them at run time from the user's
  `acclient.exe` (`ExeMouseTurningText` over `RetailExeText`, the pinned 11.6096 build, the six strings that function pushes, 0x007A9920 to 0x007A9AC0) and passes them as
  `UiServices.MouseTurningText`; with no exe the values change silently and `TODO(s03-mouse-turning-lines)` is logged once, the name the Gameplay tab's own lines use.
- `UIOption_CheckboxBitfield` (0x43) and `UIOption_CheckboxBitfield64` (0x44) are registered here; the Chat tab (section 21.8) is built on the latter and on `UIOption_Slider`.

**The file.** `UserPreferences.ini`, an INI file (`UserPreferences::Load` 0x00438940, `Save` 0x00438230): sections `Sound`, `Camera`, `Render`, `Display`, `Input`, `UI`; values as `ConvertToString` writes them
(`True`/`False`, floats `%.2f`, a choice's engine string such as `Anisotropic` or `VeryHigh`, a resolution `1024x768`); unknown keys are kept. It lives in the window layouts' store (`--layout-store`: memory for
the checks and the review frames, the Godot user data otherwise). Retail writes it only at exit (`Client::CleanupPreferences` 0x004115A0); Lifestone writes it at exit and at each commit.

**Start values without a file** are retail's engine values (`SoundManager::InitPrefs`, `Render::Startup`, `CInputManager::CInputManager`, `gmClient::InitPreferences`), except the camera's 0.35 and 41 (the 11.6096
constructor's) and the display preferences (the live window). The interface volume starts at 1.0: the decompile shows its global without an initialiser, and the 11.6096 build keeps 1.0 in the data word `SoundManager::InitPrefs` (0x00551000) registers, 0x00820088 (11.4186 0x0081F078; `ConfigDefaultsExeTests` reads it). Two of them change what a player had before: mouse look sensitivity
starts at retail's 0.25 (Lifestone's placeholder was 1) and play-only-when-active at retail's on (an automated run keeps it off, so a recording made with another window active keeps its sound).

**What each preference does in Lifestone.**

| Preference | Effect |
|---|---|
| Sound (8) | `AudioLevels`: effects volume and enable, ambient volume and enable (`TODO(ambient-slider)` closed), interface volume and enable, mono; at once. Play only when active gates every new sound while the window has no focus (`Device::Activate` 0x004392F0 and `Deactivate` 0x00439320 feed `RetailSoundPlayer.ApplicationActive`; `SoundManager::PlaySoundInternal` 0x00550AD0); a sound already playing goes on |
| Camera.Stiffness, AdjustmentSpeed; Input.MouseLookSensitivity, InvertMouseLookYAxis, UseMouseTurning | the play camera (`ChaseCameraModel`; `CameraSet::SetStiffness` 0x00457910); at once (`TODO(g5-mouselook-prefs)` closed) |
| Camera.AlignToSlope | **not built**: saved; `TODO(g5-camera-slope)` |
| Render.FieldOfView | play mode's world camera (`SmartBox::SetDefaultFov` 0x00451EA0); at once; pinned by `--fov` |
| Render.ScreenBrightness | a full-window gain layer, gain = 1 + 2 x clamp(b, -0.2, 1) (`RenderDeviceD3D::SetGamma` 0x005A1C80 sets the display's ramp; Godot cannot) |
| Display.Resolution, FullScreen | the window's size and mode in interactive runs; never in automated ones. The engine's window flags win over the saved ones at the start (read from the process's own command line: `OS.GetCmdlineArgs()` holds none of them); a size chosen in the tab afterwards applies. The size list is the adapter's (`Device::InitializeDisplayPreferences` 0x0043B2D0: modes at least 800x600 and 32 bits per pixel, one per size, 1024x768 always, sorted by pixel count; `DisplayModes.FromAdapter`), read from the display the window is on with `user32!EnumDisplaySettingsW` (`MonitorFromWindow` and `GetMonitorInfoW` name it; the primary when they cannot), read-only queries (`Win32DisplayModes`), plus the window's own size when it is not a mode (Lifestone's window starts at Godot's size). Full screen fills the screen and draws the frame at the chosen resolution, scaled to the screen with its aspect kept (the root window's content scale): retail switched the display's mode (`Device::ChangePresentation` 0x0043A510), and Lifestone never changes a display setting |
| Display.SyncToRefresh | vsync, at start (the saved value, as retail makes the device with it) and at once on a change, through `FramePacing.Apply`, so vsync off is capped at the screen's refresh rate unless `--max-fps` says otherwise (docs/game-core.md section 7); pinned by `--vsync` |
| Render.LandscapeTextureDetail, EnvironmentTextureDetail, TextureFiltering | at once, as `Render::UpdateFromPreferences` (11.6096 0x0054E460) applies them: the landscape's merged texture and every surface texture drawn from their halved top, and the filter (Bilinear, Trilinear, Sharp's -1.4 bias, Anisotropic at 16x); docs/render-contract.md section 2.5. Retail's start, Medium landscape detail, draws the landscape from its half-size texture. **Lifestone's choice:** retail also lets Environment Texture Detail pick a two-level texture's level, the high-resolution one only at VeryHigh (`Render::ShouldDropHighDetail` 0x0054D310), and Lifestone draws the high-resolution level at every value (docs/textures.md section 4); a value below VeryHigh logs `TODO(texture-detail-level)` once |
| Render.MultiPassAlpha | at once: every alpha-tested surface draws a second time, blended and untested, after the opaque scene (`D3DPolyRender::DrawMesh` 0x0059E5B0 and `FlushAlphaList` 0x0059E3F0; docs/render-contract.md section 2.6). A cell's surfaces skip it while the detail textures are on, as retail's; building shells do not yet (left out, section 2.6) |
| Render.LandscapeDrawDistance | the streamed landscape's radius at once (`SmartBox::set_mid_radius` 0x004531C0; the value is `mid_radius`, 3 to 25): the next streaming step loads the new rings or unloads past the radius plus its one-ring hysteresis; pinned by `--load-radius` |
| Render.BuildingDetailTextures | the buildings' and cells' detail pass at once (`SmartBox::SetDetailTexturing` 0x00451E30; docs/render-contract.md section 2.4); `--detail=off` loads no detail texture and pins it off |
| Render.AutomaticDegrades, GraphicsPerformance, DegradeDistance | every object, building, avatar and particle at its next frame (`GfxObjDegradeInfo::get_degrade` 0x0051EFC0, through `GameServices.Degrades`): automatic degrades choose levels at `deg_mul`'s steady state 1, manual ones at the player's bias; the degrade distance is subtracted first; the own-distance threshold stays at `deg_mul` (`Render::SetDegradeLevelInternal` 0x0054CFD0). **Lifestone's choice:** with automatic degrades off the threshold is the steady state's, 50 m for objects and 25 m for particles, where retail's stays wherever `deg_mul` last was (at a start with them off, at its zero start) |
| UI.ChatFontFace, ChatFontSize | every chat window's log, at once (section 21.2, the font) |

A row that is not built keeps working on the page (shown, saved, Reset and Defaults) and logs its TODO once when first changed or loaded away from its start value; the page shows no Lifestone text.

**Glitches fixed** (each restored by its flag, all by `--retail-ui-glitches`): `--retail-interface-volume` (G1: the interface slider does nothing, retail reads it nowhere), `--retail-ambient-volume` (G2: the
ambient slider applies twice, so its level is squared), `--retail-mouse-turning-text` (G3: the three slider lines all name 0.950000), `--retail-option-slider-state` (G4: a disabled sound's slider stays live
after the page opens, Reset or Defaults), `--retail-option-stale-rows` (G5: an outside write of a preference, such as an `@render` command, leaves the open row on its old value until
Apply, Reset, Defaults or the next reload; the fix redraws a row the player is not editing at once). Kept as retail: the brightness slider's left 40% looks the same (the ramp clamps at -0.2); High and VeryHigh texture detail give the same scale; floats saved with two
decimals; a menu that confirms (the resolution) asks also when the player re-selects the value already set (`UIOption_Menu::HandleDialogAndNotices` 0x00484230 tests only the request).

**No wire messages of its own.** The tab is client-side. `PlayerOptionPage::SaveCurrentValues` (0x004F3370) calls `CPlayerModule::SaveToServer(false)` (0x0059B670), which sends the character options (GameAction 0x01A1)
only when a character option change waits; `GameConfigTab` does the same at each Apply (`GameOptions.SaveToServer`, section 21.8).

**Checks.** Client tests: `Preferences/UserPreferencesTests.cs` (the table's values, the file's formats and round trip, the model, the audio and camera mappings, the display list), `RetailSoundPlayerTests`
(the interface and ambient sliders, G1, G2), `RetailUi/Options/GameConfigTabTests.cs` (the rules; the tab over the real layout), `ConfigDefaultsExeTests` (the Defaults values and the interface volume's start against the user's 11.6096 exe), `RenderPreferenceRulesTests` (the texture halvings, the filters, the draw radius and the degrades), `StreamingPlannerTests` and `LandblockObjectLodTests` (a new radius or degrade setting taken at the next step), `RetailUiOptionsTests` (the five flags). Every label, tooltip, menu, header, slider-end and dialog token is checked against the dats; a token that is not there is not drawn and logs
`TODO(config-option-strings)` once. Play checks on the stand-in:
`PlayChecks.PanelS02.cs` (seven; the seventh sets the texture, detail, degrade and draw-distance rows and reads the shader globals, the root viewport's anisotropy, the degrade settings and the streaming radius back). Review frames: `10a-gameplay` to `10d-config` (`PanelFramesPlan.TabbedPages`).

#### 21.8.2 The keyboard configuration window and the Gameplay tab's buttons

Sources: the 11.4186 decompile read for each function below (addresses are 11.6096, from the symbol transplant); the layouts, strings and maps from the user's dats through `Lifestone.Data`
(the slice's dumps stay under `cache/`, never committed). No wire message: ACE has no key map handler.

**The window** (`UiKeyboardPage`, `UiOptionActionKeyMap`, `KeyboardConfigRules`, `Client/RetailUi/Options/Keyboard/`). Root child 0x100004A8 of the gameplay root (layout 0x21000009 element 0x1000001F: hidden at start,
focus on show, toggled by input action 0x1000001F "Show/Hide Keyboard Configuration", bound to no key by default); its page 0x10000020 is `gmKeyboardUI` (class 0x1000000E) and each row
`UIOption_ActionKeyMap` (class 0x10000034), both registered by `GamePanels.S03`. It is not a panel-host page. The Gameplay tab's Configure Keyboard button (0x10000204) and the window's OK and
Cancel carry click action 0x1000001F, so they toggle it. Six tabs (panel 0x1000049B): Movement, Camera, Combat, UI, Character Settings and Emotes, the action classes 1, 2, 4, 3, 7 and 5
(`gmKeyboardUI::PostInit` 0x004DC400). `InitOptions` (0x004DE540) walks the action map in dat order and keeps the user-bindable actions (`ActionMap::IsUserBindable` 0x00686530: a class and
a name), grouped class, then input map: per input map a header row (list template 0, its `ID_InputMap_*` name of table enum 7, `GetStringInfoFromInputMapID` 0x004DB5E0) and per action a
row (template 1, `AddActionKeyMap` 0x004DBF80) with the action's name (table 0x23000005), its description as the tooltip, and up to three key buttons (the row's array property 0x1000002B;
the end-of-retail layout has no clear button 0x1000002A). The counts are derived, never typed (the user's dats give 306 user-bindable actions in 14 input maps). **Lifestone builds the rows
over frames** the first time the window shows (the shown tab first, `UiKeyboardPage.RowsPerFrame` 12 a frame, the build time logged), where retail builds them with the shell. The page hears the window's
own VisibilityChanged message (a descendant's visibility hook does not run when an ancestor shows). A row built late takes the live map as both its current and its saved keys, so an
edit in the window (or the mouse-turning message) while the rows are building finishes the build first, and Revert and Cancel still give back the map from before it.

**Binding** (`UIOption_ActionKeyMap`). A key button's left click (`InitiateBinding` 0x00489D00) opens the wait dialog (`OpenMapWarnDialog` 0x00488D30: type 2, queue 0x10000001, modal,
`ID_ActionKeyMap_MapInstructions`) and makes the page the input manager's **key-hit handler** (`UiInputRouter.KeyHitHandler`, retail's `CInputManager::CallKeyHitHandler` 0x00430EA0 from
`FireInputEvent` 0x00689890: every key, button and wheel event reaches it after the meta keys and the end of a held action, and before any input map; an eaten mouse button reaches neither
the UI nor the world). `KeyHitHandler` (0x004898A0): a press or an axis is eaten (the binding is made on the release; the wheel is an axis, `DIDataToActivationType` 0x00687250, so the window
cannot bind it by turning it); mouse movement and a plain left click are eaten while it waits; Escape ends the wait; a key the row holds changes nothing; otherwise the conflicts in the map's
conflict list (placeholders dropped) decide: none binds at once (`SetBinding` 0x00487E50), one that is not user-bindable gives the can't-overwrite message
(`ID_ActionKeyMap_NonUserBindableBinding`), user-bindable ones ask (`ID_ActionKeyMap_OverwriteExistingBinding(s)`; Yes binds, No keeps both). `SetBinding` unbinds every conflicting control and
leaves a replaced key on **action 1, the placeholder**, so the next start's merge of the defaults cannot bring it back. A right click (`EraseBinding` 0x00487B40) puts that key on the
placeholder. After an edit the rows holding the control refresh from the live map (`RecvNotice_RefreshActionKeyMapping` 0x004888A0). Key names (`RetailKeyNames`, `GetNameFromKey`
0x00688F70): the meta keys lowest bit first, `ID_KeyDescDelimiter`, then the key; a key reads only override table 4 (Left Alt, Left Ctrl) and a meta key only table 5 (the Windows keys,
`GetNameFromMetaKey` 0x00688F50), else the operating system's name, so a Ctrl or Alt meta key shows the system's name
(`Win32KeyNameSource`, `GetKeyNameTextW`, as DirectInput reported them). A mouse control takes DirectInput's own name for it, as retail asked it
(`GetNameFromKey_Internal` 0x00688890: `GetObjectInfo` by data offset): `Win32KeyNameSource` creates DirectInput 8's system mouse device once, sets the mouse data
format and reads each offset's object name, never acquiring the device (a read-only query). A control the mouse lacks (an optional button or the wheel) has no object, and its name is
empty, as retail's stays empty when `GetObjectInfo` fails. The virtual device's mouse-look control takes the exe's own word, read at run time
(`RetailExeText.MouseLookName`, 0x0080007C, the string that function pushes). **Placeholders, logged once:** with no host name for a key, or no read of the mouse's names (a host
that is not Windows, or a failed DirectInput query, whose reason the log line carries), it shows its DirectInput name without the prefix (`TODO(s03-key-names)`,
`TODO(s03-mouse-control-names)`), and with no exe the mouse-look control does too
(`TODO(s03-mouse-look-name)`). **Lifestone's addition:** a key Lifestone's own map 0x7F000001 holds (F7, Scroll Lock, Pause, Num Lock)
is refused with the can't-overwrite message.

**The page's buttons** (`gmKeyboardUI::ListenToElementMessage` 0x004DDEC0; ignored while a dialog of queue 0x10000001 is open). Load File... (`MakeLoadKeymapDialog` 0x004DCD40: a type 7
menu of the store's `*.keymap` files, the current one chosen) loads the file and rebuilds the rows; Save As... (`MakeSaveKeymapDialog` 0x004DD240: type 5) saves under the name typed,
".keymap" added (`SaveKeymap` 0x004DDC20: a read-only file gives `ID_KeyMapCantOverwriteReadOnlyKeymap_Label`, an existing one asks `ID_KeyMapOverwriteKeymap_Label`), and the name becomes the
start-up file; Defaults (`RestoreDefaultValues` 0x004DB4B0) rebuilds the live map from the dat maps and every row shows its defaults; Revert and Cancel (`OptionPage::RestoreSavedValues`
0x004F3960) put every changed row back (a key newly bound stays on the placeholder, as in retail); OK writes the current file when a row changed and saves the rows. OK and Cancel answer the
click message (0x19 with the left button), which comes before their click action closes the window. Revert is ghosted while no row differs from its saved keys (`OnOptionChanged` 0x004DB4F0;
which button it ghosts is derived from offsets, to confirm on screen). The label 0x10000028 shows the current file.

**The key map and its file** (`RetailKeyMapSession`, `RetailMasterInputMap`, `RetailKeymapFile`, `DirectInputNames`). The live map is retail's `CMasterInputMap`: adding re-expresses
`CInputMap::AddMapping` 0x0068FEE0 (a conflict with another conflicting input map is refused first; then a binding the map holds by `QualifiedControl::operator==` 0x0068B260, the same key
with a shared activation bit, keeps its control and action and moves to the end) and merging `CMasterInputMap::Merge`
0x00690640 (devices matched by GUID, then meta keys, then bindings; forced skips a refusal, unforced stops). At start (`gmClient::InitKeymap` 0x00402FE0) the file the start-up preference names
(default `acclient.keymap`, the retail exe's name with `.keymap`) is read, then KEYMAP 0x10000001 and KEYMAP 1 are merged in forced, so the file's bindings come first; the bindings are
published to the router with Lifestone's own added. At exit (`gmClient::Cleanup` 0x00401EC0) the live map is written to the file. The file is retail's text tree (`CMasterInputMap::ToFileNode`
0x0068E850, `FromFileNode` 0x00690F30): the map's name and GUID under the `ID_KeymapHelp` comment, `Devices` (`GUID_SysKeyboard`, `GUID_SysMouse`), `MetaKeys` numbered from the lowest meta
bit (Shift 1, Ctrl 2), and `Bindings` by input map and action, named through the EnumMappers 0x1A and 0x19 (`FileNodeUtils::SetNameAsEnum`), each control as its device index and DirectInput
name (the 248 names of `ControlNameMapper::LoadSemantics` 0x0068C770), its meta mode bit-reversed in hex and its activation only when not Click. Any error rejects the whole file and the
defaults apply. The text is `PFileParser`'s (`FormatNode` 0x006BB5C0, `CheckWrapTree` 0x006BABF0, `InsertComments` 0x006BB420, `PutQuotedString` 0x006BAE50): a node wraps, with `[`,
each sub-node and `]` on lines of their own indented two spaces a level, when its tree passes 80 characters or 3 levels; blank lines before top-level nodes and around wrapped ones; `#`
and the comment's text with no space; names quoted when empty or holding white space, `#`, a parenthesis, a comma, a bracket or a brace, with a backslash before a line feed, a carriage
return, a quote or a backslash; GUIDs as `GUID_SysKeyboard`, `GUID_SysMouse`, `GUID_Virtual` or `Turbine_GUID::ToString`'s form. Of a semantic's several names, the one written is the first
in `ControlNameMapper`'s 23-bucket hash table (`GetNameBySemantic` 0x0068B800), so the wheel is `DIMOFS_Z` and the up arrow `DIK_UPARROW`. The store is the host's (`GodotKeymapStore`: `user://`; `--bindings-store`, memory for every
automated run, check, frame and login check, so none reads or writes the owner's key map). The start-up file is the client preference `Input.KeymapFile`
(`PreferenceTable.KeymapFile`, a text row with no control on the page; `gmClient::InitPreferences` 0x00403170 registers `m_strKeymapFile` under that name, the exe's string), so
`UserPreferences.ini` keeps it as `[Input] KeymapFile=`; empty means the default name. The host hands the session the preferences (`RetailKeyMapSession.Preferences`) before the
start-up load, and Load File... and Save As... make the file they name the next start's, as `gmClient::InitKeymap` assigns the preference.
The player's own input router (no retail UI) carries the same key map (`RetailKeyMapSession.LoadWithoutUi`, `PlayerInput.CreateOwn`): `gmClient::InitKeymap` loads one live map
for all of the client's input, so the file the window saves binds the player's keys there too. The store follows the same `--bindings-store` rule (`RetailUiSetup.KeymapStoreWithoutUi`),
the start-up name is the `Input.KeymapFile` preference when the host has loaded the preferences and the default name otherwise, and nothing is written back, since nothing there edits it. With the retail UI on, play mode moves the player to the UI's router in the same frame
(`PlayerRig.AttachKeys(retailUiTakesOver)`), so the own router reads no file and the UI's session is the only one that loads it.

**The Gameplay tab's buttons** (`GameplayOptionsButtons`; `gmGameplayOptionsUI::ListenToElementMessage` 0x0049E390). Configure Keyboard toggles the window (its click action). **Use Mouse
Turning Settings** broadcasts global message 0xC (`UiGlobalMessageIds.MouseTurningDefaults`): the zoom rows' half (`UIOption_ActionKeyMap::SetMouseTurningDefaults` 0x00488A20, no question
asked) binds the camera map's Zoom Camera In (0x33) to the wheel's positive axis and Zoom Camera Out (0x34) to its negative one, in slot 0, on the live map (so it works before the window was
opened; built rows take it as their own edit, so Revert lights and Cancel undoes it), and after each row's key hit, whatever it did, that row's fixed line goes out in text type 7. The two
lines are literals of `acclient.exe`, read at run time from the user's exe (`RetailExeText`, the pinned 11.6096 build, addresses 0x007A40B8 and 0x007A4070, the strings that function
pushes), so Lifestone keeps no copy; with no exe a placeholder line is printed (`TODO(s03-mouse-turning-lines)`, logged once). The Config tab's half (`gmConfigUI::SetMouseTurningDefaults` 0x0049EB70) is slice S02's listener of 0xC. **In-Game Help Files**
fires action 0x7B, as F1 does; retail's `KeyStone::OpenHelp` (0x00557C50) does nothing without the Keystone plugin, which the install lacks, so Lifestone shows `RetailHelp`'s
placeholder message saying so (§19). **Urgent Assistance** and **Report Abuse** opened Turbine's support web page (`ShellExecute`), a site that is gone. **Lifestone's addition:** they
open the in-game support pages instead, Urgent Assistance page 14 and Report Abuse page 1 (§23.23), through the panel host's toggle, so the page takes the options page's place; a shell whose
host cannot open the page logs `TODO(s03-support-page)` and the button does nothing. Exit Game asks nothing (`GameLogout.ExitGameNow`, section 21.8).

**Fixes** (each part of `--retail-ui-glitches`): `--retail-binding-defaults` (`UiRetailGlitches.KeymapDefaults`) restores retail's row defaults (`InitOptions` merges the engine map into the
unfiltered game map unforced, checked against the live map, so after Defaults the quickslot 10-13 rows show Alt+1 to Alt+4); by default every row's defaults are the map Defaults builds.
`--retail-binding-refusal-release` (`KeymapRefusalRelease`) lets the release that opened the can't-overwrite message go on to the input maps (retail's handler answers false there); by default
it is taken. `--retail-bindings-file-overwrite` (`KeymapOverwriteRejected`) restores retail's writing the defaults over a file that failed to load; by default a rejected file is kept at exit.

**For the lead.** The retail merge changes the keys for everyone (section 10): Alt+1 to Alt+4 leave quickslots 10-13 (in play mode map 0x10000009 is registered with the log-off key and takes them; only where it is not registered, the retail UI without play mode and
`PlayerInput.CreateOwn`, does Alt+1 fall back to the plain 1);
Exit Game now asks nothing. Both are retail's; the owner may prefer otherwise.

**Checks.** Data tests `RetailMasterInputMapTests` (the add and merge rules, the dats' refusals derived) and `RetailKeymapFileTests` (248 names, the round trip, the fields, all or nothing);
client tests `KeyboardConfigRulesTests` (the plan, the key-hit steps, set, erase, restore, mouse turning, the session's load, rejection and save, the router's capture) and
`GameKeyboardWindowTests` (the window in the real layout: open, tabs, bind, Escape, overwrite, Lifestone's keys, erase and Cancel, OK and a read-only file, Defaults both ways, Save As and Load,
mouse turning, help and support, Exit Game). Play checks `PlayChecks.PanelS03`: `keyboard-window-opens-from-configure-keyboard`, `keyboard-tabs-list-every-bindable-action`,
`keyboard-rebinds-a-key-and-the-router-uses-it`, `keyboard-cancel-restores-the-start`, `keyboard-conflict-asks-and-no-keeps-both`, `keyboard-save-as-and-load-list-the-file`,
`mouse-turning-binds-the-wheel-to-zoom`, `help-and-support-buttons-answer`; review frames `s03-keyboard` and `s03-keyboard-binding`.

### 21.9 Checks and review frames (g7)

**The frames option.** `--play-checks --play-frames[=DIR]` (registered in `OptionCatalog.Play`, parsed by `PlayOptions`; it replaces the unregistered environment variable of the earlier slices, which is gone) saves the shell's review frames to `DIR`, default `docs/screenshots/m2/shell/<W>x<H>` (gitignored with the other screenshot folders, derived from the dats, never committed). It needs `--play-checks` (an error otherwise). The names are `ShellFramesPlan.FrameNames` (Client; `PlayChecks` takes each when its state is reached):
`01-shell-portal-space` (the tunnel in the SmartBox's viewport, the shell around it), `02-shell-arrival` (vitals, chat, radar, the world), `03-shell-spew-and-chat` (the spew box and the main chat with lines, the vitals after a server update), `04-shell-toolbar-and-message` (the social page, opened by its toolbar button, over the shell),
`05-shell-selection-and-vivid-indicator` (the drudge selected: name, health, the corner marks), `06-character-information`, `07-options-side-by-side-vitals` (the options panel's Character tab after Apply, the side-by-side vitals window shown), `08-logout-confirmation`, `09-shell-automation-inspector` and `10-shell-tools-panel` (the two Lifestone panels, §22): ten in all.
**A frames run is not a timing run.** Each read-back stalls the frame it is taken in, so the 50 ms judgement is reported, not judged (the check's detail says "REPORTED, NOT JUDGED"), the tunnel's per-frame tallies skip the two frames after a read-back, and the run can pass. Before the arrival the run makes the window the size `--resolution` asked for (borderless when the desktop's work area is smaller, as the retail UI frames run does) and checks it; every frame is checked to be that size and not blank. A run ends with the check `every-shell-review-frame-is-taken-the-size-asked-for-and-not-blank` and the verdict line
`shell frames done size=<W>x<H> scale=<s> captured=<n> failures=<f> frame_time=reported` (`ShellFramesPlan.Verdict`; the lead's note: additive fields only). Smoke step `shell-frames` (`tools/smoke.ps1`; `slice-check.ps1 -Steps shell-frames`) runs it at 800x600 (scale 1; the default, the owner's rule of 2026-10-14) and, with `-AllSizes`, also at 1920x1080 and 2560x1440, and fails on a missing, blank or wrong-sized frame (it counts the ten files too); frames go to `<OutDir>\shell-frames\<W>x<H>`.

**UI scale 2 (2560x1440).** The UI scale is the largest integer that leaves 800x600 UI pixels (§17): 1 at 1920x1080 and 2 at 2560x1440, whose UI is 1280x720. The windows keep their anchors in UI pixels: `--retail-ui-checks` runs the shell check at 800x600 by default and, with `--all-sizes` (smoke `-AllSizes`), at 1920x1080 and 2560x1440 too (`CheckGameShellAsync(window, scale)`; the larger sizes are opt-in, never deleted, not run by default): the root and the SmartBox fill the UI, the radar is (1160,0)-(1279,139), the main chat (0,620)-(409,719), the toolbar (970,620)-(1279,719), the stacked vitals (560,0)-(719,57) (centred), the SmartBox hole, the viewport source's rectangle and `GameViewRect` are the whole 2560x1440 window, and nothing is drawn over the world. The frame at scale 2 shows the same shell with every window at twice the size at the same anchor; no layout problem was found (the M1 statistics text, drawn by the explore HUD over the top right, is a separate overlay that lies over the radar's neighbourhood at any size).

**The stand-in note (review R15).** In an offline stand-in session (`SessionHost.StandIn` set; never a live one) the vitals, the radar's objects and the chat lines are the scripted visit's placeholder values. The play status line is hidden while the shell is up, so `PlayMode` keeps `PlayStatusLine` visible with `PlayStatusLine.StandInNote` (two lines at the top left, clear of the spew box at 800 wide: "STAND-IN SERVER (offline): placeholder values"); `--play-checks` has `a-stand-in-note-labels-the-placeholder-values-in-the-shell`.

**The login check judges the shell.** `--login-check` ends its verdict line with `shell=ok|missing vitals=<h>/<s>/<m>|empty spew_portal=yes|no vitals_window=stacked|side` (docs/session.md section 27): `LoginCheckShell` (Client: the vitals from the PlayerDescription, the window the character's option chooses, the wording) and `ShellWatch` (Godot: the game screen up with no bare-world frame, the spew box having heard portal space's notice, the vitals window shown, the radar's blips), which `--play-checks` also runs on the stand-in session (`the-login-check-s-shell-fields-read-ok-on-the-stand-in`). The review frames of the login check gain `03-shell-after-the-settle` (the Academy, the shell, the radar's blips); the character list's frame is now `04-`.

**Checks.** Client tests (`LoginCheckScenarioTests`, 4 new: the vitals and the window from the scripted description, the side-by-side option, empty vitals fail at the settle, the option and the plan). `--play-checks` 2 new in a plain run (the shell fields; the window fit and the frame check only when `--play-frames` is given); `--retail-ui-checks` 9 new `[uicheck]`s at 2560x1440.

### 21.10 The warm-up spread over frames (G4 live-gate fix 3)

**The problem.** The warm-up built the whole gameplay root in one call (45 ms offline, 51 ms in the frame that also built the character list, 94 ms in all) and started only when character management showed. Live, character management lasts about 0.2 s before the login check presses Enter (a person takes longer), so the build, the paint (51 frames) and the stop all fell in or beside the judged window, and the real shell's frame also paid for the warm-up's delete (4 ms), a paint slice of 8 ms and the first upload of the whole screen's tiles (12 ms): 44 ms of retail UI work offline in the one frame (`a slow retail ui step`: update 20, warm-up 4, composite 7, copy 12), which live read as 52.8 and 59.6 ms.

**Now.** (1) `UiElementManager.BeginRootElement` / `UiStagedRoot` (Client/RetailUi/Core) make the same tree as `CreateRootElement` one element at a time, interruptible between two, joining the manager only when whole; `ShellWarmUp` builds for at most 4 ms a frame (`BuildBudgetMilliseconds`) and then paints in 2 ms slices (`PaintBudgetMilliseconds`), so a warm-up frame is about 4 ms; the longest single unit offline is 8 to 10 ms (the root's recursive initialize and post-init, which retail also does in one call). (2) It starts at the first login screen (`RetailUiLayer.StepShellWarmUp`: mode none, the data check or character management), not at the list. (3) If the login screens end while it runs (Enter comes first) it is dropped, not deleted: the images decoded, glyphs made and descriptions resolved so far stay cached, the real shell is built as always, and the half-built tree is left to the garbage collector (the delete was a frame's work). A warm-up that finishes deletes its tree in its own frame. (4) The frame that builds the shell neither composites nor uploads (`builtThisFrame`); the next frames paint in a 3 ms slice (`ShellPaintSliceMilliseconds`, was 8) and upload in a 3 ms slice (`ShellCopySliceMilliseconds`; `UiCompositor.CopyDirtyTiles(sink, deadline)` stops between two roots or tiles and leaves the rest dirty). The cost is a few frames more under the backdrop (cold: 43 frames, 234 ms offline, was 17 frames, 112 ms) before the world shows; with the warm-up done first it is 5 frames, 35 to 50 ms.

**Logs.** `a slow retail ui step` (the layer, over 8 ms: update, screens, warm_up, composite, copy), `the in-game shell was built: root .. ms, wiring .. ms`, and the warm-up's started / stopped / painted lines with `build_frames`, `longest_step_ms` and `longest_unit_ms`. `--play-checks` judges `enter-right-after-character-select` (the stand-in server answers Enter 0.1 s after the character list shows, as a live one does, `StandInVisit.HoldEntry`; every frame from three frames after the list to the arrival, and from the arrival to the first teleport, under 50 ms; the detail says whether the warm-up was still running at Enter).

**False "no runtime" TODOs (review R7, completed).** `GamePlayScreen.RegisterClasses` also registers the windows whose behaviour the `Game*` controllers drive over a plain window element (`ControllerClasses`: gmSmartBoxUI, gmSpewBoxUI, gmFloatyChatUI, gmFloatyMainChatUI, gmFloatyVitalsUI, gmFloatySideVitalsUI, gmFloatyIndicatorsUI, gmFloatyToolbarUI, gmToolbarUI, gmFloatyPanelUI, gmCharacterInfoUI, gmCharacterSettingsUI, gmGameplayOptionsUI), so a login no longer logs a stub for them. The classes with no controller (the vitae, effects, burden and mini-game indicators, the chat and config option pages, the map, inventory, spellbook and the rest) stay loud.

**The real shell is staged too (G7 live fix 2).** The warm-up only helps when it finishes before Enter, and the live login pressed Enter first: the warm-up was dropped and `GamePlayScreen` built the real shell in one frame (21 to 29 ms, 60.9 ms with a gen2 collection). Now `UiLoginContext.StageShell` (set by `RetailUiLayer` in play mode) makes the screen begin its root with `BeginRootElement`, finish it in `Update` at `GamePlayScreen.BuildBudgetMilliseconds` (3 ms) a frame, and then wire the windows a controller at a time (`Wire`, one `yield` between the spew box and chat, the vitals, the radar, the panel host, the options pages, the toolbar, the selection, the indicators and the Lifestone panels); the first chunk (windows found, backdrop cleared, viewport shown) runs in the frame the root joins the manager, so no paint sees the layout's dirt backdrop. The layer does not paint while the windows are being wired (`RetailUiLayer.Step`), counts the paint frames from the frame the screen is built (`TrackShellPaint`), and `ShellHoldsWorld` keeps the world hidden throughout. A screen disposed before it is made finishes its tree in that one call and deletes it. Notices with no window yet are held by `UiNoticeRouter.ExpectWindows` and shown when the box registers. Log line: `the in-game shell was built over N frames ... longest frame .. ms, longest unit .. ms`; `--play-checks` judges `no-ui-step-after-enter-is-over-12-ms` (`RetailUiLayer.WorstStepMilliseconds`). The warm-up's partial tree is not continued (another element runtime), only its caches.

**The hold lets the tunnel through (M2 W3 gate fix).** The hold's black backdrop covered portal space's tunnel (a layer below the UI's) from the first frame of the arrival until the shell's viewport existed, although retail shows the tunnel at once and the world behind it is hidden by portal space anyway. `RetailUiLayer.FollowWorld` now hides the backdrop while `ShellHoldsWorld` and the tunnel shows (`TunnelShowing`, set by `Main`); `WantsWorldHidden` and the layer's hide request on `WorldVisibility` do not change, so no frame shows the bare world (`bare_world_frames=0`) and the tunnel's own full-window picture draws until the shell's SmartBox viewport (`PortalTunnelViewportSource`) takes over. A logon screen or a log off still sits on the backdrop (the hold is the game screen's only). Judged by `--play-checks` (`tunnel_covered_frames <= 1`) and the login check (docs/session.md section 27).

### 21.11 Server pop-ups

`ServerPopup` (`Client/RetailUi/Dialogs/`) shows GameEvent 0x0004 PopupString as retail's message box. Retail's
`CM_Communication::DispatchUI_PopUpString` (11.6096 0x006A5E00) unpacks the text and
`ClientCommunicationSystem::Handle_Communication__PopUpString` (0x00580B90) makes a dialog with exactly three properties: 0x8E = 3 (a
message), 0xC3 = 1 (the immediate queue: several show at once) and 0xC5 = the text as an escaped literal, so it shows exactly as sent;
no 0xAC (not modal), no duration, no callback. OK closes it. Lifestone adds one thing retail lacks (the owner's ruling, F-1124): every server pop-up gets a duration (property 0xC6, `ServerPopup.LifetimeSeconds`, 10 s) and closes itself through the message box's cancel, the OK path; no other dialog has one. Nothing goes to the chat: the chat windows skip the line
(`ChatLineText.TryFormat`), while the session's chat log keeps it (`ChatKind.Popup`) for the trackers, the log and the MCP. ACE sends one at a
character's first login (its welcome text, `WorldManager.cs` 255-265; at a later login only when `popup_motd` is set, empty on this server)
and from a quest's PopUp emote. The shell builds `ServerPopup` beside `ServerConfirmation`; a pop-up of the current world entry that
arrived before the shell was built shows when it is (the first-login one comes while the staged shell builds), and one already closed is
not shown again by a second shell of the same entry (retail's pop-up is a UI-queue event, delivered once). A pop-up that arrives outside a world entry (at character management, character creation or the disconnected screen; ACE sends one there only for its dat warning, `DDDHandler.cs` 265, off on this server) shows on the current screen as retail's does (`DialogFactory::MakeDialogInCurrentUI` 0x00478810): the screen host makes the same box (`ServerPopup.MakeBox`, counted in `RetailUiScreenHost.PopupsShown`), and the flow's next mode change resets it with the other dialogs. While Entering World is open the host leaves it to the shell, which replays the entry's pop-ups. The chat log keeps the line. `DismissAll(reason)` closes
every open pop-up as OK does; nothing calls it yet (whether the autopilot should close a fresh character's welcome box is the lead's
question). The stand-in sends one only when a check asks (`StandInServer.SendPopup`, `PopupText`), never at its world entry. Tests:
`ServerPopupTests` (7 tests, 10 cases), `GameChatTests`, `StandInRetail6Tests`; the play check `a-server-pop-up-is-retails-message-box-and-not-a-chat-line`
and its frame `server-popup` (with `--play-frames`; **placeholder** words, the stand-in's own).

## 22. The Lifestone panels (G7)

Lifestone's own panels are floating windows over the in-game shell (section 21), built from layout files in the R9 format (retail-ui-data.md section 9: `src/Lifestone.Data/Ui/Layouts/*.json`, retail frame and template ids, Lifestone literal text) with the
element runtime of sections 2-10; their logic is a model with no element in it, and everything they do goes through the Action API and the state (DoD 13), never the session directly. Code: `Client/RetailUi/Lifestone/` (namespace
`Lifestone.Client.RetailUi.LifestonePanels`: a nested namespace called `Lifestone` would capture every `Lifestone.Client...` name written in full in its sibling namespaces). The retail UI may reach the session only through
`Lifestone.Client.Session.Contracts` (`RetailUiArchitectureTests`, unchanged and with no allow-list), so what a panel needs from the rest of the session comes across as data in the contract: the tools model's position comparison is `WhereResult.Compare`, which returns a `PositionComparison` (distance, agreement, the chat line) built from `Session.Tools.PositionAgreement` inside the contract. `ToolsModel` and `ToolsGate` live beside `ToolsPanel`.

### 22.1 The tools panel (G7 lane A)

**What it is.** `ToolsPanel` (`tools.json`, layout 0x7F000010, window 0x7F000100, 300x356 at (250, 60), z level 20) is a child of the shell's root, hidden until F7. Its window is made the first time it is opened, not with the shell: the first build costs
about 35 ms (the fonts and glyphs of the dialog templates, which nothing else of the shell uses), and the frame that builds the shell is already the heaviest of the login (DoD 15, 50 ms; found by `--play-checks`). It uses the retail dialog frame (0x21000042/0x100002AF), the retail text and
button templates of 0x21000040 (0x100002CA text and fields, 0x100002C3 row and link buttons, 0x100002C4 and 0x100002C5 the two tool buttons), the dialog border 0x100002B7 for the two fields, and a drag bar (type 2) over the title.
The words are Lifestone literals: "Lifestone tools", "Places (click one to teleport)", "Where am I", "Add XP", "Up", "Dn", "Hide panel" (`LifestoneLayoutTests` refuses any literal that is retail text: "Close", "Done" and "Hide" all are, hence "Hide panel").
`UiLayouts` reads the embedded files with `LifestoneLayoutReader` on the first lookup of a DID in the Lifestone range, so no host registers anything. The load is loud in every way it can fail, and the failure is kept: a file that does not read, two embedded files with one DID (the error names both files; a layout a test registered under that DID still wins) or a resource that cannot be opened logs one error line (`UiLayouts.ErrorLog`, set by `RetailUiLayer`) and makes every later lookup in the range throw the same `TODO(g7-layouts)` message, never a quiet "absent".

| Part | Elements | Does |
|---|---|---|
| Places | search field 0x7F000106, rows 0x7F000110-0x7F000117, Up 0x7F000118, Dn 0x7F000119, counter 0x7F000120 | A search (`TeleportCatalog.Default().Search`: ACE's points of interest plus the curated dungeons and interiors; best match first, an empty search lists all) narrows the list as it is typed; eight rows at a time, Up and Dn move a page. A click on a row teleports: `PlayerTools.Place` with `ActionSource.Ui` (an ACE row by `place poi "<its first ACE name>"`, a curated row by `place loc`, `PlaceRequests`), and portal space follows the server's F751. |
| Where am I | button 0x7F000121, text 0x7F000122 | `PlayerTools.WhereAmI`; the server's position and its distance from the client's physics body (`WhereResult.Compare`: `PositionAgreement`, 0.5 m) in the panel ("client body 0.12 m away (agrees)"), and the full line (ACE's loc text, both positions, "agrees within 0.5 m") in the chat. The client's position is the player's walker body: `PlayMode` sets `ToolsModel.ClientPosition` from `PlayerController.Position` (null while the body is not placed: "the client body has no position yet"). The session state's own position is the server's last word, so it is never used as the client's. A host with no body (the offline shell without a play session) gets "no client body in this host (TODO(g7-where-client-body))" in the panel and the chat, and one error line in the log; it never says "agrees". |
| Add XP | field 0x7F000124, button 0x7F000125 | `PlayerTools.AddXp` of the amount typed (whole number, commas allowed, 1 to 999,999,999,999); a bad amount is told in the status line and sends nothing. The mod's reply line ("added N experience; total ...") is the chat confirmation; the status line says it too. |
| Status | 0x7F000126 | What the last use did, or why it did not (a refusal, a server error, a silence). |
| Hide panel | 0x7F000127 | Closes the panel (F7 does too). |

**Every use is in the chat and the action log.** The panel calls `PlayerTools`, so the request's own chat line ("Lifestone: teleporting to Holtburg...") and the mod's reply line are written by the session, and the action log holds a `ToolPlace`,
`ToolWhereAmI` or `ToolAddXp` entry from `ActionSource.Ui`, under the Action API's rate limit. **The kill switch and dry run gate automation (`ActionSource.Automation`) only** (`ActionApi.Accept`): a player's own click in this panel is not automation, so engaging the kill switch does not stop the tools (making it stop them would be a design change for the owner, not a fix). `ToolsModel` adds a chat line only where the session has none: Where am I's agreement, a refusal or silence, a `Cancelled` request and a reply the client could not read ("failed: ..."; the line reads "Lifestone: could not <what>: <why>"); an error reply of the
mod is already in the chat.

**Refusals.** Against a server that is not on loopback the panel does not open: a retail message dialog says "The Lifestone tools work only against the bundled server on this computer. This server is not on loopback, so the tools are switched off."
(and `PlayerTools` refuses every request anyway). When the mod is absent (the server answered "Unknown command: lifestone" to the status probe the session sends on entering the world, or to the one the panel sends when it opens without a status yet) another message
dialog says "The Lifestone server mod is not loaded on this server, so the tools cannot work. ...". Either learned while the panel shows closes it with the same dialog. Both texts are Lifestone literals on the retail message dialog (`UiDialogType.Message`). A refused F7 also puts the same text in the chat as a "Lifestone: <text>" line.

**Keys (D41): `LifestoneHotkeys`.** F7 (DirectInput 0x41) toggles the tools panel and Scroll Lock (0x46) opens the automation inspector. `LifestoneHotkeysTests` proves over the user's dats that neither key is bound, with any meta keys, in `gmDefaultMap`
(MasterInputMap 0x14000000) or the engine map (0x14000002), and that F1-F6 and F8-F12 all are (F7 was the one free function key; it was M1's interior debug key, dropped in play mode by D41). They are the bindings of an input map of Lifestone's own (0x7F000001),
added to retail's with `RetailKeyBindings.With` by `LifestoneHotkeys.Attach` and registered at a priority above a focused text's, so F7 closes the panel while its search field has the focus. The inspector key calls `LifestoneHotkeys.OpenInspector`, which `GamePlayScreen` sets to `AutomationInspector.Toggle` (section 22.2; a host that wires nothing gets a logged `TODO(g7-inspector-unwired)`; the key is always counted). A panel that opens with a key takes the focus for its search field one frame later: a text field that gains the focus while a key is being
handled makes the router drop the next character (`UiInputRouter.SetTextMode`), and F7 produces none, so the first letter typed would be lost.

**The combat and magic keys (M5 6 s1).** Retail's three mode maps 0x10000003 (melee), 0x10000004 (missile) and 0x10000005 (magic) are bound by `CombatMapKeys` and `SpellBarKeys` (section 23.8; `CombatMapKeysTests` reads the dats). The table gives the keys they add. Keys 1-9 are also the shortcut bar's (map 0x1000000C): in Magic mode the spell keys win, and in every other mode the bar's do, in the order retail's router gives (`insert_sort`, 11.6096 0x004316B0). The overlaps of Insert, PgUp, Delete, End and PgDn with maps other than these were not enumerated. No binding of the three maps is F7 (0x41), Scroll Lock (0x46), Pause (0xC5) or the accent grave (0x29; the combat toggle, on map 0x10000002 in every mode).

| Key | DIK | Map | When | Owner |
|---|---|---|---|---|
| Insert, PgUp, Delete, End, PgDn | 0xD2, 0xC9, 0xD3, 0xCF, 0xD1 | 0x10000003 / 0x10000004 | Melee / Missile | `CombatMapKeys`: power down/up, low/medium/high |
| the same five, Ctrl on four | as above | 0x10000005 | Magic | `SpellBarKeys`: tab and spell, cast |
| 1-9 | 0x02-0x0A | 0x10000005 (Magic) over 0x1000000C | Magic / other modes | `SpellBarKeys` quickslots / `GameHotbar` |

**Placeholders.** The offline stand-in answers `place` (the teleport), `where` (the session's own position, so the agreement is trivial), `xp` (a counter that starts at 1,000,000 with level 1 and adds what is asked: no level table, no cap) and `status` (a Player
account on a mod that answers, with the stand-in's placeholder values), all labelled placeholders in the stand-in's code only: their reply lines in the chat read like the mod's (as the older `place` reply does), so the offline run is the placeholder; a live server answers all of them with the mod's real values. With no player position yet the stand-in refuses `where` (`TODO(g7-standin-where)`) instead of throwing.

**Paging and overlap.** The Places list moves a page at a time and clamps the last page to the end (10 results: 1-8, then 3-10): a design choice, so the last page is always full. The tools panel (250,60, 300x356) and the inspector (120,40, 560x400) are both at z level 20 and overlap; the checks show them one at a time, and with both open the one opened later is on top.

**Shutting down.** `ToolsPanel.Dispose` detaches the model (`ToolsModel.Detach`): a tool reply that arrives after the panel is gone (a request pending when the player logs off) no longer writes a status or chat line. The search field is followed with `UiTextElement.TextEquals`, which allocates nothing, so an open panel allocates no string per frame.

**Checks.** Client tests (`ToolsModelTests` 18, `ToolsPanelTests` 7, `LifestoneHotkeysTests` 4, one more `LifestoneLayoutTests`): the search and its pages, the request for an ACE row (`place poi`) and a curated row (`place loc`), Where am I's agreement and
disagreement, Add XP's request, amounts and the server's confirmation in the chat, the UI trail in the chat and the action log, both refusals (a non-loopback server through the Action API's own gate; the mod missing), F7 over the real shell, typing, clicking and
paging, the two dialogs, and the keys unbound in 0x14000000. `--play-checks` opens the panel with F7, types "holtburg", clicks the first row (portal space follows), presses Where am I and Add XP, finds the three uses in the action log, presses Scroll Lock and closes the
panel with F7. A `--play-frames` run saves the panel as `10-shell-tools-panel` (the tenth of `ShellFramesPlan`; `09-shell-automation-inspector` is the inspector's). Scroll Lock opens and closes the inspector in the same run.

### 22.2 The automation inspector (G7 lane B)

**What it is.** `AutomationInspector` (Client/RetailUi/Lifestone/, namespace `Lifestone.Client.RetailUi.LifestonePanels`: a namespace named `Lifestone` under `RetailUi` would capture every `Lifestone.` qualified name in the sibling namespaces) is a floating window over the shell that shows the Action API's audit log (ST9, DoD 13): the `ActionLog` rows newest first (each: when it completed, the source Ui/Host/Automation/Client/Test, the action's summary, how it ended with the detail or the milliseconds taken, and "[waited for the rate limit]"), four counter lines (logged and kept of the ring's 1,024; confirmed, local, sent, dry run; refusals, server error, timed out; cancelled, not implemented, rate-limited), and the kill switch and dry run **read-only** (`Kill switch: off | Dry run: off | read-only here`). It has no control that changes either; changing them is automation's, later. The title says "(read-only)"; the window borrows retail's dialog frame and the menu popup's list, so it is a labelled Lifestone window in retail's look, not a retail window.

**Where it hangs.** `GamePlayScreen` gives it the shell's root (0x10000495) as the parent, as the menu's: the window is that root's child, so a real click reaches its list and hide button before the shell's world viewport (0x10000436). Made as a root of its own, a hit test at the hide button landed on the viewport (the AutomationInspectorTests real-click test failed that way), as the menu's rows did. Without a parent (a test with no screen) it is a manager root.

**API.** `Open()`, `Close()`, `Toggle()`, `IsOpen` (Scroll Lock calls `Toggle()`); `Refresh()`; `RowCount`, `RowText(i)`, `CountersText`, `StateText`, `Refreshes`, `Rebuilds`, `IsStale` for tests and checks. `GamePlayScreen.Inspector` holds it (made with the shell, no elements until the first `Open`). `IsBackfilling`, `FirstBatch` and `FrameBatch` describe the row build (below). `FormatRow`, `FormatCounters` and `FormatState` are public and engine-free.

**Layout.** `src/Lifestone.Data/Ui/Layouts/inspector.json` (layout 0x7F000002, `lifestone-layout/1`): window 0x7F000200 (Field, 560x400 at 120,40), the dialog frame 0x21000042/0x100002AF, a drag bar (class 2, moves the window), text 0x21000040/0x100002CA for the title, counters and state line, a list box 0x7F000206 (class 5, with the properties of the menu popup's list 0x21000043/0x100004C0: a composite template cannot be resized, because its children keep their sizes) and its scrollbar 0x7F000208 (0x2100003E/0x10000367), the button 0x21000040/0x100002C8 ("Hide inspector"), and the row template 0x7F000210 (a top-level text element made detached per row). All text is Lifestone literals (no retail string; the layout hygiene test checks it). `UiLayouts` registers every embedded `Ui/Layouts/*.json` lazily (section 22.1), so no host calls anything. A host without the layout gets one `TODO(g7-inspector-layout)` error and an inspector that stays closed. `truncate_text_to_fit` is typed as a string by the master property table (not a Bool), so rows are one line and clipped at the list's width. TODO(g7-inspector-scroll): inserting a row at the top shifts a list the viewer has scrolled down.

**Change-driven.** `ActionLog` gained `Changed`, `Version`, lifetime `CountOf(outcome)` and `RateLimited` (the ring's drops do not reduce them) and `ActionLogEntry.RateLimited` (the tracker sets it when the lane's token bucket made it wait; nothing is dropped). `Changed` is raised on each completion and, through `ActionLog.Touch`, when the kill switch or dry run changes. The handler only sets a flag. While open, the inspector listens to the frame message and, if the flag is set, refreshes once: a new action adds a row on top (the oldest leaves past 1,024), a burst of more than 32 new actions in one frame (or more than the ring) or the first build rebuilds, the texts are replaced only if they differ. While closed nothing is rebuilt (`Open` catches up); idle, `Refresh` and the frame hook allocate 0 bytes (tested over 10,000 calls).

**Rows are built over frames.** Measured (Debug build, `AutomationInspectorTests`): making all 1,024 rows at once cost about 40 ms for a rebuild and about 31 ms for the first open of a full ring including the window, over the 10 ms a frame can spare and approaching DoD 15's 50 ms. A (re)build now makes the newest 32 rows (`FirstBatch`), and each following frame adds 64 older ones to the bottom (`FrameBatch`, `IsBackfilling`) until the list holds the ring: the first open of a full ring costs about 3 ms warm (18 ms cold, mostly the window), a burst of 1,100 while open about 8 ms for its frame, and 16 frames fill the list. Row k of the list is always ring entry Count-1-k, so new rows still go on top and the oldest leave from the bottom while the backlog is pending; the list scrolls as it fills. An idle inspector with nothing left to build does nothing.

**Checks.** Client tests (`AutomationInspectorTests`, 13): row format, lifetime counters and notices, the safety line, the session's notices for the switches, the shell's inspector and its layout resolving, rows newest first with outcomes, refresh on the next frame (two actions in a frame make one refresh), the cap at 1,024 (incremental trim, and a rebuild after a burst), the first open of a full ring building only the newest rows and the rest over frames, switches shown and not changeable, the Hide button and catching up on reopen, idle without allocation, a host without the layout. `--play-checks` (+8): the inspector is closed in the shell, opens and lists the log, shows the typed Talk, the portal's Use (`Use guid=0x80000A03`) and the tools teleport (`ToolPlace Holtburg`) with their outcomes, its newest row is the log's newest, counters and read-only switches, and hides again. Review frame `09-shell-automation-inspector` (`ShellFramesPlan`).

**The autopilot's fourth line (M6 6 MC).** The autopilot block has four lines; the fourth is `Job: <AutopilotStatus.Job, or -> | menu: <n> quest(s) open` (`n` is the job list's open quest rows; `menu: n/a` without a source). `AutomationInspector.Jobs` (an `IAutopilotJobSource`, the menu's source; its `Changed` refreshes the window on the next frame) is wired by the play host with the menu (slice MD2). The list (`0x7F000206`) and its scrollbar move down 18 and shrink by 18, so the list's bottom stays above the hide button; the block grows to 76.

### 22.3 The automation menu (M6 6 MC; placeholder)

`AutomationMenu` (`Client/RetailUi/Lifestone/AutomationMenu.cs`; layout `src/Lifestone.Data/Ui/Layouts/menu.json`, 0x7F000003, window 0x7F000300 at 160,80, 480x360) is a Lifestone window, a placeholder: retail had no such window, and its title reads "Automation (Lifestone placeholder)". Its rows, the choose and stop delegates, the refusal lines, the rebuild rules and the logged layout guard are in `docs/session.md` section 87 (M6 6 MC; D64). It is not bound to a key. `GamePlayScreen.Menu` makes it beside the inspector (on first open, disposed with the screen). The tools-panel button that opens it lands with slice MD2.

### 22.4 The autopilot HUD (placeholder look)

`AutopilotHud` (`Client/RetailUi/Lifestone/AutopilotHud.cs`; layout `src/Lifestone.Data/Ui/Layouts/autopilot-hud.json`,
0x7F000004) is a Lifestone window and a placeholder in look: retail had no such window. Its parts:

- **Window:** 0x7F000400, a child of the shell's root.
- **Frame:** retail's dialog frame 0x21000042/0x100002AF, stretched with the window.
- **Title:** 0x7F000402.
- **Six headings:** 0x7F000410-0x7F000415, in gold (`#FFC0B060`).
- **Six bodies:** 0x7F000420-0x7F000425, in parchment (`#FFE8E0C8`).

Every text element is template 0x21000040/0x100002CA, left-justified (2), in the main chat's font 0x40000000 (16 px
lines, read from the chat log 0x10000011 over the dats). Colours are set through `UICore_Text_font_colors`: the text
element takes its colour from that list, not from the single `UICore_Text_font_color`.

Code places and sizes the window every frame; it is not dragged and not saved in the layout file. The **Apps key** (DIK
0xDD, `LifestoneHotkeys.HudKey`, unbound in retail's maps) hides and shows it. What it shows, its band and its refresh
are [session.md](session.md) section 212.

## 23. The M3 panels (M3 2.2)

Item 2.2 (Panels A and B) builds six of the host's sixteen pages (§21.5): the skill page (11: attributes and skills), the effects pages (4 and 5), the vitae page (15), the inventory page (7, with the paperdoll) and the spell page (13: spellbook and components). Code: `Client/RetailUi/Panels/` and `Client/RetailUi/Widgets/`; the panels read `IGameSessionView` and act through `IActionApi` only (§22, DoD 13). Plan, slice table and decisions: docs/milestones/m3-plan.md §4.6 and §7. Sources: the layout dumps of the six pages (`PanelLayoutDumpTests` writes `cache/m3/2-2/layout-<panelId>.txt`; derived from the dats, never committed) and the 11.6096 functions cited below.

### 23.1 The panel seam (s0)

**Pages and controllers.** Page 11 holds `UIElement_Panel` (the tabs) with `gmAttributeUI` 0x1000002A, `gmSkillUI` 0x1000002B and `gmCharacterTitleUI` 0x10000046 (lists, meters, no item list); pages 4 and 5 hold `gmEffectsUI` 0x1000001B (a list box and scrollbars); page 15 `gmVitaeUI` 0x10000020; page 7 `gmInventoryUI` 0x10000023, `gmBackpackUI` 0x10000022, `gm3DItemsUI` 0x10000021, `gmPaperDollUI` 0x10000024 and 27 `UIElement_ItemList` 0x10000031; page 13 `gmSpellbookUI` 0x1000002E, `gmSpellComponentUI` 0x1000002F and one item list. `UIElement_UIItem` 0x10000032 is in no page layout: the item list makes its cells at run time (§23.4). Pages 11, 4, 5 and 15 hold no item list, so panels A did not wait for the item widgets.

**The seam.** `GamePanels` (with `IGamePanel`: `PanelId`, `OnShown`, `OnHidden`, an optional allocation-free `Step(now)`) registers controllers per page; several controllers may share a page (the tabs; the inventory page and the paperdoll). The first controller of a page makes it **Built**: the host's handler shows it with `SetPanelVisibility`, and `GamePanels` calls the controllers' `OnShown` and `OnHidden` from `GamePanelHost.PageVisibilityChanged`, so they follow the page's visibility by any path. A page with no controller answers with the retail message dialog "Not in Lifestone M3: <panel>" (`NotInM3`, §11, a Lifestone literal, logged as a placeholder); the toolbar's Examine button answers it too (its combat buttons are built since 3.2, §23.8). `PanelPageKind` is `Built | NotInM3` (`GamePanelHost.KindOf`). The options page (10) and character information (3) stay Built by their g6 handlers, so a page-11 controller must not reuse them.

**Staged build.** After the shell's own controllers (the indicators and character information must exist), `GamePlayScreen.Wire` runs `GamePanels.Build()`: one staged unit per queued controller, each under 8 ms (§21.10), constructing nothing but element look-ups; a list is built the first time its page shows. `GamePanels.Step(now)` runs once per shell frame over the shown pages' controllers (a plain list, no allocation). `RegisterClasses` registers the classes of the six pages as plain containers (`UiClassRegistry` logs no stand-in warning; review R13). A page whose element is missing from the layout logs a named TODO and has no controller (`m3-inventory-page`, `m3-spellbook-page`, `m3-components-page`, `m3-effects-page-missing`, `m3-vitae-page-missing`, `m3-skills-tab-missing`, `m3-attributes-layout`, `m3-paperdoll`). Built lines at the first shell: 8 frames, wiring 9.3 ms, longest unit 3.9 ms (play-checks); the timings vary on the cold JIT.

**Lifetime.** The session and its context outlive a log off, so the panels end with their screen: `GamePlayScreen.Dispose` calls `GamePanels.Dispose` (unsubscribes the host's `PageVisibilityChanged` and disposes every `IDisposable` controller, each of which unsubscribes from the session; the paperdoll disposes its figure's attachment, which unbinds and frees the viewport binder) and `GameIndicators.Dispose`. `RetailViewportHost.RegisterSource` tells a source it replaces `Bound(default, visible: false)`. A test compares `EventBus.HandlerCount` before a screen and after it ends.

**Review frames.** `PanelFramesPlan` (§23.7) lists the frames; `--play-panel-shots=DIR` (play mode; with `--play-checks` it only saves; it ends like `--play-screenshot`) saves them from a plain run. The gameplay-staged-notice test no longer counts frames beyond "more than one": the staged build's budget is wall-clock, so whether the notice had become a row when `IsBuilt` turned true depended on the machine's speed.

**Seam (M4 2.2 s2).** `GamePanels.D1.cs` is the third non-page window hook after `C1` and `C2`: it registers `gmExternalContainerUI` and `gmFloatyEnvPanelUI` (section 23.9).

### 23.2 The skill page: attributes and skills (a1, a2, fix A)

**The page.** Page 11 (element 0x1000018E) is a `UIElement_Panel` with three tabs (attributes 0x10000228 over page 0x1000022B, skills 0x10000229 over 0x1000022C, character titles 0x10000538 over 0x10000539); property 0x32 marks the attributes tab open, so the toolbar's skills button (0x10000199) opens the page on it. The attributes and skills tabs share one header, `StatHeader`: name, level (a placeholder while unknown), the player-kill line, total experience, experience to the next level (or the retail "infinity" text) and the experience meter (position 0x69), as `gmStatManagementUI::UpdateCharacterInfo` (0x004F1400) and `UpdateExperience` (0x004F1700) have them; each tab owns its copy of the header elements (same ids under its own tab element) and calls the helper on every redraw. The `ID_StatManagement_*` strings take the variables TOTAL_EXPERIENCE, EXPERIENCE_TO_LEVEL, SKILL_CREDITS, AVAILABLE_EXPERIENCE and XP_TO_RAISE.

**Attributes tab** (`GameAttributesTab`; `gmAttributeUI` over `gmStatManagementUI`). `PostInit` (0x0049DDE0) lists nine rows: Strength, Endurance, Coordination, Quickness, Focus, Self, then Health, Stamina and Mana; a row is the list's template 0 (icon 0x10000129 from enum groups 0x10000002 and 0x10000003 of the stat, label 0x1000012A, value 0x1000012B). A row shows the stat with the enchantment registry applied (`InqAttribute` with `raw` false; a vital as current over maximum), in font colour 1 raised above the base and 2 lowered; the vitae alone changes nothing (`GetVitaeModifier` 0x004F1D90). A click on a row (either button, single or double) selects it (`SetSelection` 0x0049CD30; the same row clears it); `UpdateSelection` (0x0049E150) sets the rows' states (selected 6, else 1) and the page state: 0x10000011 the default footer (0x10000240: a prompt, the skill credits, the unassigned experience) or 0x10000012 the selection footer (0x10000241: "name: value" and the difference in colour 1 or 2, a vital's vitae loss in colour 3, the experience to raise, the unassigned experience, the two buttons).

**Skills tab** (`GameSkillsTab`; `gmSkillUI`, tab element 0x1000022C, button 0x10000229). `gmSkillUI` and its base are one controller over generic elements. The list is built the first time the tab shows (the tab's visibility message, as `gmStatManagementUI::ListenToElementMessage` 0x004F0870), never in the constructor (look-ups only, 0.03 ms): one unit of about 6 ms cold for 42 rows (four headers and the SkillTable's 38 skills). A change of a skill's advancement class builds the list again (`RecvNotice_SkillAdvancementClassChanged`); any other change rewrites only the rows whose value or colour changed. Grouping is `RebuildSkillList` (0x0049C610): specialised, trained, untrained (class 1 with `_min_level` at most 1), unusable (everything else, a skill the description lacks included); each group sorted by name ordinally (`wcscmp`) under header templates 1 to 4; a row is template 0. A row shows the skill's current value (`SkillInfoRegion::Update` 0x004F2740: colour 1 above the base, 2 below; the vitae's loss taken out first). A click selects, a header or the same row clears (`SetSelection` 0x0049B2B0); the footer follows through the tab's state: 0x10000011 none, 0x10000012 untrained (credits to train and available; the train button, no "10" button), 0x10000013 trained or specialised (title with the vitae's and the enchantments' differences, the experience to raise or the cap text at the rank cap, a meter of the rank's progress, the unassigned experience; the raise and "10" buttons). The three footers hold the same child ids, so the controller looks each up inside its own footer.

**The raise buttons (D29).** Attributes: 0x10000246 is `RaiseSelection` (0x0049D290) and 0x100005EB `Raise10Selection` (0x0049D3C0). The cost (`GetCostToRaise` 0x0049CDF0, `GetCostToRaise10` 0x0049CEE0) is the XpTable's cumulative cost of rank `ranks + 1` (or `ranks + min(10, cap - ranks)`) less the experience already spent on the stat, none at the cap (attribute 190, vital 196); `StatValues.CostToRaise` and, for skills, `SkillRules.CostToRaise` / `CostToRaise10` hold it in the contracts layer. A button is ghosted (state 13) when the cost is none or the unassigned experience is short, and while an earlier raise awaits its answer (`m_bAwaitingRaise`); a click sends `RaiseAttribute`, `RaiseVital` or `RaiseSkill` (`ActionSource.Ui`) and waits for the stat's own change. The attributes tab clears the wait when the raise action ends (its tracker completes on the stat's own update), not on any qualities change: a vital's tick or ACE's AvailableExperience update, which arrives before the stat's own, leaves both buttons ghosted and `Raise` returns false; the skills tab works the same way (`GameSkillsTab.Await`). The skills tab's train button asks the retail confirmation (spend N credits to train X; the literal) and Yes calls `TrainSkill` with the SkillTable's trained cost. Tests and the play-checks never click against a server.

**The quality filter (closes `TODO(g4-quality-filter)`).** `CEnchantmentRegistry::EnchantAttribute2nd` asks `DBObj::GetByEnum(0x10000002, 3, 0x1000000C)`: enum 0x10000002 of enum group 3 resolves to portal file 0x0E010001, an `ACQualityFilter` (`QualityFilter::UnPack` 0x006B3490: the file id, eight counts and their id lists, then the attribute, secondary-attribute and skill counts and lists). `QueryAttribute2nd` (0x005CCBC0) is true for the listed ids; the file lists 1, 3 and 5 (the three maximums), and a secondary attribute not listed is left as it is (`QualityFilterData`, `EnchantmentRules.EnchantableFilter`; the filter loads with the tables in `GameSession.UseStatTablesFrom`, which closes `TODO(g4-quality-filter-install)`). `CEnchantmentRegistry::EnchantInt` (0x00595710) asks the same file's first base list, the ints (`QualityFilter::QueryInt`, `QualityFilterData.QueryInt`): it lists 31 ints, AllegianceRank (30) among them (`QualityFilterDataTests`); the allegiance tab's buffed rank reads through it (§23.18.1). With no filter (`GetByEnum` failing, or in Lifestone before the dats load) retail leaves the int raw, and so does `EnchantmentRules.EnchantInt`. **The skill groups (closes `TODO(g4-enchantment-affects-skills)`):** `EnchantmentRules.AffectsKey` is the cull's key match, adding the attack group (`Enchantment::AffectsAttackSkills` 0x005CBD10: type bit 0x10000 and skills 0x21, 0x22, 0x29, 0x2B to 0x2F, 0x31) and the defence group (`AffectsDefenseSkills` 0x005CBD60: type bit 0x20000 and skills 6, 7, 0xF, 0x30). The Defender aura (BuffStatMods 1599 to 1605, 4400) is a float stat (type 0x9008, key 169), not a skill, so it does not lift Melee Defense; "Aura of Defense" (2245) does, by key 6.

**The header's identity lines and the row tooltips (retail-gap S15; `StatHeaderRules`).** The name is `AllegianceData::GetFullName` (0x005B7A40): the allegiance rank's title (PropertyInt 30, for heritage 188 and gender 113; `AllegianceSystem::GetTitle` 0x005B9F10), a space and the name. The second line is `AppraisalSystem::InqGenderHeritageDisplay` (0x005B6B90: the gender's EnumMapper 0x10000001 name, a space, the heritage's display name, the client's own spellings for 2, 5 and 13, else EnumMapper 0x10000002), then a space and the display title's text when it has one (`gmStatManagementUI::RecvNotice_UpdateCharacterTitleTable` 0x004F09C0 and `RecvNotice_SetDisplayCharacterTitle` 0x004F09E0 keep the title; an empty first part leaves the leading space, as retail). The kill status is `UpdatePKStatus` (0x004F0D30): `IsPK` (description bit 0x20) reads the PK string, else `IsPKLite` (0x02000000) the PK lite string, else NPK (and NPK when there is no player object, whatever 134 holds), over the player's CreateObject bits with the player's own PropertyInt 134 applied as `PublicWeenieDesc::SetPlayerKillerStatus` (0x005AD870) applies it (4 PK, 0x40 PK lite, 0x20 Free, which reads NPK); Lifestone keeps the player's own 134 in the qualities, and ACE builds the bits from the same value, so the line equals retail's in every case ACE produces. Both tabs redraw on the qualities, the title notices and the player's own CreateObject. A skill row's tooltip is set once when the row is built, as `SkillInfoRegion::SkillInfoRegion` (0x004F2DA0) sets it, with the row's tooltips on: `SkillInfoRegion::GetTooltip` (0x004F2C40) is `SkillSystem::InqSkillFormula` (0x005C9990: "( ", each counting attribute as its name or "(N x Name)", " + " between two inside "(...)", " / z" unless the divisor is 1, "+w" when the additive part is not 0, " )"), a newline and the SkillTable's description; none of the 38 skills has an additive part. The attribute rows' tooltips were retail's literals already. **The skill bonuses** (`SkillRules`, ACE's `CreatureSkill.GetAugBonus_Base` and `_Current`) equal retail's `CACQualities::InqSkill` (0x00593380) at every augmentation level 0 or 1 (`SkillAugmentationAgreementTests`). Both add Enlightenment (PropertyInt 390, its level) to a skill that is not untrained: 11.6096's body adds it after the 300 to 302 bonus, which the 11.4186 body (0x00592660) lacks, and counts advancement class 0 where ACE does not, a class no skill row carries. Retail differs above level 1 (a flat +10 for 300 to 302 and +5 for 326, where ACE multiplies by the level) and in its groups (melee 41, 44, 45, 46, 49; missile 47; magic 31 to 34, 43; ACE adds retired skills). ACE's arithmetic stays (owner question Q1 of the slice).

**Built, named TODOs and placeholders.** Built: the nine attribute rows and the skills with base and current values and their tooltips, both footers, the header with its full name, heritage and title line and kill status (`TODO(m3-stat-header)`, `m3-attribute-heritage`, `m3-pk-status`, `m3-skill-tooltips` and `m3-skill-aug-bonus` are closed), the raise and train buttons, the titles tab (§23.2.1). Named: `TODO(s15-header-name-tables)` (no enum maps: the heritage line is empty), `TODO(m3-stat-tables)` (logged when the XpTable or SkillTable has not loaded), `TODO(m3-skill-strings)` and `TODO(m3-attributes-strings)` (a footer string that does not render; the fallback shows). The luminance lines are empty below level 200, as retail.

#### 23.2.1 The character titles tab (retail-gap S15)

`GameCharacterTitlesTab` (`gmCharacterTitleUI`, class 0x10000046 as a `UIElement_Field`, `Register` 0x0049AE10, constructor 0x0049ACD0; tab button 0x10000538 over page 0x10000539; registered in `GamePanels.S15.cs`). `PostInit` (0x0049A8F0) finds the display-title text 0x1000052F, the button 0x10000535 and the list 0x10000532; a row is the list's template 0 with its text 0x10000537.

- **The session** (`GameState.Titles`, `CharacterTitleTable`, `GameStateReducer.Titles.cs`): GameEvent 0x0029 CharacterTitle (ACE sends it at login right after the PlayerDescription, `Player_Networking.SendSelf`; `CM_Social::DispatchUI_CharacterTitleTable` 0x006A6CB0, `CharacterTitleTable::UnPack` 0x005C7E70 skips the version word) replaces the display title and the list; GameEvent 0x002B AddOrSetCharacterTitle (`ClientUISystem::Handle_Social__AddOrSetCharacterTitle` 0x00565000) adds a title at the list's head (a held one changes nothing) and, with its set-as-display word, makes it the display title. The world exit empties it. `CharacterTitlesChanged` follows each change.
- **Refresh** (0x0049AE30): the display text is the display title's text (`CharacterTitleTable::GetCharacterTitleFromID` 0x005C7EB0: EnumMapper 0x10000006 to a token, STRINGTABLE enum 0x10000007 to the text), or the client's literal "Unknown"; the list is flushed, its selection cleared, and each title of the table inserted before the first row whose text sorts after it (`FindSortedInsertPosition` 0x0049AA40, `wcscmp`: ordinal, an equal text after), so the rows are in ordinal text order; title 0 and a title with no text add no row (`AddTitleToList` 0x0049AB20). Retail refreshes on the table and set-display notices; Lifestone marks the tab dirty and refreshes while it shows, and a table that came before the controller is drawn on the first show. An add (`RecvNotice_AddCharacterTitle` 0x0049AC00) inserts its one row, the selection kept. Before the first table the display text is the layout's (empty) and the list is empty.
- **The button** (`UpdateButtons` 0x0049A7E0, `ListenToElementMessage` 0x0049A9B0): normal (state 1) when a selected row's title is not the display title, else ghosted (13); a click sends `IActionApi.SetDisplayTitle` (`ActionSource.Ui`): GameAction 0x002C SetDisplayCharacterTitle {u32 title} (`CM_Social::Event_SetDisplayCharacterTitle` 0x006A6680), confirmed by ACE's 0x002B (title, 1), 5 s, lane Query. **Cheat-free:** ACE's `Player.AddTitle` grants any title its `CharacterTitle` enum defines when the client names it (`Player_Character.cs` 326-370), so the action refuses a title the table lacks (as retail's list cannot hold one), title 0, the display title and an unknown table.
- **The dats:** EnumMapper 0x10000006 maps 873 titles and every one resolves in table 0x10000007 (`ID_CharacterTitle_NullTitle` reads empty).
- **Offline:** the stand-in sends a visit's `Titles` as ACE's 0x0029 after the PlayerDescription and answers a set-display as ACE's `AddTitle(title, true)` (`StandInWorld.Titles.cs`); the play-checks visit holds two placeholder titles, Adventurer (1, the display title) and Wayfarer (14), `TODO(s15-standin-titles)`. Play checks: `PlayChecks.PanelS15.cs`; review frame `11c-titles`.
- No glitch needed a `--retail-...` flag: the flush that clears the selection on every notice and the string table's error text for a missing title string are retail and kept.

#### 23.2.2 The meta-language's labels and choice blocks (retail-gap S15)

`StringMeta.Choice.cs` (Lifestone.Data) renders numbered labels and choice blocks, re-expressed from `_stringmeta_lex` (0x0067FAC0), `stringmeta_parse` (0x0067EFE0), `r_Var` (0x0067EAB0), `r_ChoiceBlockBegin` (0x0067EF30), `r_Flags` (0x0067E7A0), `r_ChoiceBlockEnd` and `CheckForErrorsInChoiceBlock` (0x0067E8D0, 0x0067E7F0), `RenderNodes` (0x0067D3C0), `ChooseChoice` (0x0067D1E0) and `GetMatchScore` (0x0067D080). A `#n:` label before a variable or a `{` gives it ID n (unlabelled: 0; negative allowed). A block's alternatives are text runs between `|`, each with the `[flags]` that follow it. A variable's flags are its bracketed letters, or `1` when its whole value is a base-10 integer (`wcstol` to the end; the empty string is 0) that `IsNumberSingular` (0x0067C7C0; the LanguageInfo's five flags through `CLanguageInfoInterface::IsNumberSingular` 0x00422160; English: only 1 singular) calls singular, and `b` when it is empty. The variables are collected first, so a block may bind a variable after it: the first of its ID, or for an unlabelled block with no unlabelled variable the first `#-1:` one; a negative-ID variable is not printed. The chosen alternative is the last with the best score above 0 (no flags 1; each letter the variable has, and each `!L` whose L it lacks, 2). Retail's errors are render failures: two variables of one non-zero ID, two unlabelled variables with an unlabelled block, a block with no variable to bind, two alternatives with no flags, a block with no `}`. Still unsupported (raw text and a `TODO(retailui-data)` line): `^`, `{{...}}`, a nested block or a variable inside a block, and blocks driven by gender letters (`M`, `F`). Of the 6,899 table strings, the 23 that used labels or blocks now render; `{{keepspaces}}` stays unsupported (`StringTests`; docs/retail-ui-data.md §6).

### 23.3 The effects pages, the vitae page and the indicators (a3, fix A)

**Effects** (`GameEffectsPage`; `gmEffectsUI` 0x004B8180 to 0x004B9300; one controller per page, 4 beneficial and 5 harmful, told apart by the page's property 0x1000000C, 1 or 2, in `PostInit`). Elements: the list 0x10000123 (template 0: icon 0x10000129, name 0x1000012A, time 0x1000012B; row state 1 normal, 6 highlight), the info text 0x10000126, the help button 0x100000FC (the host answers it). The layout has no dispel or remove button. The list is `RebuildList` (0x004B8F70): `CACQualities::GetEnchantmentsInEffect` (0x0058FD80, over `CEnchantmentRegistry::GetEnchantmentsInEffect` 0x005953B0) takes the multiplicative list, then the additive list (not the cooldown list, not the vitae) and duels each entry into the result (`CEnchantmentRegistry::Duel` 0x00595120: the first entry of the same spell category; `Enchantment::Duel` 0x005CBC10 keeps it when its power is higher, or equal and it started earlier), so a stronger spell of the category and the lower layers of one spell are not listed. `SpellEffectMatchesUIType` (0x004B82E0) keeps the spells whose SpellTable bit 4 (beneficial) matches the page; a spell the table does not hold is skipped. Lines are inserted by name (`GetSortedInsertionPlace` 0x004B84E0, `strcmp`, ordinal here). `EffectRules.InEffect` (Session/Contracts) compares starts on the arrival-adjusted clock.

**The time** (`EffectInfoRegion::Update` 0x004F2860): start + duration - now; with a duration of 0 or more, `H:MM:SS` from an hour up, else `M:SS`, whole seconds truncated; a permanent or overdue entry shows no text; the whole column only when `PlayerModule::SpellDuration` (0x005D4110; character options bit 0x800000, set in ACE's default 0x50C4A54A) is on. Retail updates the durations once a second (`m_nextDurationUpdate`); Lifestone rewrites a line when its whole seconds change. `UpdateSelection` (0x004B8BB0): the selected row state 6, the others 1; the info box says `ID_Effects_Info_NoSpells`, `ID_Effects_Info_SelectASpell` (table 0x10000001) or the name, a blank line and the description. `RecvNotice_EnchantmentsChanged` and `RecvNotice_PlayerDescReceived` mark the list for a rebuild (`m_bNeedToRebuild` is `GameEffectsPage._dirty`); `Update` does nothing while the page is hidden, so the rebuild happens when it shows.

**The stale info box (D32; `--retail-effects-stale-info`).** `RebuildList` returns before `UpdateSelection` when nothing at all is in effect, so when the last effect ends retail's info box keeps the ended spell's name and description and the selection stays on it. Lifestone clears both when the list empties; the flag restores retail's (§14).

**Vitae** (`GameVitaePage`; `gmVitaeUI` 0x004A75C0 to 0x004A7B80, text box 0x100001C3). `Update` (0x004A7780): percentage = 100 - (u64)(vitae x 100 + 0.5); above 0 the text is `ID_Vitae_Text_Vitae` (variable PERCENTAGE) with `ID_Vitae_Text_Skills` (PERCENTAGE) and `ID_Vitae_Text_Experience` (variable EXPERIENCE, the experience still owed) appended; else `ID_Vitae_Text_Full`. Owed = `VitaeSystem::VitaeCPPoolThreshold` (0x005C9FB0: (level^2.5 x 2.5 + 20) x vitae^5 + 0.5, truncated) less PropertyInt 0x81 (the vitae CP pool); the level is PropertyInt 0x8B, else 0x19. The vitae is `CACQualities::GetVitaeValue` (0x0058FE80: the vitae enchantment's multiplier, 1 when none); `EffectRules` (InEffect, IsEnchanted, CountKinds, TryRemainingWholeSeconds, FormatDuration, the vitae maths) holds the rules. `RecvNotice_VitaeChanged` (0x004A7AA0): when the page is hidden and the new multiplier is lower than the one held (a worse penalty, a death) the page opens (`CM_UI::SendNotice_SetPanelVisibility(0xF, 1)`); otherwise the value is taken and the page updates when shown. The description arriving and PropertyInt 0x81 changing mark the page dirty (`OnQualityChanged`). The page reads the vitae from the qualities when it is built (fix B), because the staged wiring builds it after the login description.

**The indicators** (`GameIndicators`; closes `TODO(g4-indicators-gameplay)` for three of the four, and §23.24 for the fourth). The effects (0x100000F5 type 1, 0x100000F6 type 2; class 0x10000002), vitae (0x100000F4; 0x10000006) and burden (0x100000F7; 0x10000001) indicators are `UiStateIndicator` buttons (`gmUIElement_EffectsIndicator::Update` 0x004E76E0, `gmUIElement_VitaeIndicator::Update` 0x004E6C70, `gmUIElement_BurdenIndicator::Update` 0x004E7970). Effects: state 1 when the registry holds an entry of the kind, else 13 (ghosted); the counts are `CEnchantmentRegistry::UpdateSpellTotals` (0x00594AB0: every entry of the multiplicative and additive lists, surpassed ones and layers included; a spell id from 0x8000 up counts for neither; the spell's bit 4 says beneficial). Vitae: 1 when the multiplier is below 1, else 13. Burden: `CACQualities::InqLoad` (0x0058FF60: PropertyInt 5 over `EncumbranceCapacity` of the enchanted Strength and PropertyInt 0xE6): state 14 below 1, 15 from 1 to below 2, 16 from 2. The click is the button's own action (property 0x12: 0x10000006 page 4, 0x10000007 page 5, 0x1000000C page 15, 0x10000005 page 3); a ghosted button takes no mouse. The mini-game indicator (class 0x10000004) is lit and ghosted by the mini-game page (§23.16). Character information (§21.8) is rebuilt on every `QualitiesChanged` while page 3 is shown, and `UpdateLoad` uses the enchanted Strength.

**Named TODOs.** `TODO(m3-effects-spell-table)` (the SpellTable has not loaded: the pages list nothing for spells they cannot name and list them when the table answers), `TODO(m3-effects-strings)`, `TODO(m3-vitae-strings)` (a string that does not render), `TODO(m3-effects-page-missing)`, `TODO(m3-vitae-page-missing)`. Placeholders on screen: none.

### 23.4 The item widgets and the inventory page (b1)

**`UIElement_ItemList`** (0x10000031) is a `UiListBox` whose rows are `UiItem` cells made at run time from the template element in its property 0x1000000E, in the layout of enum 0x10000038. Property 0x10000015 is the fixed number of cells (the pack's 102, the side-pack column's 7, a paperdoll slot's 1; -1 grows), 0x10000011 marks a container list, 0x10000052 single selection. Lifestone makes the cells when the list is shown (24 at once, 12 a frame); `SetVisible` of a parent does not announce itself to its descendants, so a page calls `BeginFill()` from its `OnShown`. The list hears the mouse-down a cell sends: a left button selects, a double left button is `ItemActivated`. A list whose page sets `DragSource` lets `UiDrag` carry one of its cells, and a page registers a list as a drop target with `UiDrag.RegisterTarget` (M4 2.2 s3, section 23.10); `UiInputRouter.DragElement` answers the pressed cell while a drag is on.

**Empty slot cells (M4 3.2 e).** A list that grows (property 0x10000015 of -1) with one row (0x5F of -1) is padded with empty slot cells to its width by `UpdateEmptySlots` (11.6096 0x004E4390; 11.4186 0x004E3700), and keeps one empty cell after its last item when property 0x10000017 is set. `ItemList_AddEmptySlot` (0x004E4340) makes a cell and sets its state to 0x1000001C, the empty-slot art. The container window's item row and the spellcasting window's bars are such lists. A column (0x60 of -1) only loses its trailing empties, as retail does. Every list runs it itself where retail's does: shown (`OnVisibilityChanged` 0x004E4990), resized (`ResizeTo` 0x004E49C0), flushed (`ItemList_Flush` 0x004E49F0), given an item or a spell (`ItemList_AddItem` 0x004E4A90, `ItemList_AddSpellShortcut` 0x004E4D30) or a new cell count (`ItemList_UpdateContainerListSize` 0x004E4670); `UiItemList.UpdateEmptySlots()` does the work, and `EmptyCount` counts the boxes. The pages' own calls from before are now redundant and harmless.

**`UIElement_UIItem`** (0x10000032) composes an icon as `IconData::RenderIcons` (0x0058DFB0) does: the type background (enum group 0x10000004, the lowest set bit of the item type plus one, 33 for none), the custom underlay, then the icon with the custom overlay blended over it, whose pure white pixels are replaced by the UI-effects texture (enum group 0x10000005, the lowest set bit of the effects plus one, 33 for none: the magical glow); all 32 by 32, composed once per change. The count is the template's text 0x100004F5 (nested in the selected frame, which hides by blend 0 so the count stays); the capacity and structure bars are the meters 0x10000347 and 0x10000348, hidden unless a container holds something or a structure is below full. The retail UI may not name `Lifestone.Net` types (the architecture test): item fields reach it as plain values through `WorldObject.ItemFields()` (`Session/Contracts/WorldObjectIcon.cs`). The template has a drag-accept frame (0x1000045A, hidden), which `UiItem.ShowDragRollover(true)` shows while a dragged item is over a cell that takes it; the cell's desc has no rollover states 9 and 10, so a reject shows nothing (`UiItem.DragRollover` says it). **The shortcut number and the cooldown** (`UIItem_Update` 0x004E2E60, `UiItem.UpdateExtras`): every cell that shows an object draws the number of the hotbar slot its object is on (`SetShortcutNum` 0x004E2220, the child 0x1000034A with its own digit arrays; `UiElementManager.ItemShortcutOf`, which the hotbar sets: the last slot holding the object, as `UpdateFromPlayerDesc` adds the rows in order, ghosted in the Magic mode), and a cell with a structure bar, as retail's test asks, draws its object's shared cooldown step (`UpdateCooldownDisplay` 0x004E2AB0: an object whose CooldownId is above 0 and whose cooldown runs in the player's enchantments, spell 0x8000 plus the id, `CEnchantmentRegistry::OnCooldown` 0x00595230, shows image k of 0x1000054F to 0x10000558 for k the integer part of a tenth of the per cent left plus one, none at the whole cooldown; `UiItem.CooldownStep`, `GameStackWiring.CooldownPhaseOf`). Retail updates a cell only when its object changes (`GenItemHolder::ItemAttributesChanged_s`: a stack size, a move, a shortcut number), not on a timer, so a list's step stands until it draws again; a change of the bar or of the combat mode makes every cell take its number again. The hotbar's own cells keep their own overlay (section 23.12).

**The inventory page** (`GameInventoryPage`; `gmInventoryUI` 0x10000023, `gmBackpackUI` 0x10000022). The title (the retail inventory-of-name string), the contents titles (the main pack's and a side pack's, retail strings) and the burden text "<n>%" with n = floor(clamp(load / 3, 0, 1) x 300) (`gmBackpackUI::SetLoadLevel` 0x004A7210); the burden meter takes load / 3. The page redraws only for what it shows (fix B): the description, an enchantment change, PropertyInt 5 (burden), 0xE6 (the carrying augmentations, which `SetBurden` reads) and Strength (attribute 1); a vital or option change redraws nothing. The player-cell entry is a field rebuilt when the owner changes, and the title strings are rebuilt only when the name changes. A double click on a pack item with valid locations wields it through `IActionApi.Wield` at all its valid locations. From M4 2.2 s2 the pack list shows a side pack's contents as the container model has them (`ContainerViews.TryGet` over `PlayerInventory.ItemsIn`): selecting a side pack (a click, or `GameInventoryPage.ShowContents`) lists its resolved entries in the pack's placement order under "Contents of <pack name>" (`RecvNotice_NewParentContainer` 0x004A6C90); an entry whose F745 has not landed (`ContainerViewEntry.Resolved` false) is left out until it does; the page redraws on `ContainerContentsChanged` as well as `InventoryChanged`; a foci-typed entry (ContainerType 2, OpenAC #226) is listed like any other. A double click on a pack item with valid locations wields it (as before); an item with none is used through `IActionApi.Use(guid, ActionSource.Ui)` (`ItemHolder::UseObject` 0x005898B0). A double click on a side-pack cell only opens it. A right click on any item list's cell selects the item and answers the not-built dialog "The examine panel is built in M4 3.2" (`NotInM4`). The pack list and the side-pack column are drag sources, and the player's own cell is not; the pack list (the container it shows), the player's cell (the main pack) and a side-pack cell (that pack) take a dropped item (`GameContainerDrop`).

**Named TODOs.** `m3-inventory-sidepack-contents` is closed in the model (M4 2.1 s1; the panel pages closed in 2.2 s2). `m3-use-from-pack` (closed in M4 2.2 s2: an item with no valid locations is used through `IActionApi.Use`; retail uses the double-clicked item), `m3-wield-slot-choice` (closed in 4.2 x4: a double click wields at the first free location, `CPlayerSystem::AutoWield` 11.6096 0x005617D0; a ring or bracelet goes to the free side, the right first, `WieldSlotChoice`; retail's call passes no second side, so both sides are tried: `TODO(m3-wield-second-choice)`, to confirm live), `m3-inventory-sidepack-contents` (a side pack's contents are known only from item events; no view-contents request is sent, D8), `m3-burden-capacity` (the server does not send the capacity; `PlayerInventory` derives it), `m3-itemlist-use` (closed in M4 2.2 s2), `m4-itemlist-examine` (closed in M5 7 S6, D136: a right click examines in every list, a vendor's included, through the list's owner or the UI's examiner, `UiItemList.Examine`; a vendor's row is named from the vendor's list), `m4-retail-itemlist-use` (the item list's double-click handler has no address in the docs; the use itself is `ItemHolder::UseObject` 0x005898B0), `m3-itemlist-template`, `m3-selected-object` (retail's selection is the player's one selected object; a list keeps its own), `m3-quantity-source` (how retail shows a pack stack's count with the frame hidden is not read), `m3-pickup` (a pickup from the ground is not built). Placeholders on screen: none beyond these.

### 23.5 The paperdoll and its figure (b2, b4)

**Slots** (`GamePaperDoll`, the second controller of page 7, beside `GameInventoryPage`; `gmPaperDollUI` 0x100001CD). It owns the 24 one-cell item lists and the slots checkbox 0x100005BE. The slot table is `gmPaperDollUI::GetLocationInfoFromElementID` (0x004A3B60): each list's element id to an equip-location mask and a side (1 left, 2 right); the weapon slot (0x100001DF) takes 0x3500000 (melee, missile, held, two-handed). The ammunition slot's mask (0x800000) is a string address in the decompile and is inferred. A slot shows the last `PlayerInventory.Equipped` entry whose location includes one of the slot's bits (`SetUIItemIntoLocation` 0x004A6300 over `RemakeCharacterInventory` 0x004A6930), so a multi-location item (a leather coat: chest, abdomen, upper arm, lower arm) shows in each of those slots. A worn item whose world object has not arrived is left out until it does; an empty slot keeps the layout's art. A double click on a worn item calls `IActionApi.MoveToPack(item, 0, 0, ActionSource.Ui)`: `ItemHolder::UseObject` (0x005898B0) with `DetermineUseResult` (0x00589290) = 2 for a wielded item leads `CPlayerSystem::UsingItem` (0x00563D10) to `PlaceInBackpack` (0x0055E5E0), which sends GameAction 0x0019 to the main pack; the slot empties and the pack list fills when GameEvent 0x0022 arrives (`InventoryChanged`). A worn item is a drag source, and each slot is a drop target that wields the item (`GamePaperDollDrop`, `GamePaperDoll.ClickMap`: M4 2.2 s3, section 23.10). `PostInit` (0x004A56D0) hides the nine armour slots (head, chest, abdomen, upper arm, lower arm, hand, upper leg, lower leg, foot); the checkbox shows them and hides the figure and its click mask (`ListenToElementMessage` 0x004A5FA0).

**The figure** (`PaperDollFigure`, `ICreatureView`; `TODO(m3-paperdoll-figure)` is closed for a host that serves it). The viewport 0x100001D5 shows the player's own body. `PaperDollFigure` (Client, engine-agnostic) is a `CreaturePreview` of the player's Setup, motion and script tables and current appearance (`WorldObjectFigure.FigureFields` hands plain values and an `ObjDesc`: the architecture test forbids `PhysicsDesc` in the retail UI), at heading 191.3679 (`gmPaperDollUI::RedressCreature` 0x004A3F30), holding the paper-doll rest animation at frame 1 (0 fps; `RedressCreature` passes start frame 1 to `CPhysicsObj::set_sequence_animation` 0x005101C0, retail-gap slice S16), at the player's ObjScale copied once, when the figure is made (`CPartArray::MorphToExistingObject` 0x00519870; as in retail a later scale change is not followed until the figure is made again). The camera is `PostInit`'s (0.12, -2.4, 0.88), direction 0, or `UpdateForRace`'s (0x004A4240) by the player's HeritageGroup (PropertyInt 0xBC): 6 and 7 at (0.12, -3.0, 0.88); 8 at (0.12, -3.4, 1.0); 9, 12 and 13 at (0.12, -3.4, 0.88); the Olthoi also take their own animation; the other heritages keep `PostInit`'s. The light is CharGen's (ambient 0.3, a distant light towards (0.3, 1.9, 0.65)). `ICreatureView` (version, preview, camera, backdrop) is what `CharGenViewportBinder` draws: `Cg3DViewModel` and `PaperDollFigure` implement it, so one binder serves both pages; `ICg3DViewHost.AttachFigure` (a default method that answers null) is `RetailUiLayer`'s `AttachView`.

**Lifecycle and z-order.** `GamePaperDoll` makes the figure at the page's first show (never at construction) and hands it to the host; it is made again only when the player's ObjDescEvent arrives or an item is worn or taken off (`RecvNotice_PlayerObjDescChanged` 0x004A46C0), in `Step`, so only while the page is shown; nothing steps the figure (a held pose). A served figure opens as retail does: the nine armour slots hidden, the viewport and its click mask shown; the checkbox swaps both ways without rebuilding. The viewport's picture sits on the viewport's own surface (§17), above the page's; the slots lie inside the viewport's box, so with a served figure each slot list and the checkbox own a surface (`UIElement::SetShouldOwnObject`), drawn after the viewport's in tree order: the slots show over the figure, which is drawn on creature mode's black.

**Deviation.** A host with no `CharGenSetup.View3D` / `ViewHost` serves no figure: the page then opens on the slots view (the armour slots shown, no figure) with `TODO(m3-paperdoll-figure)` logged, where retail always opens on the figure (§14). `GamePaperDoll.FigureBuilt` decides it.

**Retail-gap slice S16** (2026-11-22; brief and sources in the build notes, `cache/ui/build/S16-paperdoll/`). The three rows the gap review carried (`m4-paperdoll-figure-select`, `m3-paperdoll-tooltips`, `m3-aetheria`) were already closed (M5 7 D122, M5); S16 closes what was left of the page:
- *The view.* Creature mode draws at its own vertical field of view, π/4 (`CreatureMode::CreatureMode` 0x00454430; `PrimD3DRender::SetFOVInternal` 0x0059BB50 builds the projection with the vertical angle), not the game's `--fov`: only portal space uses the SmartBox's (`UseSmartboxFOV`). Before S16 the paperdoll's and character creation's figures were drawn tan 30° / tan 22.5° = 1.39 times too small. A sharp view (`CreatureMode::UseSharpMode`, called by the paperdoll's `PostInit`, `gmCG3DView::Initialize` 0x004EF3F0 and the barber's `InitializePage` 0x004E0CD0) draws at mip LOD bias -1.4 (`CreatureMode::Render` 0x00452A10, `RenderDeviceD3D::SetMipmapLODBiasForAllSamplers` 0x005A0D60). `ICreatureView.FieldOfViewRadians` and `SharpMode` (`CreatureModeRules`) carry both; the binder sets the lens and, because the surface shader picks its level with `textureLod`, the bias goes in as the creature-mode variant's instance uniform `ac_mip_bias` added to the computed level (the viewport's `TextureMipmapBias` stays 0). This changes character creation's figure size too, to retail's.
- *Selection.* A new selection flashes the figure's parts it covers (`RecvNotice_SetSelectedItem` 0x004A51E0, `GetSelectionMaskFromObject` 0x004A4EC0, `BeginPartSelectionLighting` 0x004A4FC0, `UpdatePartSelectionLighting` 0x004A46D0, `ApplyPartSelectionLighting` 0x004A4010; `PaperDollPartLighting`): bright (emissive 0.99, diffuse 1.0) at once, dark (0, 0.35) 0.2 s later, the parts' own 0.4 s after; the player lights every part; a ring or a weapon none, and a running flash then runs out. The pair reaches the drawing as per-node instance uniforms of the creature-mode variant (`ac_part_light_on`, `ac_part_luminosity`, `ac_part_diffuse`; `CPhysicsPart::SetLighting` 0x0050EED0 replaces the emissive and diffuse of every surface of the part). The slots follow the one selected object (`UIElement_ItemList::RecvNotice_SetSelectedItem` 0x004E41F0) and a click on a slot selects its item; the page opening on an existing selection flashes nothing; a hidden page ends its flash. The shell's selection is read through `GamePaperDoll.SelectedProvider`, wired in slice S16's seam.
- *The figure's mouse.* With a target mode on, the left click runs it on the player, whatever part it is on, and selects nothing (`ClientUISystem::ExecuteTargetModeForItem(GetPlayerID())` 0x005658D0); the right click selects before it examines. The figure is a drag source (message 33): the worn item under the mouse is carried as the slot cell that shows it (a `UiDrag` press source, `IUiDragPressSource`), so released on a pack it is taken off. The drag-over overlay 0x1000046D (a 32x32 field under the mask) takes state 0x10000040 for a legal item, 0x10000041 for one not legal and not blocked by itself, and 0x1000003F when the drag leaves (`HandlePaperDollDragOver` 0x004A3DE0, `IUiDropHover`, which the toolbar's inventory button's overlay shares, section 23.10). Only a target the drag's source hands its release to hears the drag (a hotbar shortcut keeps its own release, so the body shows nothing for it). An item not held but in sight (an open container's, the ground's) is judged as a held one and worn from there (`GameDrops.HeldOrVisible`, section 23.10); one neither held nor in sight shows refuse, as its release is refused. The figure follows a PlayerDescription too: `RecvNotice_PlayerDescReceived` (0x004A4750) runs `UpdateForRace`, so the heritage's camera is read again.
- *Wear legality* (`PaperDollWearRules`, `CPlayerSystem::AutoWearIsLegal` 0x0055FCB0) on the figure and on the head, shirt, hand, pants, foot and cloak slots (mask within 0x80001FF; the six body-armour slots wield through `AutoWield`, with no priority test): on a slot it is asked only at the release (`AcceptDragObject` 0x004A3E80, `AutoWear` aloud), not over it, where retail tests the locations and `AutoWieldIsLegal` (`OnItemListDragOver` 0x004A45E0), so a covered item shows accept over its slot and is refused with its line when released. A worn item whose clothing priority overlaps is "The %s is already being worn", another worn item at the item's locations with an overlapping priority "You must remove your %s to wear that", an overlap with none found a silent refusal; without an overlap the item is legal even when worn already (retail asks the server again). The stand-in sends no clothing priority (`TODO(paperdoll-standin-priority)`, logged once when it wields a wearable), so offline every wearable is legal; the two lines are proven by unit tests.
- *Names.* A filled slot's tooltip names its item NAME_APPROPRIATE, and a stack above one NAME_PLURAL with the count in front ("5 Apples"; `UIElement_UIItem::UpdateTooltip` 0x004E2940, `UiItem.TooltipOf`, over the material and the description flags the cell's `UiItemIcon` carries). Every window that names an object builds the name with one owner, `RetailObjectName` (`Client/RetailUi/Core/`, `ACCWeenieObject::GetObjectName` 11.6096 0x0058F510): the slot tooltips, the wear lines, the toolbar's selected-object name (a single object too, `gmToolbarUI::HandleSelectionChanged` 0x004C0010), the placement lines (`GamePlaceRules`, which the world keys' place, give and drop go through), the item use's lines, the world and radar tooltips, the book title, the examine window's material words and the vendor's name line. The rule: with `_playerIsBackpack` the player is "Backpack"; the appropriate name of a stack above one is its plural, the plural name when not empty, else the name with "es" after a lower-case s and "s" otherwise, and an empty name's plural is returned empty at once; a material (MaterialType above 0, as a signed number) goes in front, every copy of its name first taken out of the name and the rest trimmed only when something was taken (`PStringBase::replace`, `trim(1, 1)`); last, a hidden admin's leading "+" goes. The material's name is the UI's lookup, `UiServices.MaterialName`, over the one dat reader `ItemEnumMaps` (`MaterialTypeToString` 0x005CE450 reads enum 1 of the master map's group 0x10000001, which the user's dat resolves to the DidMapper 0x25000005 and the DualEnumIDMap 0x27000000, '_' as spaces). As `EnumIDMap::GetName` (0x00415C90) does, a found client name ends the search, so an empty one hides the internal table's. **The plural ending (glitch fix):** retail adds "es" only after a final lower-case s, so a stack of Box reads "Boxs"; Lifestone adds "es" after an s or an x in every window (`RetailObjectName.Plural`), and `--retail-object-plural` (`UiRetailGlitches.ObjectPlural`, part of `--retail-ui-glitches`) restores retail's. The ending travels with the UI's name lookup (`UiServices.MaterialName` is an `UiNameLookup`, which carries the shell's flag), so the placement rules, the tooltips, the toolbar and the vendor name a plural alike without a flag of their own; the vendor's G9 (section 23.11.1) and the house tab's fixed ending are this rule, one owner. A miss (a host without dats, a type the dat does not name, or one it names with an empty word) logs `TODO(material-name)` once per type and leaves the material out, where retail writes an empty word and a space: a loud stub, not a fidelity fix, so no flag restores it (the user's dats hold no empty name). The placement rules are pure over the game state, so each rule that writes a line takes the caller's lookup, and the shell's drops, pick-ups and world keys pass `UiServices.MaterialName`. The vendor names its rows with the same rule; an empty name's plural stays empty there too. As retail, the tip is set only when the slot is set, so a stack fired down keeps its old plural until then. Checks: `RetailObjectNameTests` (the whole rule as one table, and the plural ending through the shell's lookup), `ItemEnumMapsTests` (the dats' names, and no empty one), `GameStackSplitTests` (a single Gold Ring and a hidden admin on the toolbar), `StackDropTests` (a placement line with the dats' "Gold", through the shell's drop), `PlaceInBackpackRulesTests` (the containers line names the player as retail), `ExamineItemWordsTests` (the examine window over the one lookup), `VendorRulesTests` (the vendor's line, an empty name).
- *The checkbox's targets* (closes `m3-paperdoll-checkbox-targets`): the handler toggles the members at +1640 and +1652, two of the viewport, the click mask and the overlay; the layout settles it (the mask is a mouse-visible button over the armour slots, the overlay its child): the viewport and the mask, as built.
- *Offline.* `StandInServer.UnlockAetheria(bits)` sends ACE's 0x02CD for int 322 (a host call, a placeholder: `TODO(paperdoll-standin-aetheria)`). Five play checks (`PlayChecks.PanelS16.cs`) drive the real mouse at the click map's pixels (`GamePaperDoll.TryGetPartScreenPoint`); three review frames: `doll-select-flash-standin`, `doll-sigils-standin` (the slots view), `doll-drag-accept-standin` (the unworn coat carried from the pack over the body, legal in retail too; the worn coat's own overlay is report-only, since a live server's priority makes it blocked by itself). The paperdoll's binder runs after the UI layer's frame (process priority 26), so the figure draws the flash of the frame it is in.
- *Re-select.* Selecting the selected object again flashes nothing, as in retail: `ACCWeenieObject::SetSelectedObject` (0x0058D110) sends its notice only when the id changes, and every caller passes its reselect flag as 0.
- *The player's own drag.* An uncovered part names the player (`GetUpperInvObj` 0x004A4AC0 returns the player when no worn item covers the part), and `PrepareDragIcon` (0x004A48F0) takes any object in the weenie table, so retail drags the player's own icon: Lifestone carries a hidden cell of the slots' template under the click mask that shows the player (`GamePaperDoll.SelfCell`), and each target answers it with its own rule, and the drop is never sent. The main pack's list gives "You cannot place yourself in your inventory!" (`UIElement_ItemList::AcceptDragObject` 0x004E4EE0). A side pack, or a release over the player in the world view, gives "You cannot place yourself within a container!" (`ItemHolder::AttemptToPlaceInContainer_IsItemLegal` 0x00587EF0). The world view elsewhere gives "You must first pick up the NAME" (`ItemHolder::AttemptPlaceIn3D` 0x00589430). Closes `paperdoll-drag-self`.
- *Translucency.* `CPhysicsObj::makeObject` (0x00514FB0) runs `MorphToExistingObject` (0x00510580), which copies the player's original translucency (the physics description's) onto the figure and, when it is not 0, onto every part; a redress keeps it, as it keeps the scale (`PaperDollFigure.Translucency`, `ICreatureView.Translucency`). The view draws it as the world draws a part translucency material (`PartTranslucencyRules`): at 1 the parts are not drawn; between 0 and 1 each part draws its blended twin with the part material's alpha 1 − t in place of the surfaces' (`CharGenViewportBinder`, the creature-mode shader's per-node `ac_part_material` and `ac_part_alpha`). Closes `paperdoll-figure-translucency`.
- *Named, logged once:* `paperdoll-standin-priority` (the stand-in, on a wearable's wield). One glitch fix with a switch: the drag-over over the figure shows the refuse mark quietly while the ready test fails, where retail asks that test there without its quiet flag and prints its line on each move (`UiRetailGlitches.PaperDollReadyLine`, value 1 << 59, `--retail-paperdoll-ready-line`, in `--retail-ui-glitches`).

**Named TODOs.** `m3-paperdoll-part-lighting` (`ApplyPartSelectionLighting` 0x004A4010; closed by S16), `m3-aetheria` (`UpdateAetheria` 0x004A41C0; closed in M5: the sigil slots show by the player's int 322), `m3-paperdoll-clickmap` (`CreateClickMap` 0x004A4BC0; closed in M4 2.2 s3 for the slots: `GamePaperDoll.ClickMap` gives each slot's element, `EquipMask`, side and drop rule; the figure's body-part select and examine stay open as `m4-paperdoll-figure-click`, item 3.2's examine), `m3-paperdoll-tooltips` (`UpdateItemSlotTooltip` 0x004A5200; closed in M5 7 D122), `m4-paperdoll-figure-select` (the figure's left click selects; closed in M5 7 D122, retail's target-mode branch left as `m5-paperdoll-target-mode`, closed by retail-gap S01, section 23.16, and S16), the figure as a drop target (`AcceptPaperDollDragObject` 0x004A4DE0, M5 7 D122), `m3-paperdoll-checkbox-targets` (closed by S16), `m3-paperdoll-sharp` (`CreatureMode::UseSharpMode`; closed by S16), `m3-paperdoll-scale` (ObjScale; closed by S16), `m3-paperdoll-figure-data` (no player object or Setup yet). The ammunition slot's mask 0x800000 has a second witness: the same misread constant in `ACCWeenieObject::IsContainer` (0x004A48A0) against the description flags, where ACE's `ObjectDescriptionFlag.RequiresPackSlot` is 0x00800000; ACE's `EquipMask.MissileAmmo` is 0x00800000.

### 23.6 The spell page: spellbook and components (b3)

**The page** (panel 13, 0x10000190) is a `UIElement_Panel` with two tabs: the spellbook (tab text 0x100002A9, element `gmSpellbookUI` 0x1000002E at 0x100002AC, the default) and the components (0x100002AA, `gmSpellComponentUI` 0x1000002F at 0x100002AD). The toolbar's spells button (0x10000198) toggles it. `GameSpellbookPage` and `GameComponentsPage` find their children and hear the tab element's messages; the tab's visibility message builds it, as the skills tab does.

**The spellbook.** The known spells (`Spellbook.Spells`) are planned when the tab shows or the book changes (filter `gmSpellbookUI::IsFilteredOut` 0x0048B190; order by display order, `GetSortedInsertionPlace` 0x0048B720, ties by spell id here) and written to the item list 0x10000295 eight a frame, in place (a cell already showing the right spell is left alone; surplus cells are deleted 24 a frame). Icons and names come from `IGameSessionView.Spell(id)`; while it answers null (the SpellTable decodes on a worker) the list stays empty and fills when the table arrives. The filter word: school bits creature 1, item 2, life 4, war 8, void 0x2000; level bits 0x10 (level 1) to 0x800 (level 8) and 0x1000 (level 9); a spell with no rough level (its first component is no scarab) is filtered out. The layout has no selected-spell name or details (its two texts are captions), so a selection is the cell highlight; a learned spell (GameEvent 0x02C1) is selected and scrolled into view (`RecvNotice_SpellAdded` 0x0048BBB0).

**Retail gap S09: the filter send, delete, the right press and the double click.** The filter word is the session's (`Spellbook.Filters`, retail's player module): a filter click (`gmSpellbookUI::UpdateFilter` 0x0048B8C0) flips only the pressed button's bit in the book's word and, when the word changed, sends GameAction 0x0286 SpellbookFilter (`CM_Character::Event_SpellbookFilterEvent` 0x006A2850; `IActionApi.SetSpellbookFilters`, Sent: ACE's `HandleSpellbookFilters` stores it and answers nothing, and the next description carries it). The list is rebuilt with the clicked word at once (retail stores the word before it sends, `UpdateFilter` 0x0048B8C0), and the book takes it at the send, which may wait for the next pump. Every bit no button sets stays as the book holds it, so level 9's 0x1000, which `IsFilteredOut` reads and no button of `UpdateFilter` sets, survives every click. A refused send (outside the world) puts the buttons back to the book's word and warns once. ACE's SetCharacterOptions 0x01A1 reads and discards the word (`GameActionSetCharacterOptions.cs` 39-40), so 0x0286 is its only save. **Delete** (0x100002A5, `DeleteSpell` 0x0048C030) asks retail's Yes/No question naming the selected spell (a Confirmation in the default queue; the text is the exe's sprintf, `SpellPageRules.DeleteQuestion`), and Yes (`DeleteSpellDialogCallback` 0x0048BEF0) sends GameAction 0x01A8 RemoveSpell (`CM_Magic::Event_RemoveSpell` 0x006A4040, `IActionApi.RemoveSpell`). ACE (`HandleActionMagicRemoveSpellId`) removes a known spell and answers GameEvent 0x01A8 MagicRemoveSpell, which the reducer applies (`ClientMagicSystem::Handle_Magic__RemoveSpell` 0x00568630: `SpellbookChange.Removed`, published whether or not the book held it); the list rebuilds and the spell bars drop it (section 23.8). A learned spell is selected and highlighted only when the filter shows it (`RecvNotice_SpellAdded` 0x0048BBB0 over `SetSelected` 0x0048B820). **Retail's glitch (fixed by default):** after a rebuild (a description, a removal or a filter click: `UpdateFromPlayerDesc` 0x0048BDD0) retail highlights no cell (`AddSpell` 0x0048BA80) while the selected id stays; a click or a learn highlights again, so Delete asks about a spell no cell shows (one a filter hides, or one already removed) and each click queues another question. Lifestone keeps the highlight, asks only about a spell the list shows and the book knows, one question at a time, and lets go of a removed spell; `--retail-spellbook-delete` restores retail's. A **right press** on a spell selects it too (`ListenToElementMessage` 0x0048C2B0, param 8); its other half, retail's spell examine (`UIElement_ItemList::ListenToElementMessage` 0x004E59E0 to `ClientUISystem::ExamineSpell` 0x00565810), is the list's own and opens the examine window's spell window (section 23, "The spell window"); the page does not take the press. A **double click** sends `CM_Magic::SendNotice_AddSpellShortcut` (0x006A4190): the spell goes to the end of the open spell bar (section 23.8).

**The components.** Seven category titles (scarabs, herbs, gems, alchemical, talismans, tapers, peas; `gmSpellComponentUI::PostInit` 0x0048A4C0) over list templates 0 (title 0x10000466) and 1 (row 0x10000467: icon 0x10000468, name 0x10000469, count 0x1000046A, buy rate 0x1000046B). The tracker is the pack (`SpellPageData.CarriedComponents`: items with ItemType 0x1000 in the main pack and the known side packs, which the `/fillcomps` fill reads too, section 23.11.2), summed by weenie class; the category comes from the pinned component map (`SpellPageData.CategoryOf`, pinned against the SpellComponentTable's types by a test; Chorizite and Moo Juice are potions); the desired amount is keyed by weenie class id (`SpellPageData.DesiredComponentAmount`; outside 0 to 5000 it shows 0). **Retail gap S09, the buy rate.** Leaving the box (`gmSpellComponentUI::ListenToElementMessage` 0x0048A700, message 0x2F with param 0) reads the text (`SpellPageRules.ParseBuyRate`): 0 to 5000 (`Spellbook.MaxDesiredComponentLevel`, the bound of 0x0048A700 and `PlayerModule::SetDesiredCompLevel` 0x005D5A90) sends GameAction 0x0224 SetDesiredComponentLevel (`CM_Character::Event_SetDesiredComponentLevel` 0x006A3170; `IActionApi.SetDesiredComponentLevel`, Sent: ACE's `HandleSetDesiredComponentLevel` keeps a spell component's row, removes it for 0 and answers nothing) on every focus loss with a valid number, changed or not, as retail; the book keeps the amount at the send and the box shows it. Any other number, or a refused send, puts the kept amount back. A stored amount outside 0 to 5000 shows 0 and is repaired once per description with a send of 0 (`UpdateBuyRates` 0x0048A310). **Retail's glitch (fixed by default):** retail reads the box with `wcstol` base 0 (`PStringBase<unsigned short>::to_int32` 0x00489EC0), and the box takes digits only (`UpdateComponents` 0x0048ABF0 sets `NumberInputFilter` 0x00466520, as Lifestone does), so a leading 0 reads octal ("050" is 40, "08" is 0), and leaves the typed text in the box; Lifestone reads decimal and shows the kept amount; `--retail-buy-rate-parse` restores retail's. An existing fix with no flag: retail's `UpdateBuyRates` refreshes only the first row's box at a description (its loop stops at the first row with its "null" class id); Lifestone rewrites every row from the book. ACE's SetCharacterOptions 0x01A1 discards the desired table it reads, so 0x0224 is its only save. `Session/Contracts/SpellPageData.cs` hands the weenie class, the component flag and the desired amount over as plain values (the retail UI may not name `Lifestone.Net`).

**Named TODOs.** `m3-spellbook-unknown-spell` (a spell in the book but not in the SpellTable is left out, as retail's `InqSpellBase` fails for it), `m3-component-icon` (narrowed in M4 4.1 v4, below), `m3-component-category` (a class outside the pinned map is listed under peas), `m3-component-zero-rows` (no row for a component the character wants but does not carry), `m3-component-strings`, `m3-components-template`. Placeholders on screen: the component icons without dats (the pack object's own).

**The component icons (M4 4.1 v4).** A row draws the SpellComponentTable's icon (`gmSpellComponentUI::MakeIcon` 11.6096 0x0048A250 over `SpellComponentTable::InqSpellComponentBase` 0x0048A1F0), as retail does, through `ISpellComponentIcons`. `GameSession` implements it: `UseStatTablesFrom` loads `SpellComponentTableData` and `ComponentIcon(id)` answers the entry's `IconId`. Without dats the page falls back to the pack object's icon and logs `TODO(m3-component-icon)` once. The table differs from the weenie's own icon for two components: Powdered Azurite (table 0x060013D9, the Powdered Agate's picture; weenie 0x06001907) and the Banyan Talisman (table 0x0600190A; weenie 0x06003161). Retail's page draws the table's, so Lifestone draws the table's.

### 23.7 Checks and frames

**Frames.** `PanelFramesPlan.FramesFor` lists the pairs (page, tab button): 11 attributes (tab 0x10000228) and 11 skills (0x10000229), 13 spellbook (0x100002A9) and 13 components (0x100002AA), then 7, 4, 5 and 15 once each: eight frames for the six pages with controllers. The names say the tab (`11a-attributes`, `11b-skills`, `13a-spellbook`, `13b-components`; the others `<id>-<name>`), saved as `<frames dir>/<W>x<H>/panels/<name>.png` (gitignored, derived from the dats, never committed). `PanelFramesPlan.OpenTab(frame, pageElement)` opens the tab as a click does (`UIElement_Panel::OpenTab`); the play-checks' frame phase (`PlayChecks.Panels.cs`, with `--play-frames`) and `--play-panel-shots` (`PlayMode.PanelShots.cs`) both call it before the shot. `every-registered-panel-page-has-its-frame` counts the pairs (`captured=8/8 pages=6`).

**Play-checks** (the stand-in; each page's hook opens its page, judges, and closes it, leaving the host closed). `every-page-of-the-panel-host-is-built` and `the-panel-controllers-are-wired-after-the-shell` (s0). Attributes: `the-attributes-tab-shows-the-stand-ins-strength-and-max-mana` also compares the value colours of the Strength and Max Mana rows with the rule of `AttributeInfoRegion::Update` and `Attribute2ndInfoRegion::Update` on `StatValues`' numbers (R18; `strength_colour=1 want=1`, `mana_colour=1 want=1` with vitae -3). Skills: `skills-tab-lists-the-skills-and-shows-war-magic-as-the-read-model-has-it`. Effects: `effects-page-4-...` (beneficial spells in name order with times) and `effects-page-5-...` (harmful: `lines > 0` and the line is spell 230, Vulnerability Other II, which the stand-in's probe enchantments add). Vitae: `vitae-page-states-the-penalty-percentage-and-the-experience-owed-and-the-vitae-indicator-is-lit` (multiplier 0.95, percentage 5, the page text holds "5%" and the experience `EffectRules.VitaeExperienceOwed` gives, the indicator in state Normal). Indicators: `the-effects-indicator-is-lit-by-the-registry-and-its-click-opens-page-4`, `the-burden-indicator-shows-the-load-state-the-read-model-gives`. Inventory: the pack's items in order, a stack's count, the player's cell, the side packs, the burden and the title, and `the-inventory-page-closes-and-draws-nothing-while-hidden`. Paperdoll: the stand-in's wielded items in their slots as the model has them (the coat in four), a slot emptying when its item is taken off, nothing drawn while hidden, and `the-paperdoll-opens-on-the-players-3d-figure-served-to-its-viewport-with-the-armour-slots-hidden`. Spell page: `the-spellbook-lists-the-known-spells-that-pass-the-filter-in-retails-order-as-the-book-has-them`, `the-components-tab-lists-the-packs-components-by-category-with-summed-counts`, `the-spell-page-closes-and-draws-nothing-while-hidden`. Drag (M4 2.2 s3): `drag-item-to-side-pack` (the real router with mouse events: an Escape-cancelled drag changes nothing; a drag to the first side pack's cell shows the accept frame, moves the item through the Action API, and the session's inventory model has it in that pack).

**What the spellbook check proves (fix B, R5).** The stand-in's `StandInPlayerStats` carries `ProbeSpellbook` (40 real spell ids: the lowest id of each school and rough level 1 to 8, with the filter bits each needs, taken by hand from a dump of the retail SpellTable), `ProbeUnknownSpell` (60001, not in the table), `ProbeSpellbookFilters` (0x3FFF with the level 8 bit cleared: 0x37FF) and `ProbeEnchantments()` (spell 230 and the vitae, spell 666, multiplier 0.95). Both description paths (the synthetic `Description(stats)` and a replayed recording, `RecordedFor`) reach `StandInSessions.WithProbe`, which replaces a recording's spells and filter word with the probe's and appends the probe enchantments to its registry (144 recorded entries untouched: `registry=146`); logged once as `TODO(m3-standin-probe-spellbook)`, a placeholder. The retail table has no spell with rough level 0 or above 8 and none the default word hides (6266 spells), so "hidden by the filter" is the level 8 bit cleared in the word sent (5 of the 40) and "no level" is the id the table lacks. The check judges `listed > 0`; `listed == 35`, counted from the probe rows' bits and the word sent, not the page's `IsFilteredOut`; no hidden row and no unknown id listed; the first ids `[2092, 2120, 59]` and the last `234` fixed; the table's `DisplayOrder` rising along the list; cells equal listed. `PlayExpectations.For(recorded, stats)` derives the expected effect count and vital maxima from the description as sent (the vitae lowers them), on both paths.

**Tests.** Client tests per panel over the real layout and a scripted description: `GamePanelsTests`, `NotInM3Tests` and `GameShellG4Tests` (the seam), `GameAttributesTabTests`, `GameSkillsTabTests`, `EnchantmentRulesTests`, `QualityFilterDataTests`, `SkillRulesTests`, `GameEffectsPageTests`, `GameInventoryPageTests`, `GamePaperDollTests`, `GameSpellPageTests` (spellbook and components) and `PanelLayoutDumpTests` (the six layout dumps). The 247-spell fill test (`A_book_of_247_spells_is_written_over_frames_in_bounded_units_of_work`) judges work, not time: per unit at most `SpellsPerFrame` written and no more cells created, 31 units give or take one, a unit under 250,000 allocated bytes, 247 cells occupied at the end; the times are printed, report-only.

**M3 3.2 additions to the frames and checks (§23.8).** `PanelFramesPlan.WindowFrames` lists the combat windows' frames, `c1-combat` and `c1-powerbar`, taken in melee mode through the UI's own notice (never a session action) with the power bar begun by hand at a placeholder 0.6 (M3 only; from M4 1.3 the attack begins it, and `c1-powerbar` is taken during a real attack, see below); `PanelFramesPlan.SpellcastingFrame` (`c2-spellcasting`, Magic mode) joins them in `AllWindowFrames`, which `--play-panel-shots` uses. The play-checks' frame phase saves `WindowFrames` under `<frames dir>/panels/` (log line `window frames done captured=2/2`, separate from `panel frames done captured=8`), and `--play-panel-shots` saves all three after the pages (they count in its `panel frames done captured=N`). The spellcasting shot opens the first tab that holds spells (`FirstTabWithSpells`; play keeps retail's first tab). Play-checks: `PlayChecks.PanelC1.cs` (`the-combat-button-puts-the-player-in-melee-mode-and-the-combat-window-shows-with-the-melee-button`, `magic-mode-hides-the-combat-window-and-shows-the-magic-button`, `the-mode-button-returns-to-peace-and-hides-the-windows`) and `PlayChecks.PanelC2.cs` (six); the shell check `a-combat-button-opens-the-not-in-m3-message` is gone. Tests: `GameCombatPanelTests` (10), `GameSpellcastingPanelTests` (9) and `PanelLayoutDumpTests` (the three window dumps).

### 23.8 The combat windows (M3 3.2)

*The stance rules (M3 4.2 p3).* `CombatModeRules.Toggle` ports the two refusals of `ClientCombatSystem::SetCombatMode` (11.6096 0x0056CB80) in retail's order: `CompatibleCombatMode` (0x0056B2C0; `CombatModeRules.Compatible`: missile needs a missile weapon 0x400000, magic needs a held item 0x1000000, melee fails when the melee, missile, held and two-handed slots 0x3500000 hold something but the melee and two-handed slots are empty), the line "You can't enter <mode> mode while wielding the <item>" (silent when the item is unknown, as retail returns); then portal space ("You can't enter combat mode while in portal space", `CombatModeRules.InPortalSpace`, counted from `TeleportAnnounced` only). The toolbar reaches it through `DefaultMode`, so `Compatible` cannot refuse a press today; it is the rule for a later chooser. Named, not coded: `TODO(m3-combat-pending-mode)` (retail holds a request while motions are pending), `TODO(m3-portal-space-flag)`, `TODO(m3-combat-mode-word)` (`CombatEnumMapper::CombatModeToString` 0x005CAAF0 not read). A double click on a held item in combat is refused by `CPlayerSystem::AutoWieldIsLegal` (0x0055FAD0): "Cannot hold <name> while in combat", nothing sent (`TODO(m3-wield-held-rule-bit)`: the bit is read as ItemType Caster, not confirmed from the virtual getter). Deferred and named: `TODO(m3-attackable-rule)` (`ItemHolder::UseObject` 0x005898B0), `TODO(m3-cast-free-hands)` (0x00567C90), `TODO(m3-select-next-attackable)` (`CPlayerSystem::SelectNext` 0x00560710), `TODO(m3-cursor-per-mode)` (`ClientUISystem::UpdateCursorState` 0x005653D0). The examine window's re-ask in combat (`gmExaminationUI::UseTime` 0x004AB8B0) is built: section 23, "The re-ask, the creature view and the words".

Item 3.2 builds the three windows of the combat UI and the toolbar's combat buttons. They are **windows of the gameplay layout** (`classic_gameplay`, root 0x10000495), not host pages: gmCombatUI (class 0x1000000C) is element 0x1000005C and gmSpellcastingUI (0x10000015) is element 0x10000061, both children of gmFloatyCombatPanelUI (class 0x10000054) element 0x100006B5; gmPowerbarUI (0x1000000F) is element 0x10000044 inside the SmartBox frame 0x1000049A. Code: `Client/RetailUi/Panels/GameCombatPanel.cs`, `GamePowerBar.cs`, `GameSpellcastingPanel.cs`, the hooks `GamePanels.C1.cs` and `.C2.cs` and `Toolbar/GameToolbar.cs`; plan and slices: `docs/milestones/m3-plan.md` §4.8. The subtrees are dumped to `cache/m3/3-2/layout-combat.txt`, `layout-powerbar.txt` and `layout-spellcasting.txt` by `PanelLayoutDumpTests` (a dat test; gitignored). Classes held: combat 0x01 0x03 0x07 0x0B 0x0C 0x11 0x1000000C 0x10000035; power bar 0x03 0x07 0x0C 0x1000000F; spellcasting 0x01 0x03 0x08 0x0B 0x0C 0x10000015 0x10000031 (`UIElement_ItemList`).

**The seam.** A floaty window that is not a host page is not an `IGamePanel` and is registered under no panel id: its class is an element of its own, registered in `RegisterC1Classes` (`GameCombatPanel` 0x1000000C, `GamePowerBar` 0x1000000F, `UiFloatyCombatPanel` 0x10000054, shared with the spellcasting window) and in `RegisterC2Classes` (`GameSpellcastingPanel` 0x10000015), and its end of life is `UiElement.OnDeleting`, so `GamePanels.Dispose` has nothing to do and the `HandlerCount` test holds. The `QueueC1` and `QueueC2` factories only hand the elements the session and return null. Until 3.2's slice s0 the three classes were plain containers (`GamePlayScreen.RegisterClasses`, so a login logged no stand-in warning) and the power bar was the "stays loud" class; it is no longer. **Hidden until staged (review R9):** `PostInit` of `GameCombatPanel` and `GameSpellcastingPanel` hides the window (the layout shows them by default and they are shown by mode in `Attach`, inside the staged unit after the shell's other controllers), so the shell cannot draw a spellcasting window in non-combat while it builds; a test fails without it.

**The toolbar's combat buttons.** The four combat-mode buttons 0x10000192-0x10000195 answer `gmToolbarUI::ListenToElementMessage` (11.6096 0x004BFB20) with `ClientCombatSystem::ToggleCombatMode` (0x0056D610): from non-combat it asks `IActionApi.SetCombatMode(ActionSource.Ui)` for `GetDefaultCombatMode`'s mode (0x0056C050: a melee, missile or two-handed weapon gives melee or missile, from M4 1.3 by its `CombatUse` (below; `TODO(m3-combat-use)` is closed); a held caster gives magic; a held non-caster says "You can't enter combat mode while wielding the <name>" and stays in peace; nothing wielded gives melee), from any other mode it asks for non-combat. `CombatModeRules.Toggle` is the one path and calls `Actions.SetCombatMode` with the Ui source only. The layout's button for the mode shows (`gmToolbarUI::RecvNotice_SetCombatMode` 0x004BE2A0), live on `CombatModeChanged`; the notice rides the combat window's subscription because `GameToolbar` has no end of life. Examine still answers NotInM3. The same notice ghosts, in Magic mode, the number of every shortcut slot that holds an object (retail gap S09, section 23.12; the earlier reading, "the spell shortcuts outside magic mode", was a misread of `mode != 8`). The press never reaches the combat-mode guard's refusal: `GetDefaultCombatMode` picks melee for fists, a melee weapon and a two-handed weapon, missile for a launcher and magic for a wielded caster, and `CompatibleCombatMode` and `CombatModeGuard` agree with every setup of `GameCombatPanelTests` (nothing, a mace, a sword, a bow with arrows, darts, a wand, an orb, a mace with a shield, two-handed, a wand with a shield); an item in a weapon slot whose kind is unknown picks peace and asks nothing.

**`gmCombatUI` (`GameCombatPanel`; 11 functions, 11.6096 0x004CCC20-0x004CD210).** `RecvNotice_SetCombatMode` (0x004CD210) shows the window in melee (state 0x10000003) and missile (state 0x10000004) and hides it in peace and magic; with the AdvancedCombatUI option (word 1, 0x1000) it hides in every mode; melee also shows the recklessness field 0x100005EF when skill 0x32 is trained (class 2 or more). Controls: the scrollbar 0x1000004F (power, message 10: thousandths clamped to 0..1, `m_rUIRequestedPower`), the meter 0x10000050 (`RecvNotice_SetPowerbarLevel`, only for power bar mode 1), the group box 0x10000056 with the buttons 0x10000057 high, 0x10000058 medium and 0x10000059 low (a mouse down, 0x1C, requests the height; the click is `EndAttackRequest`, which from M4 1.3 sends the attack through the Action API, see below), and three option check boxes 0x10000053-55 (AutoRepeatAttack, AutoTarget, ViewCombatTarget; labels `ID_CombatPanelOption_*` in table 0x10000003), ghosted in M3 like the options page (`TODO(m3-combat-options)`, closed below). Each box's tooltip is its option's `ID_PlayerOption_<Name>_Help` of the same table (`gmCombatUI::PostInit` 0x004CCD90, the option's `SetTooltip`; the
layout has tooltips on, element 0x10000397); a token that does not resolve is `TODO(s18-combat-tooltip-string)`. The attack height buttons have no tooltip in the layout or the code.

**`gmFloatyCombatPanelUI`.** Class 0x10000054, window 0x100006B5: shown while one of its children with a panel id (the combat window, the spellcasting window) is visible (retail: `gmCombatPanelUI::ListenToElementMessage` 11.6096 0x004F64F0 and `RecvNotice_SetPanelVisibility` 0x004F6560, without the remembered-panel stack). `gmFloatyPowerBarUI` (class 0x10000053, window 0x10000613 of the gameplay root, layout tag `<PBAR>`) is the live power bar (§23.8.1); its eight bars and eight locked borders follow the UI lock (section 21.4).

**`gmPowerbarUI` (`GamePowerBar`; 12 functions, 0x004DB000-0x004DB390).** Window 0x10000044 (760x15, the bottom of the world view), hidden until `Begin(mode)`: mode 2 (advanced) shows the melee state 0x10000043 with the recklessness field 0x100005EE by skill, else 0x10000044; mode 3 (jump) 0x10000042; mode 4 (download) 0x10000045, whose text is the `DddStatus` wording (`ID_Powerbar_DDDModeText`); mode 1 does nothing. `SetLevel` acts only for the mode that began; `Finish` hides. Two windows have the class: this strip, and the floaty 0x10000613 (`UiFloatyPowerBar`, which derives from it). Retail's notices reach only the floaty, so the strip is built and never shown, and the advanced attack (mode 2) and every jump (mode 3) charge the floaty (§23.8.1). The attack begins mode 1, the combat window's meter, for a default character.

**`gmSpellcastingUI` (`GameSpellcastingPanel`; the class spans 11.6096 0x004C6400-0x004C86A0).** Shown in Magic mode (8) and hidden in every other (`RecvNotice_SetCombatMode`, 0x004C7E70; the floaty follows), from `Attach`, `CombatModeChanged` and the description. It holds **eight tabs** (page 0x100000AA to 0x100000B0 and 0x100005C3 with tab 0x100000A3 to 0x100000A9 and 0x100005C2, `PostInit` 0x004C68F0), one `Spellbook.SpellBars` bar each, on the item list 0x100000B6 of the page. A spell cell shows the SpellTable's icon, its name and the tooltip "name, new line, Double-click to cast this spell" (`SpellCastSubMenu::UpdateFromPlayerModule` 0x004C7160). Only the shown tab is built, and again only when its bar (or how many of its spells are known) changed; a favourite the character does not know is left out. **Retail gap S09.** Retail drops such a favourite from every bar and tells the server (`UpdateFromPlayerModule`'s first part over `RemoveSpellFromPlayerModule` 0x004C7000: RemoveSpellFavorite {spell, bar}), for all eight bars at every description (`RecvNotice_PlayerDescReceived` 0x004C7590) and after a removal (`RecvNotice_SpellRemoved` 0x004C75F0); Lifestone does the same, whether or not the window shows (`CleanUnknownFavourites`; closes `m3-spellcast-unknown-favourite`). ACE sends the login description before PlayerCreate (`Player.SendSelf`, `Player_Networking.cs`), so it is applied before the window is built; `Attach` runs the cleanup once when the book is known, as retail's sub-menus, which exist before the description, always do. It writes ACE's bars at a login wherever a bar holds a spell the character does not know, as retail does; ACE's `HandleActionMagicRemoveSpellId` leaves the bars alone, so the client must. A spell the book knows but the SpellTable lacks stays (retail tests `IsSpellKnown`). The first nine cells of a tab show the digits 1 to 9 of the quickslot keys (`SpellCastSubMenu::UpdateShortcutOverlays` 0x004C67D0, never ghosted; the spell list template has the number child 0x1000034A, read by a test), the rest none. The spellbook's double click (`RecvNotice_AddSpellShortcut` 0x004C8660, `AddFavorite(spell, -1, allowReplace 0)` 0x004C7C50) adds the spell at the end of the open tab with one AddSpellFavorite at the bar's count after the add (ACE clamps it to the end) and selects it; a spell the open bar already holds is left where it is and nothing is sent. A drop onto a bar selects the spell it added (`AddFavorite` ends with `SetSelected`), and a spell the player takes off a bar (dragged away, or moved off by a drop) stops being that bar's selection in both modes (`RemoveSpellFromMenu` 0x004C74E0: `SetSelected(0)`). **Retail's glitch (fixed by default):** after a removal from the book or a description retail's tab keeps the removed spell as its unhighlighted selection (`UpdateFromPlayerModule` ends with `SetSelected(m_selectedSpellID)`, 0x004C66F0) and Cast sends it (ACE refuses); Lifestone clears it, and `--retail-spellbook-delete` restores retail's. `gmSpellcastingUI::Register` is 0x004C6C20. **The death scenario's bars are on tabs II and III** (the bar id is 0-based, `docs/session.md` §32); the first tab shows what the character had.
- *Select, double click, Cast.* A left click selects a spell (`ListenToElementMessage` 11.6096 0x004C86A0 over `SpellCastSubMenu::SetSelected` 0x004C66F0: message 7 selects): the cell highlights, the name text 0x1000048B and the cast button 0x100000B2 follow (`UpdateCastButtonTooltip` 0x004C7620). A double click selects and casts (message 10), and the cast button casts the selected spell (`gmSpellcastingUI::Cast` 0x004C6C40; with none selected the chat line "You must select a spell to cast"). `ClientMagicSystem::CastSpell` (0x00568DE0) decides: a spell with the SelfTargeted flag (bit 8) is a targeted cast at the player (`FreeHandsAndCastSpell`), any other at the selected object, and with none "You must select a suitable target before casting this spell" (nothing sent). Lifestone sends `IActionApi.Cast(spell, target, ActionSource.Ui)`. No automation clicks a window (D29): the death leg sets its mode through the Action API as Host, and `--play-panel-shots` changes only the UI notices and puts them back.
- *Named TODOs.* `m3-cast-untargeted` (retail's formula targeting type, `CSpellBase::IsUntargeted` 0x00598410; here every spell that is not SelfTargeted needs a selection), `m3-cast-components`, `m3-cast-compat`, `m3-spellcast-selection-notice`, `m3-spellcast-endowment`, `m3-spellcast-unknown-spell`, `m3-cast-unknown-spell`, `m3-cast-selection-missing`, `m3-spellcast-list-missing`, `m3-spellcast-window-missing`, `m3-standin-bars-live` (the stand-in sends its bars only with its next description, so a play-check cannot list them live). Guards that fail loudly if the layout lacks a window: `m3-combat-window-missing`, `m3-powerbar-window-missing`. `m3-powerbar-strings`: the download text (`ID_Powerbar_DDDModeText`) does not render in the string tables, so it is a placeholder. Placeholders on screen: the power bar's 0.6 in its frame; the spellcasting window shows none (the endowment icon is hidden).

**The spellcasting bars' empty boxes (M4 3.2 e).** Each bar's list shows its favourites from the first cell (`ItemList_AddSpellShortcut` 0x004E4D30) and then empty slot boxes to the bar's width (13 whole cells of 439 / 32), by `UpdateEmptySlots` (section 23.4). The first tab whose bar holds no spell has the offline frame `c2-spellcasting-empty` (the developer HUD shows in the before frame and is hidden in the after frames).

**M4 1.3: the attack bar is live (`AttackPowerDriver`).** A mouse down on High, Medium or Low is `PressHeight` and the click is `ReleaseHeight` (`GameCombatPanel`); both go to `AttackPowerDriver` (`Client/RetailUi/Panels/AttackPowerDriver.cs`, the attack side of retail's `ClientCombatSystem`, engine-free). The click sends `Session.Actions.Attack(selected, height, power, ActionSource.Ui)` in melee and `MissileAttack` in missile mode; the selected guid comes from the selection through `GameCombatPanel.SelectedProvider`. With no selection the chat line "You must select a valid combat target before attacking" is printed and nothing is sent. The flow is retail's, read from the 11.6096 functions (`cache/m4/1-3/doc-notes-s1.md` has the table):

- A mouse down is `SetRequestedAttackHeight` (0x0056D640), which calls `StartAttackRequest` (0x0056CD90) when the height changed or no request is in progress. `AttemptStartBuildingAttack` (0x0056C850) begins the bar: mode 1 (the combat window's meter) for a default character, mode 2 (the floaty power bar) under the AdvancedCombatUI option, which the combat system latches (§23.8.1).
- The level rises in `UseTime` (0x0056CF40) at `GetPowerBarLevel` (0x0056BB20): the seconds since the build began over 1.0, or over 0.8 while the player's interpreted style is DualWieldCombat 0x80000046 (`TODO(m4-build-rate-dualwield)` is closed), clamped to 0..1. Retail's wait for the ready position is `TODO(m4-ready-position)` (the build never waits for the motions).
- The click is `EndAttackRequest` (0x0056CE30): the power is the slider's value or the bar's level, whichever is greater. The attack goes at once when the bar has reached the slider, the advanced UI is on, or a repeat runs; otherwise `UseTime` sends it the frame the level reaches the power. `ExecuteAttack` (0x0056C8C0) sends `CM_Combat::Event_TargetedMeleeAttack` (0x006AAB70) or `Event_TargetedMissileAttack` (0x006AACC0). A basic-UI click whose power was above the slider makes a second `ExecuteAttack` at the slider's power (`TODO(m4-attack-second-send)` is closed): ACE queues both, the first swing takes the held power and the repeats the slider's (`Player_Melee.cs` 93-96 and 368, `Entity/AttackQueue.cs` Fetch @95ef426d). The Action API's attack lane sends the second once the first is confirmed, so it leaves a little later than retail's, with the same result at the server.
- 0x01B8 is `HandleCommenceAttackEvent` (0x0056BA60): with no press held it shows the bar full at the requested power, so each repeat shows it full. 0x01A7 is `HandleAttackDoneEvent` (0x0056D250): a code 0x0036 while repeating calls `AbortAutomaticAttack` (0x0056BBD0); {0} while repeating restarts the build from 0 (`StartPowerBarBuild`, 0x0056BAF0); anything else ends the bar with `HidePowerBar` (0x0056B5F0).

`AttackPowerDriver` begins the bar for any source, not only the window: `AttackRequested` (published by `ActionApi` once per send that reaches the wire, §5) charges to the power sent, so a send from the Host or Automation source (the hunt, a tool) shows the bar too. Such a send also turns the window's own height buttons and slider to its height and power (`GameCombatPanel.OnAttackRequested`), as the attack keys do for a person. `AttackChanged` Started is the swing or 0x01B8, SwingOver the 0x01A7 {0}, and Done the 0x01A7 with a code. The driver ticks only while a build or a sent attack waits. A Host or Automation run shows the bar, but the slider re-send belongs to the combat window's own runs only (the fix slice's R1 decision).

`GetDefaultCombatMode` (`CombatModeRules.DefaultMode`) reads the weapon's `WeenieDesc.CombatUse` (1 Melee and 5 TwoHanded give melee, 2 Missile gives missile; 3 Ammo and 4 Shield are no weapon type and leave the slot to decide). When a description has no CombatUse the slot rule answers, logged once as `TODO(m3-combat-use-absent)`.

**The three combat options** (docs/retail-ui.md section 21.8 has the routing). *AutoRepeatAttack* (`AttackPowerDriver.AutoRepeat`; `TODO(m4-autorepeat-option)` is closed): `ClientCombatSystem::ExecuteAttack` (0x0056C8C0) sets the repeat flag only with the option, and ACE's `Player_Melee` and `Player_Missile` repeat only with `AutoRepeatAttacks`, so without it the swing's 0x01A7 ends the run and hides the bar. With it, a selection change while a person's run goes (an attack the server has commenced, or the bar of mode 1, with a reply pending, a press held, an attack in progress or the repeat on) sends CancelAttack, ends the repeat and hides a charging bar of mode 1 (`RecvNotice_SelectionChanged` 0x0056CAD0, called at once by play mode's selection, also between two swings). So do the WeenieError or UseDone codes 0x23, 0x36, 0x3E, 0x43 and 0x3F7 (`ClientCommunicationSystem::HandleFailureEvent` 0x00572760, `ClientUISystem::Handle_Item__UseDone` 0x005656A0). Those two cancels act only on the driver's own runs: a Host or Automation run belongs to its caller, which selects its targets itself, and ACE's CancelAttack also cancels the MoveTo (a Lifestone rule; retail has no such caller). `RepeatAttackInProgress` (0x0056B5A0), `AbortAutomaticAttack` (0x0056BBD0, for S04's Escape) and `OnJumpStarted` (`CommenceJump` 0x0056BCD0, for S22's jump) act on any run. Not read: the ready position (`TODO(m4-ready-position)`). *AutoTarget* (`AutoTargetTriggers`; `ClientCombatSystem::AutoTarget` 0x0056C9D0; `TODO(m3-autotarget-attacker-id)` is closed): the player's CurrentAttacker (instance id 11, ACE's 0x02D9) is selected when it hit or was evaded less than 15 s ago (the literal in `AutoTarget`), else the closest compass item (`CPlayerSystem::SelectNext` 0x00560710 with closer, extreme and the compass type, the search Backspace runs: the shell's `GameWorldKeys.ClosestCompassItem`, which play mode gives the triggers; with no shell nothing is selected and a warning says so once). It runs in melee or missile with the option on: on a defender notice (0x01B2, 0x01B4) with nothing selected; on entering melee or missile with no attackable selection (`SetCombatMode` 0x0056CB80, which first, whatever the option says and unless the player has himself selected, lets go of a selection that is not an attack target and moves a selected part to its owner: `GetAttackTarget` 0x0056B630, `AutoTargetTriggers.AttackTarget`); and on every clear (a kill, a click on nothing) except one the player made on purpose (`NoteWillinglyLost`: Escape's deselect, which the world keys tell through `GameWorldKeys.SelectionWillinglyLost` just before the clear, as `ClientUISystem::OnAction` 0x00565930 sets `targetWillinglyLost`) and one while the player is not present (a teleport, the log off: a Lifestone choice). The reducer's request carries the instance id when its object is known, else 0, and the triggers read the instance id themselves, as `AutoTarget` does (ACE sends the 0x02D9 before the notice). The flag test `AutoTarget` makes on the attacker is not read and is logged once (`TODO(m3-autotarget-attacker-flag)`). *ViewCombatTarget* (`CombatTargetTracking`, `ChaseCameraModel.TrackTarget`; `ClientCombatSystem::UpdateTargetTracking` 0x0056B690, `CameraSet::TrackTarget` 0x004583A0): with the option, in melee or missile, the attack target is tracked when it is attackable (`GetAttackTarget` 0x0056B630, `AutoTargetTriggers.AttackTarget`: a selected part gives its owner). Out of the head the camera looks at the pivot from the line through the target's point 0.5 m above its origin (the literal of `TrackTarget`; `CameraManager::UpdateCamera` 0x00456780), so the target stays beyond the player. The target's place is the body the screen draws. The attackable test (`AutoTargetTriggers.IsAttackable`; `GetAttackTarget` 0x0056B630, `ObjectIsAttackable` 0x0056B340): a known creature that the player neither is nor holds, then the free player-killer bit 0x200000 on it or on the player, else for a creature that is not a player its attackable bit 0x10 (a town NPC has it clear, so it is neither kept on entering melee nor tracked). Retail reads that bit only when one further weenie field is clear, a field Lifestone does not identify. A player target is refused without a free player-killer bit: retail's player-killer tests are not read (`TODO(m3-attackable-rule)`, logged once).

Named and open: the three option boxes are settable and sent with the options (M5 6 u1; `TODO(m3-combat-options)` is closed) and show their help tooltips (`TODO(m3-combat-tooltips)` is closed). `TODO(m4-attack-done-cancel)` is no CancelAttack after a server-ended run (ACE's `HandleActionCancelAttack` with no attack under way also cancels the player's MoveTo, so the extra cancel would stop a move begun meanwhile); `TODO(m4-click-without-press)` is a click with no mouse down, which starts the request itself where retail does nothing. The advanced attack and the jump bar are built (§23.8.1). A melee attack on a target more than 15 m away is cancelled by ACE once the player has walked 15 m (028A 0x003D, then 01A7 0x0036); the window shows ACE's refusal and does not retry (the hunt does, section 35).

**Frames.** `c1-combat` is the melee window through the UI's own notice. `c1-powerbar` is the combat window with its meter part way up, taken during a real attack on the stand-in's tusker (`WindowFrame.ByAttack`); a live run has no tusker and skips it (`TODO(m4-powerbar-frame-live)`). The M3 placeholder (a bar begun by hand at 0.6 with the window hidden) is gone with `WindowFrame.PowerBarLevel`, `PowerBarPlaceholder`, `DrivePowerBar`, `HideCombatWindow` and `Placeholder`.

**The vitae page and a death.** Page 15 opens by itself at a worse vitae: `gmVitaeUI::RecvNotice_VitaeChanged` (11.6096 0x004A7AA0, §23.3) sends `CM_UI::SendNotice_SetPanelVisibility(0xF, 1)` when the page is hidden and the new multiplier is lower than the one held, so the death leg's dead and lifestone frames show the vitae page open: retail's behaviour, left as is (`GameVitaePage.OnEnchantmentChanged` calls `GamePanelHost.SetPanelVisibility(15, true)`). The vitals windows follow the 0x02E9 updates through the death (0.00 at the death, 0.75 after the arrival; `docs/session.md` §32).

**Live frames** (the lead, BSD Mage at Holtburg, `--play-panel-shots`): `c1-combat` in melee (Speed/Power, Repeat Attacks, Auto Target, Keep in View, High/Medium/Low), `c1-powerbar` (the Power meter under the chat) and `c2-spellcasting` in magic (tabs I-VIII, Cast). The first spellcasting frame showed tab I empty because the death scenario's bars are on tabs II and III; the shot now opens the first tab with spells. The windows are staged by the UI's own notices, not by clicks or session actions, which the owner should know when reading the frames.

**The combat key, the refusal and the stance (M4 4.1 v3, fix2b R15, R16).** Retail's combat toggle is KEYMAP action 0x1000005A of input map 0x10000002 (`ClientCombatSystem::RegisterInputMaps`, 11.4186 0x0056AA20; the combat system registers the map at priority 1000 in every mode), bound to the accent-grave key (DirectInput 0x29) as an impulse. `OnAction` (11.6096 0x0056E640) runs the toggle: peace goes to the default mode, any other mode goes to peace. `CombatToggleKey` (`RetailUi/Panels/CombatToggleKey.cs`, which cites 11.6096 0x0056B760) registers the map from `GameCombatPanel.Attach` and unregisters at `OnDeleting`, and the toggle runs through `CombatModeRules.Toggle`. The toggle refuses a mode the wielded weapon forbids before anything is sent, with the chat line "You can't enter <mode> mode while wielding the <weapon>", or "[Lifestone] You can't enter <mode> mode" when no weapon can be named (retail's own text names the weapon, 11.6096 0x0056CB80). The combat window never asks for a mode: its controls are the attack heights and the option boxes, and the mode comes only from the server's property 40 (`CombatModeChanged`). The mode maps 0x10000003 (melee), 0x10000004 (missile) and 0x10000005 (magic) are bound (M5 6 s1: the paragraphs below; `TODO(m4-combat-map-keys)` is closed). What the retail server does on a wield, and whether it moves the player's mode or stance, is not in the decompile: `TODO(m4-retail-wield-stance)`; the stand-in follows ACE's rule (`CombatStances`, `docs/session.md` section 16).

**The mode maps and the spell keys (M5 6 s1; closes `m4-combat-map-keys` and `m3-spellcast-hotkeys`).** `ClientCombatSystem::RegisterInputMaps` (0x0056B760; 11.4186 0x0056AA20) registers map 0x10000002 in every mode and, at the same priority 1000, map 0x10000003 in Melee (2), 0x10000004 in Missile (4) and 0x10000005 in Magic (8), unregistering the previous mode's map on each change. `ClientCombatSystem::OnAction` (0x0056E640) sends the toggle to `SetCombatMode`, melee and missile actions to `HandleCombatAction` (11.4186 0x0056AB60; 11.6096 address unknown, not in the symbol table) and magic actions to `HandleMagicAction` (11.4186 0x0056A6E0; 11.6096 unknown). Lifestone: `CombatMapKeys` (melee and missile; built by `GamePanels.C2` after C1 attached the combat window, owned by `CombatToggleKey.ModeMaps` and disposed with it; it follows `CombatModeChanged` and the description itself, whatever the window shows) and `SpellBarKeys` (magic; owned by the spellcasting window, registered from its `SetCombatMode`, unregistered at `OnDeleting`).

Melee and missile (the same five keys in both maps; the dat's bindings, pinned by `CombatMapKeysTests`):

| Key (DIK) | Melee / missile action | Toggle | Does (HandleCombatAction) |
|---|---|---|---|
| Insert (0xD2) | 0x1000005B / 0x100000EF | impulse | power down a sixth: `(floor((p + 1/12) * 6) - 1) / 6`, clamped; `CM_Combat::SendNotice_DesiredAttackPowerChanged` (0x006AAE60) |
| PgUp (0xC9) | 0x1000005C / 0x100000F0 | impulse | power up a sixth: `(floor((p + 1/12) * 6) + 1) / 6`, clamped |
| Delete (0xD3) | 0x1000005D / 0x100000F1 | momentary | low: press `SetRequestedAttackHeight` (0x0056D640) + `SendNotice_AttackHeightChanged` (0x006AAE10); release `EndAttackRequest(height, -1)` (0x0056CE30) |
| End (0xCF) | 0x1000005E / 0x100000F2 | momentary | medium, as above |
| PgDn (0xD1) | 0x1000005F / 0x100000F3 | momentary | high, as above |

The press goes to `AttackPowerDriver.PressHeight` (the mouse down's path) and selects the window's height button (`GameCombatPanel.AttackHeightChanged`); the release goes to `ReleaseHeight` only when a request is in progress (retail's `EndAttackRequest` does nothing without one; a press with nothing selected already says "You must select a valid combat target before attacking"), so the attack goes out through `IActionApi.Attack` / `MissileAttack` as `ActionSource.Ui`. The power keys set the combat slider with `UiScrollbar.SetScrollbarPosition` (announced as message 10, which the window reads as the requested power) and its goal; retail sets `m_rUIRequestedPower` and the notice moves the slider (`TODO(m5-combat-power-key-slider)` when the layout lacks the slider).

Magic (map 0x10000005, all impulses; `HandleMagicAction` acts on the press only, a release is not taken):

| Key | Action | Notice (CM_Magic) | gmSpellcastingUI handler |
|---|---|---|---|
| End | 0x10000060 | `SendNotice_CastCurrentSpell` 0x006A41E0 | `RecvNotice_CastCurrentSpell` 0x004C6FF0 -> `Cast` 0x004C6C40 |
| Delete | 0x10000061 | `SendNotice_PrevSpellSelection` 0x006A44B0 | `RecvNotice_PrevSpellSelection` 0x004C81C0 |
| PgDn | 0x10000062 | `SendNotice_NextSpellSelection` 0x006A4410 | `RecvNotice_NextSpellSelection` 0x004C8050 |
| Insert | 0x10000063 | `SendNotice_PrevSpellTab` 0x006A4500 | `RecvNotice_PrevSpellTab` 0x004C8010 over `GetPrevTabID` 0x004C6480 |
| PgUp | 0x10000064 | `SendNotice_NextSpellTab` 0x006A4460 | `RecvNotice_NextSpellTab` 0x004C7FD0 over `GetNextTabID` 0x004C6400 |
| Ctrl+Delete | 0x10000102 | `SendNotice_FirstSpellSelection` 0x006A42D0 | `RecvNotice_FirstSpellSelection` 0x004C8390 |
| Ctrl+PgDn | 0x10000103 | `SendNotice_LastSpellSelection` 0x006A4370 | `RecvNotice_LastSpellSelection` 0x004C8410 |
| Ctrl+Insert | 0x10000104 | `SendNotice_FirstSpellTab` 0x006A4320 | `RecvNotice_FirstSpellTab` 0x004C8330 |
| Ctrl+PgUp | 0x10000105 | `SendNotice_LastSpellTab` 0x006A43C0 | `RecvNotice_LastSpellTab` 0x004C8360 |
| 1 to 9 (DIK 0x02-0x0A) | 0x10000065-0x1000006D | `SendNotice_CastQuickslotSpell(action - 0x10000065)` 0x006A4230 | `RecvNotice_CastQuickslotSpell` 0x004C84A0 |

`HandleMagicAction` also takes 0x1000006E-0x10000070 (slots 10-12), which the dat binds to no key. The selection rules (read from the 11.4186 bodies): next with none selected selects the first, and after the last it wraps to the first; previous with none selected selects the first, and before the first it wraps to the last. Where retail would select the endowment (a wielded item's own spell) it wraps instead, because the endowment icon is hidden (`TODO(m3-spellcast-endowment)`). Next tab after the last is the first, previous before the first is the last. A quickslot key selects the open tab's nth cell (`SpellCastSubMenu::SetSelected` 0x004C66F0) and casts (`Cast`): the double click's rule, through `IActionApi.Cast(spell, target, ActionSource.Ui)`; an empty slot does nothing.

**Editing the bars by drag (M5 6 s1).** The spellbook's list (0x10000295) and the eight bar lists (0x100000B6) are drag sources. `UiDragPayload` carries `SpellId` (and no item, so every item target refuses a spell), and the icon under the pointer comes from the SpellTable (`UiDrag.SpellIconOf`, set by the spell panels; `TODO(m5-spell-drag-icon)` without). Retail's drop handler is `gmSpellcastingUI::HandleDropRelease` (0x004C8520; 11.4186 0x004C7930): a drop on a cell of the open tab's list goes in at that cell (`AddSpellShortcut` 0x004C7F10 over `SpellCastSubMenu::AddFavorite` 0x004C7C50, allowReplace); on the window's background, at the end of the open tab; on a tab, at the end of that tab. `SpellCastSubMenu::OnItemListDragOver` (0x004C6580) accepts a drop that carries a spell id only. `AddFavorite` first removes a spell the bar holds (`RemoveSpellFromMenu` 0x004C74E0 -> `RemoveSpellFromPlayerModule` 0x004C7000: RemoveSpellFavorite), and moves the position one left when the old place was before it; then `AddSpellToPlayerModule` (0x004C70B0) sends AddSpellFavorite. ACE does not add a spell its bar already holds (`AddSpellToBar`, @95ef426d `Source/ACE.Database/Models/Shard/CharacterExtensions.cs:538-539`) and clamps the position (548-549), so a move along a bar is RemoveSpellFavorite then AddSpellFavorite (`HandleActionAddSpellFavorite`, `Player_Character.cs:298-305`; `HandleActionRemoveSpellFavorite` 310-314). A spell dragged off a bar onto anything that is not the window's is removed: retail removes it when the drag begins (`RecvNotice_ItemListBeginDrag` 0x004C7F50), Lifestone at the release, as the shortcut bar does, so an Escape keeps it (`TODO(m5-spellbar-drag-begin)`). A spell from another bar comes off that bar first (retail's begin-drag removal). Nothing is sent when the spell would land where it is. Refused before sending (ACE would ignore them, `Player_Character.cs:300`): a drop with no spell, a spell the character does not know, a bar outside 0-7; retail prints no line for them that is known (`TODO(m5-spellbar-refusal-line)`, in the logged refusal). Retail's position is the cell's index in a list of every favourite; Lifestone's list leaves out the favourites the character does not know, so the drop names the bar position of the cell's spell (an empty cell: the end). Deviation: any part of the window that is not a list or a tab is its background (retail compares one background element, address unknown). Every action is `ActionSource.Ui`; the read model's bar changes when the action is sent, and ACE's next description carries the bar it stored.

**Named TODOs added (M5 6 s1).** `TODO(m5-spellbar-drag-begin)`, `TODO(m5-spellbar-refusal-line)`, `TODO(m5-spell-drag-icon)`, `TODO(m5-combat-power-key-slider)` and `TODO(m5-combat-keys-unattached)`.

### 23.8.1 The floaty power bar, the advanced combat UI and the jump bar (retail-gap S22)

**Which window.** The gameplay layout has two power bars: the SmartBox strip 0x10000044 (class 0x1000000F `gmPowerbarUI`, 760x15 at 20,575, z 1000) and the floaty 0x10000613 (class 0x10000053 `gmFloatyPowerBarUI`, a child of the gameplay root, 610x25 at 95,400 at 800x600, window id 13 in property 0x1000007E, sizes 25 to 810 by 25 to 50). The Begin and Finish notices (`CM_Character::SendNotice_BeginPowerbar` 11.6096 0x006A3440, `SendNotice_FinishPowerbar` 0x006A3540) reach the handlers registered for their ids, and only `gmFloatyPowerBarUI::PostInit` (0x004D1D30) registers them; `gmPowerbarUI::PostInit` (0x004DB140) registers nothing. So retail never shows the strip, and every advanced attack bar and every jump bar is drawn by the floaty. The other SetPowerbarLevel listener is the combat window's own meter (`gmCombatUI::PostInit` 0x004CCD90). This was read in the 11.4186 decompile; the 11.6096 map holds the same functions. The M3 note that called the bar 0x10000044 took the first match for the class in the layout.

**The floaty (`UiFloatyPowerBar`, `Client/RetailUi/Panels/UiFloatyPowerBar.cs`).** It is `GamePowerBar` with a frame: registered for 0x10000053 by `GamePanels.S22.cs` alone (`Register` 0x004D1D10) and attached there. `PostInit` reads the window kind and the two border sets: the drag and resize bars 0x1000068B to 0x10000692, and the plain locked fields 0x10000683 to 0x1000068A. `UpdateLockedStatus` (0x004D1B10) shows one set or the other; `GameWindowLocks` calls it with the UI lock (section 21.4), and until the description the bars show. `MoveTo` (0x004D2400) keeps the window inside its parent. Its states are those of the strip: jump 0x10000042, melee attack 0x10000043, other attack 0x10000044 and download 0x10000045. Each sets the text's caption from table 0x23000001, which the state passes to the text (the captions are rendered from the dats, never typed). The recklessness field 0x100005EE shows in melee when skill 0x32 is trained or specialized. Not built: retail writes the place, size and visibility to the per-window options 0x10000086 to 0x1000008A and reads them back at each player description (`UpdateFromPlayerModule` 0x004D2030). Lifestone keeps the place in the screen layout file (tag `<PBAR>`), so a bar saved visible at log-off is not restored.

**The advanced combat UI.** `PlayerOptionTable.AdvancedCombatUI` (word 1, 0x1000; `PlayerModule::AdvancedCombatUI` 0x005D3E40) is honoured. While it is on, the combat window hides in every mode, an attack request starts even with nothing selected, and the attack charges the floaty in mode 2. Retail latches it in `ClientCombatSystem::SetCombatMode` (0x0056CB80), and only on a real change of mode; `gmCombatUI::RecvNotice_SetCombatMode` reads it at the same moment. None of retail's option-changed handlers reads option 12, so in retail a change of the option takes effect at the next combat mode change. Lifestone applies it at once: the combat window shows or hides for the mode in use, and the next bar uses the new mode. A bar already in use keeps the combat UI it began with until it ends: the driver reads the option through the bar's mode (mode 1 basic, mode 2 advanced), so a basic click waiting for the slider is still sent at it, and a run's bar keeps its rules until the run ends. Retail also toggles the option from a key (`CPlayerSystem::OnAction` 0x00562600, action 0x1000007D); that key belongs to the world-keys slice, and the option's `Changed` notice makes it act here.

**The jump bar.** `PlayerMovementController` implements `IPowerBarSource`. `CommenceJump`'s allowed charge (0x0056BCD0) raises `JumpBarChanged(true)` before the movement send. `FinishJump` (0x0056B6F0) raises false when the jump was pending: at the release, at a lost keyboard focus and when the server takes control. `MoveIntents` subscribes to the bound controller and publishes `JumpBarChanged` on the session's bus; a `Bind`, `BindOver` or `Release` moves the subscription and publishes the charging state across, marked `Rebound` (a rebind to a controller already charging is no `CommenceJump`, so it sends no CancelAttack). `AttackPowerDriver.Jump.cs` (the combat system's jump half) then:
- sets the old mode's level to 0 without finishing it;
- takes mode 3 and begins the floaty in state 0x10000042;
- follows `Move.JumpBarLevel` every frame (`UseTime`'s mode 3 sets the level only);
- ends the bar at the release.

The bar shows in both combat UIs. With `AutoRepeatAttack` on (word 1, 0x2; on in ACE's default word 0x50C4A54A), every charge also sends a CancelAttack (`CM_Combat::Event_CancelAttack` 0x006AA940, `ActionSource.Ui`) and clears the repeat, whatever is running and in any combat mode, as retail does. ACE's `HandleActionCancelAttack` (`Player_Melee.cs` 240-250 @95ef426d) then ends a run that is going (01A7 0x0036) and cuts a server MoveTo. A hunt run that jumps ends its attack, and the hunt sends again. The cancel lives in the combat window's driver, so a client with no gameplay window (the headless rigs, the buff bot's own client) sends none on a jump. `AttackPowerDriver.OnJumpStarted` and `AutoRepeat` are the option-effects slice's members, with the same bodies.

**The shared build: the glitch and its fix.** Retail's combat system has one build (`buildInProgress`, `buildStartTime`) for the attack and the jump. This has five effects:
- An attack released while the jump bar charges reads the jump's level as its power (`EndAttackRequest` 0x0056CE30).
- Its `ExecuteAttack` (0x0056C8C0) clears the build, so the jump that follows goes at `MIN_JUMP_EXTENT` 0.001; with no reply pending, the jump's bar ends.
- A 0x01B8 with no press held shows the attack's power on the jump bar and clears the build (`HandleCommenceAttackEvent` 0x0056BA60).
- A swing's 01A7 {0} during a repeat restarts the build, so the jump's charge drops to 0 (`HandleAttackDoneEvent` 0x0056D250, `StartPowerBarBuild` 0x0056BAF0).
- A basic-UI click released during the charge, below the slider, is lost: `UseTime`'s mode 3 only redraws, and `FinishJump` clears the build.

Lifestone keeps the attack and the jump apart. While the jump bar shows, the attack's bar is held apart, unseen: its mode, its build and the clock that build began at. A build that was running goes on through the jump (a held press, a click waiting for the slider, a run's automatic build), and a press during the charge begins one. So an advanced release during the charge sends the attack's own level, and a basic click below the slider, released before or during the charge, is sent the frame its own level reaches the slider, as the same click is without a jump. When the jump ends, the attack's bar is shown again with its build where it is, or a run's bar at the power asked for. The attack side never ends, restarts or shows on the jump bar; an attack that never reaches the wire leaves it too. A click whose build reaches its power while the body is in the air waits until the body is on the ground: ACE refuses an attack in the air (`HandleActionTargetedMeleeAttack`, `Player_Melee.cs` 75, and `Player_Missile.cs` 64 @95ef426d: YouCantDoThatWhileInTheAir). Not glitches, kept as retail: a 01A7 never ends a jump's bar (retail's own rule, mode 3 excepted), and an attack sent by another source (the hunt, a tool) during the charge leaves the jump bar alone. Retail has no such sender, so that last rule is Lifestone's.

**The flag.** `--retail-power-bar` (`UiRetailGlitches.PowerBar`, part of `--retail-ui-glitches`) restores both of retail's behaviours: the option's latch (`GameCombatPanel.SetCombatMode` reads it only when the mode really changes) and the one build (`AttackPowerDriver.RetailSharedBuild`). While the jump is pending, whatever bar shows, the driver clears the controller's build at each `ExecuteAttack` and at a 0x01B8, and restarts it at each attack build (`AttemptStartBuildingAttack` 0x0056C850, `StartPowerBarBuild`), through `IPowerBarSource.StopJumpBuild` and `RestartJumpBuild`; `FinishJump` clears a held press's build, and a click below the slider is lost. Under the flag a click is also sent in the air, as retail sends it.

**Also closed here.** The attack bar fills in 0.8 s in the DualWieldCombat style (`TODO(m4-build-rate-dualwield)`), and a basic click held past the slider sends a second attack at the slider's power (`TODO(m4-attack-second-send)`), both in §23.8. A click kept while a reply is pending is made as retail makes it (`HandleAttackDoneEvent` 0x0056D250): through `StartAttackRequest` and `EndAttackRequest` with the kept power, so the second send follows it too. A 0x01B8 shows the power that was sent, even 0 (`HandleCommenceAttackEvent` shows `requestedAttackPower`); the slider's power stands in only when no power was ever sent or asked for.

**Checks, frames, TODOs.** Unit tests: `UiFloatyPowerBarTests` (the real layout), `AttackPowerDriverJumpTests`, `PlayerMovementControllerPowerBarTests`, `MoveIntentsJumpBarTests` and `GamePowerBarTests`. The play checks are in `PlayChecks.PanelS22.cs` and run on the stand-in only, because the option is server-saved. Both are new judges, so they are report-only in their first gate (a log line each, no gate failure):
- `the-jump-key-shows-the-floaty-power-bar-in-its-height-state-filling-and-the-release-hides-it`. Space charges the floaty in its height state with the dats' caption, at the controller's level within 0.05. The release hides it, and the strip is never seen. One CancelAttack is made when the option word has AutoRepeatAttack, none otherwise (counted by the action log's running total, as the log is a ring).
- `the-advanced-option-hides-the-combat-window-at-once-and-an-attack-key-charges-the-floaty`. In melee the option hides the combat window at once (under the flag, at the next mode change). End charges the floaty in state 0x10000043, and the release with nothing selected ends it without a send and with the "must select" chat line once. The option and the mode are put back.


The review frames are `s22-powerbar-jump` and `s22-powerbar-advanced` (`PanelFramesPlan.PowerBarFrames`, in the `extra` sub-folder). New loud TODO: `s22-floaty-powerbar-missing`. Left open, not this section's: `m4-ready-position`, `m4-attack-done-cancel`, `m4-autorepeat-option`, `m4-click-without-press`, `m3-powerbar-strings`. `ClientCombatSystem::DoJump`'s non-autonomous branch sends `Event_Jump_NonAutonomous(0.0)`: it tests `jump_pending` after `FinishJump` has cleared it. That is movement's (docs/physics.md), and it is not built.

### 23.9 The container window (M4 2.2 s2)

Retail's function has no address in the docs (`TODO(m4-retail-container-window)`, "address unknown"). The layout dump (`PanelLayoutDumpTests`, `cache/m4/2-2/layout-envpanel.txt`, `layout-21000021.txt`) decides the window: `gm3DItemsUI` (0x10000021) is the inventory page's pack list and title (element 0x100001CF of page 7, instanced from the base element 0x100001C4 of layout 0x21000021: a UIElement_Text, the 102-cell item list and its scroll bar, no art of its own), not a window over the world. The window is `gmExternalContainerUI` (class 0x1000000D, element 0x1000005D, panel id 0x12, 600 by 110), one of the five panel windows of `gmFloatyEnvPanelUI` (class 0x1000004E, element 0x100005FD, 610 by 120 at 0,400 of the gameplay layout; the others are the vendor 0x10000062 / panel 0x17, salvage 0x1000005E / 0x13, secure trade 0x1000005F / 0x14 (built: §23.21) and slumlord 0x10000060). It needs no new art and no placeholder.

The window holds: the container's own cell (item list 0x10000064, one 36 by 36 container cell), a row for containers inside the container (field 0x10000065, scroll bar 0x10000066, list 0x10000067), the close button 0x10000068 (25 by 23) and the item row (field 0x10000069 with the growing horizontal item list 0x1000006A and its scroll bar 0x1000006B). The layout has no title text.

Code: `RetailUi/Panels/GameContainerPanel.cs` (registered for class 0x1000000D), `UiFloatyEnvPanel.cs` (class 0x1000004E; shows while a child with a panel id shows; hides every panel window that is still a stand-in (`UiElement.IsStandIn`: no class factory yet, today the secure trade window) in `PostInit`, so a window that gets its factory needs no edit there (the vendor window is built: section 23.11; the slumlord window: section 23.13; the salvage window: section 23.20; each built window hides itself until it opens), `TODO(m4-env-panel-windows)`: the item that builds one decides when it shows), `GamePanels.D1.cs` (the registration and the staged `Attach` unit). Neither is an `IGamePanel` (no panel id to register a page handler under), so `GamePanels.Dispose` has nothing to do and the page handler count is unchanged.

Behaviour: opens on `ContainerOpened` (the layout shows the window by default; `PostInit` hides it), titled "Contents of <container name>" (the corpse's own name, e.g. "Contents of Corpse of Tusker"; the title is a text made from the pack list's title, element 0x100001C5 of layout 0x21000021, placed where the hidden sub-container row is, as the layout has none). It lists `ContainerView.Entries` in the view's order with each item's icon (`WorldObject.ItemFields()` through `GameInventoryPage.IconOf`), skips unresolved entries, and redraws on `ContainerContentsChanged` (at most 24 new cells per redraw, the rest over the next frames); it closes on `ContainerClosed` and sends nothing then. The close button sends `IActionApi.CloseContainer(guid, ActionSource.Ui)`, and the window closes when the server's 0052 arrives. A double click on an entry is the loot move: `ItemHolder::UseObject` (0x005898B0) reaches `CPlayerSystem::UsingItem` (0x00563D10), which calls `CPlayerSystem::PlaceInBackpack`, so the window goes through the one placement owner (`GameContainerPanel.PlaceInBackpack`, set by the stack wiring to `GameStackWiring.PlaceInBackpack`, section 23.10): an auto-merge into a stack she holds, else `IActionApi.PickUp` into the open side pack or the first pack it fits, with the split (the Inventory lane serializes moves). Containers inside the container (M4 3.1 p): an entry that is a container (ContainerType 1 in the 0196, or an object with the Container item type bit 0x200; a focus, ContainerType 2, is an item) is listed in the row 0x10000067 (in field 0x10000065, 526 by 36 at 44,5; list 23,0 480 by 36, a container list, grows) and not in the item row, as the inventory page lists a side pack in its own column. The row shows only while the container holds one. The title text sits where the row is and is hidden while it shows (`TODO(m4-container-window-subcontainers-title)`: the layout has no free place for both). A click on a cell sends `IActionApi.OpenContainer(guid, ActionSource.Ui)` (once while it is in flight; nothing for the viewed container); the server's 0196 replaces the viewed container and the window redraws for it. Retail's handler of the row has no address in the docs (`TODO(m4-retail-container-window)` stays): the behaviour is re-expressed from the layout (property 0x10000011, a container list) and the inventory page. `DrawState` reads both rows. There is no offline pixel frame: the stand-in has no pack inside a chest or corpse (its entries are typed 0 and ItemType 0x80 by wcid; `TODO(m4-standin-container-pack)`), so the rows are `GameContainerPanelTests` over hand-made views.

Frames (offline, PLACEHOLDER content): `inventory-sidepack` (the inventory page with the stand-in's Pack, holding one Pyreal stack, selected; `TODO(m4-standin-side-pack-item)`) and `container-window` (the stand-in tusker's corpse open in peace, with the Bowl and the Smock; `TODO(m4-standin-corpse-contents)`), both in the frames folder's `extra` sub-folder (`PanelFramesPlan.InventorySidePackFrame`, `ContainerWindowFrame`). The combat floaty sits where the environment floaty does (both at 0,400); one floaty shows at a time (`TODO(m4-floaty-stack-retail)`, 2.2 fix2: the environment floaty hides the combat floaty while it shows and the combat floaty returns at the close in Melee), so the container frame is taken in the melee stance with no combat window through it. The live hunt leg's `corpse` frame is the same window over the kill's corpse.

Tests: `GameContainerPanelTests` (8), the side-pack, use and examine rows of `GameInventoryPageTests`, `NotInM4Tests`, `PanelLayoutDumpTests` (the layout pin) and `RetailUiFramesPlanTests`.

### 23.10 Drag and drop (M4 2.2 s3; retail-gap S10)

Retail's drag (read for retail-gap S10): `UIElement_ItemList::ItemList_BeginDrag` 11.6096 0x004E3F60, `ItemList_DragOver` 0x004E4090, `HandleDropRelease` 0x004E5420, `AcceptDragObject` 0x004E4EE0 and
`UIElementManager::StartDragandDrop` 0x0045E120; `UIElement_Field::MouseOverTop` 0x00472720 and `CatchDroppedItem` 0x00472810 show the drop-target half (the states 9 and 10 of `UiField`, which `UiItem` does not use). The
`TODO(m4-retail-drag)` is closed: the start distance is retail's (a squared distance of 16), and so is the drag scrolling below.

`UiDrag` (owned by `UiInputRouter.Drag`): Idle, Pressed, Dragging. A left press on a non-empty `UiItem` of a `DragSource` list arms it and takes the item from the cell at mouse down (OpenAC #206). After `UiDrag.StartDistancePixels` (4 px, retail's) the source cell lets go of the mouse capture; an unselected cell's object becomes the selection (`SelectOnBegin`, which resets the split; `ItemList_BeginDrag` 0x004E3F60). A spell cell has object 0, but the spell bar and the spellbook mark the pressed cell selected at the press (their `SetSelected`), so a spell's drag keeps the object selection (`SpellBarEditTests`); the source cell is ghosted until its move is answered (`UIElement_UIItem::SetWaitingState` 0x004E1E40; not in a vendor, salvage or shortcut list, properties 0x10000013, 0x10000014, 0x10000012; a drag that sends nothing un-ghosts at once: retail's `UIElement::CatchDroppedItem` 0x00461860 over an element that catches nothing and `UIElementManager::ClearDragandDrop` 0x00459400 on Escape reset no waiting state, so its cell stays ghosted until the server next answers for the object, a glitch fixed by default that `--retail-drag-ghost` (and `--retail-ui-glitches`) restores, each such cell waiting on its own item across later drags; a list's own release over its own cell clears it, `HandleDropRelease` 0x004E5420); the drag icon follows the pointer held at (16, 16) from its top left; and `DragElement` answers the pressed cell. **The drag icon** is element 0x10000345 of the item layout (enum 0x10000038; `UIElement_UIItem::PostInit` 0x004E2500 makes it per cell; the dats make it a plain field, so `UiDrag.Icon` is a `UiElement` and `IconItemId` / `IconSpellId` say what it shows), one root element for every drag, showing `ACCWeenieObject::GetDragIcon` (0x0058F490): the drag graphic of `IconData::RenderIcons` (0x0058DFB0), the icon, its overlay at 4-alpha and the effect over pure white, with no type background and no underlay, blitted 3-alpha (`PrepareDragIcon` 0x004E36E0); a spell's is `ClientMagicSystem::GetSpellIcon`. This closes `TODO(m4-drag-icon)` (the first drag's list template stood for every list, and showed the whole cell picture). The release over a registered target that accepts calls `IUiDropTarget.Drop` (`UiDrag.LastReleaseX/Y` hold the point); a non-target, the source cell, Escape (`UiInputRouter.KeyDown`), a lost focus and a deleted element cancel with nothing sent. A press released before the distance is a click. Retail has no shift-drag split: a split is the selection's entry box or slider (section 21.7), then the drag.

**Drag scrolling** (`UIElement_ItemList::RecvNotice_BeginDrag` 0x004E31D0, `WhatDragScrollRegion` 0x004E3280, `TrackDragScrolling` 0x004E3D60): when a drag begins every item list hears it, and one whose layout scrolls for item drags (property 0x1000005C; not for an alias's: a vendor, salvage or shortcut list's) or spell drags (0x1000005D) follows it each frame. A pointer within the band of the margin height (0x1000005A) above or below the list, inside its columns (with vertical scrolling, 0x10000054), or of the margin width (0x10000059) left or right of it, inside its rows (horizontal, 0x10000053), arms a step; after the delay (0x1000005B, seconds) and every delay while it stays, the list scrolls the jump distance (0x10000057) toward that edge; leaving the band disarms. The pack list is one (`ItemCellAndWorldDragTests`).

**A drag that starts on a world object** (`UIElement_SmartBoxWrapper::ListenToElementMessage` 0x004E6250, message 33, then `RecvNotice_SmartBoxObjectFound` 0x004E6760 with search reason 6; `GameWorldDragSource`, `UiDrag.WorldPressSource`): a press where the world pick finds an object arms a drag of it when the object is known and not UiHidden (description bit 0x80: no object at all), the player is at peace (combat mode 1), the object is not stuck and has no creature bit in its item type (or is the player herself), and has no clothing priority (the weenie's `_priority`, offset 184, the coverage layer `CPlayerSystem::AutoWearIsLegal` 0x0055FCB0 reads); retail also reads a weenie member at offset 116, between the sell and trade states, that no code of the client is seen to write, which Lifestone reads as clear. The object rides in a hidden cell of the pack list's template, so every target treats it as a carried item: into the pack or a side pack it is picked up, onto a paperdoll slot it is wielded from the ground, onto the world "You must first pick up the %s". Retail decides when the drag starts; Lifestone at the press, the same object four pixels before. ACE sends a clothing priority for clothing and armour on the ground too (`WorldObject_Networking.cs` 772: whenever `ClothingPriority` is set), so such a piece is not dragged from the world against ACE; whether retail's own server sent the field for an item on the ground is not known (it needs a retail capture of a ground armour's CreateObject).

Targets (`IUiDropTarget`): the first registered element at or above the element under the pointer; a one-cell list answers with its cell even while empty; no element at all goes to `NoElementTarget` (the world). Highlight: the cell under the pointer shows `UiItem.ShowDragRollover` (OpenAC #146), cleared when the pointer leaves or the drag ends. A target that is an `IUiDragAcceptState` (the list targets, `GameContainerDrop`) puts the cell's drag-accept frame 0x1000045A in retail's state (`ItemList_DragOver` 0x004E4090 over `UIElement_UIItem::SetDragAcceptState` 0x004E1F20): on an item list 0x10000041 for a container and 0x10000040 for anything else; on a container list 0x10000040 for a container, and for another item 0x10000046 over a filled cell whose container has a free item slot (`GetNumEmptyItemSlots` 0x0058CD00, `GamePlaceRules.HasEmptyItemSlot`: the capacity the release's `WillItemFitInContainer` reads, so a container that sent no ItemsCapacity rejects), else 0x10000041. Only the container lists' cells have 0x10000046 (`StackLayoutFactsTests`). The frame shows for the reject state too, and hides with its state kept when the drag moves on (`SetState` allocates; retail's leave path is not read). The pack list and the container window's row do not highlight their cells (their targets' `HighlightsCell` is false, an M4 choice), so their states are not seen.

Drops (`GameDrops`, `GamePlaceRules`, `ActionSource.Ui`; retail-gap S10). Every drag carries `UiDragPayload.Amount` (the split, section 21.7). **A list drop** (the pack list, an item list of the open container; the
side-pack column, the player's cell and the container window's own cell, container lists; the window's row, an item list: the dats' property 0x10000011, asserted by `StackLayoutFactsTests`) is retail's
`AcceptDragObject`: no cell under the pointer refuses silently (an empty slot is found by its box, as `GetItemUnderMouse` does: ours are not mouse-visible); a container on an item list "Cannot place container in item list";
an item on a container list's empty cell "Cannot place item in container list"; a second drop while one waits "Already attempting to place %s here"; a stack on a stack of its kind merges `min(split, room)`
(`StackableMerge`; `IsMergeAttemptLegal` 0x00587D60 and `AttemptMerge` 0x00588720; the merge selects the stack it merged into, and `GameDropState.MergeSent` is retail's `CM_UI::SendNotice_FullMergingItem`
0x0047A050, sent with every merge, whole or part: the hotbar's `MoveMergedShortcut`, `gmToolbarUI::RecvNotice_FullMergingItem` 0x004BF640, removes the first shortcut to the merged stack and puts the stack it merged
into at that slot, `CreateShortcutToItem` 0x004BE750, which moves a shortcut that stack already had); on a pack's cell the item goes into that pack with auto-merge; else the placement is the cell's index clamped to the items shown, its own slot and (a whole move) the slot after it send
nothing (the item's place is in the player's containers for a side pack, `GetPlaceInContainersList`, else in the items, `GetPlaceInItemsList`), a whole move forward loses one (the server takes it out first). A
ghosted pending cell for the item is inserted at the cell's index before that adjustment (`ItemList_InsertItem`, then `SetAsPendingItem` 0x004E3240), and the item's own cell stays, ghosted while its move waits, so the
item shows twice until the server answers. Retail runs the no-move test also when the target is the cell's own pack, so it compares the cell's index in this list with the item's place in that pack, another list; Lifestone
compares only within the list's own container, and `--retail-drop-cross-list-no-move` restores retail's test. The container is then `ItemHolder::AttemptToPlaceInContainer` (0x00588F70):
the legality lines of `_IsItemLegal` and `_IsContainerLegal`, auto-merge, the preferred container, the target, the first side pack with room, or "Backpack is completely full!", "%s can carry no more containers!",
"The %s is completely full!", "The %s can fit no more containers!"; the placement goes to whichever container it chose (ACE inserts at it; an index past the items lands last). The fit is
`WillItemFitInContainer` (0x00588B90) over the capacities of the containers' CreateObjects: an absent field is 0 and holds nothing (retail's cleared `PublicWeenieDesc`; ACE sends `ItemsCapacity` for every container
that has one, chests and corpses 120, a character 102 items and 7 containers), the player's own object may come without them and then her PropertyInt 6 and 7 count, with neither she holds none, and a container the model does not hold takes nothing (retail's `GetWeenieObject` is null). A house hook (`ItemHolder::CheckHookStatus` 0x00587CC0, in both `_IsContainerLegal` and the fit) takes an item only while its house has an owner and only when the item's own hook type shares a bit with the hook's and its item type a bit with the hook's item types ("That item cannot be placed on the hook.", with " You must own the house to manipulate the hook." for an ownerless one); a container with no hook type or no hook item types is no hook. The owner is the hook's CreateObject field, then each 0x02DA HouseOwner (32) ACE sends every linked object when the house changes hands (`House.UpdateLinkProperties`, `House.cs` 279-282; retail's `ACCWeenieObject::OnStatUpdated` 0x0058F050). A part of a stack is `SplitToContainer`
(0x0055), a whole item `MoveToPack` (held) or `PickUp`. Retail's lines go to chat (notice 0x1A) from the release only. **A merge onto or from a stack she does not hold** (a ground stack, the open chest's
stack) is sent as retail sends it: `IsMergeAttemptLegal` tests no ownership, and ACE merges into a stack in `LocationsICanMove` (`Player_Inventory.cs` 499: her inventory and worn items, the landblock, the container she has
open; `HandleActionStackableMerge` refuses a corpse's stack, "You cannot put %s in that."). `GamePlaceRules.MergeTargetReachable` takes a stack she holds or sees, and the Action API's `MergeStack` takes either stack held, on the ground or in the open container and confirms a target she does not hold from
the object table, which the target's broadcast 0x0197 rewrites; a whole source in the open container leaves its view at its 0x0024 (the reducer's `OnInventoryRemoveObject`). The auto-merge's order is `ACCWeenieObject::GetExhaustiveContainedItemsList` (0x0058CD40): the container's items in order, then each container it holds with
its items; for the player the main pack, then each side pack; for the open chest its entries. **The ready check** (`IsPlayerReadyToMakeInventoryRequest` 0x0058DE80): a UI move still waiting "You can only move or use one item at a time"; an attack in progress (`AttackSequence.Commenced`: from a 0x01B8 to the next 0x01A7 of any code, so never during a sequence's first swing,
which ACE sends no 0x01B8 for) "You cannot move or use an item while attacking". Retail's flag never times out; the Action API's handles do (its policy, kept). It is the one ready rule of the UI: the item use asks it (section 23.16), and
the paperdoll's drops run it (`CPlayerSystem::AutoWield` 0x005617D0 and `AcceptPaperDollDragObject` call it first; the figure's drag-over shows the refuse mark while it fails, quietly unless
`--retail-paperdoll-ready-line`, section 23.5), and a whole wield is the outstanding request (`UIAttemptWield`: retail's `prevRequest` 7); a split to the wield slot is not. **A paperdoll slot** takes `Wield(item, mask)` for an item whose valid locations
include the slot's (a ring or bracelet asks for its own side when free, else the free side, else the slot's own; other items whole), and a part of a stack `SplitToWield` (0x019B, `UIAttemptWield` 0x0058E3C0). An item in
the open container or on the ground is wielded straight from there: `gmPaperDollUI::AcceptDragObject` (0x004A3E80) and `AcceptPaperDollDragObject` (0x004A4DE0) test no ownership; ACE walks, picks it up and wields it,
and refuses in a combat mode "Cannot pick that up and wield it while not at peace!" (`WieldFromWorldTracker`; the 0x0023 takes it out of the container's view; the stand-in answers the same). Refused: another
character's worn item ("The %s is being wielded by someone else"), a worn item at that slot, one that does not fit, the combat hold rule. This closes `TODO(m4-drag-wield-from-container)`. **The world view** (the
SmartBox viewport 0x10000436 and the area outside every element) takes every item drag and decides at the release (`UIElement_SmartBoxWrapper::HandleDropRelease` 0x004E6110, then `ItemHolder::AttemptPlaceIn3D`
0x00589430 over the object the play mode's pick finds, `GameWorldDrop.ObjectAt`, which can hit her own body: `WorldPicking.TryPick` includes the player): the player under the pointer puts it into the pack; an item not held "You must first pick up the %s"; on an object a merge first, then a
vendor sells a whole stack (`GameWorldDrop.SellToVendor`, the vendor window's `SellFromWorld`, section 23.11.1; a part "You must split the stack before selling it."), a trading partner the trade window's hook
(`TradesWith`, `TradeWith`), a creature is given the split (`Give`), a closed container "You must open the %s first", a locked one "The %s is locked", the open container takes it; anything else,
and a refused merge or a full open chest after its line, drops it at the player's feet (retail's fall-through, kept: the drag always drops when a give fails); a part `SplitTo3D` (0x0056), a whole item `Drop`; in the air
"You cannot do that in mid air" (`OnGround`, the body's contact). A whole item drops only while its position state is not free (`ACCWeenieObject::DeterminePositionState` 0x0058CCA0, the weenie's `current_state` at offset 100:
contained, worn at a location, or free; `GamePlaceRules.PositionStateOf`), else "Move cancelled". With no ground drop (the give key's form) every outcome that is not a branch's ends without a drop, a give with no object
included (retail's test follows the target's block). `GameDrops.Carry` acts on the verdict for the world drop and the give key alike: the pack through `PlaceInBackpack`, the sale and the trade through the world
drop's hooks, anything else its line and its send. **One owner for the pack.** `GamePlaceRules.PlaceInBackpack`, through `GameDrops.PlaceInBackpack` (or `GameStackWiring.PlaceInBackpack` with the split), is
every way into the pack: the world keys, the world drop on the player, the toolbar's inventory button and the container window's double click (`CPlayerSystem::UsingItem` 0x00563D10). Item 0 does nothing.
MainPackPreferred is read as the options page holds it (`GameDropState.Options`). The world keys (section 10.1) are the drop key (action 0x10000041), the give key (0x10000040) and the two place-in-pack keys
(0x1000002C, 0x1000011C) over `GameStackWiring.PlaceIn3D`, `GiveTo` and `PlaceInBackpack`. The give key gives the selection to the previous selection when that is a creature or a character ("You must select a
creature or a character to give that to." otherwise), through `AttemptPlaceIn3D` with no ground drop, and selects the receiver (`CPlayerSystem::OnAction` 0x00562600); a vendor takes the sale and a partner with the
DragItemOnPlayerOpensSecureTrade option the trade. On that path retail's `AttemptPlaceIn3D` also prints "Cannot give %s to %s" after a put into an open chest; the key runs only for a creature, so the line cannot be
reached and is not built. **The toolbar's inventory button** 0x100001B1 takes a drop (`gmToolbarUI::HandleDropRelease` 0x004BF450; its overlay 0x1000046C goes to state 0x10000046 while an item is over it and back to 0x1000003F,
`HandleInventoryButtonDragOver` 0x004BDE10): a held item `CPlayerSystem::PlaceInBackpack` (0x0055E5E0: the open side pack first unless the MainPackPreferred option, word 2 bit 0x4000, a pending cell at the pack
list's first cell, whichever container the list shows, for any item that is not a container and sends, an auto-merge too, as retail shows it before it tries: `RecvNotice_ShowPendingInPlayer` 0x004A6EC0), an item not
held `AttemptToPlaceInContainer` into the player. Named: `m4-drag-world-viewport`; `m4-drag-stack-split`, `m4-drag-placement`, `m4-drag-wield-from-container` and `m4-drag-icon` are closed
(`docs/milestones/m4-plan.md` section 9). Closed: `s10-spell-drag-selection`, `s10-ghost-cancel-path`, `s10-drag-from-world`, `m4-retail-drag`, `m3-uiitem-extras`, `m3-itemlist-empty-fill`, `s10-hook-status`, `s10-automerge-order`, `s10-capacity-unknown`, `s10-merge-not-held`, `s10-move-cancelled`, `s10-merge-shortcut` (the hotbar hears the merge), `s10-auto-merge` and `s23-place-fit-fallback` (the pick-up's copy, `PackPlacement`, folded into
`GamePlaceRules`, whose unknown container takes nothing as retail's does), `s11-world-sell` (the vendor window's world sale).

Input: Godot's events reach the router unchanged (`RetailUiInput`); a release that ends a drag is taken, Escape is taken, and a lost focus cancels. `RetailUiInput.DragActive` reports the state.

Tests: `GameDragTests`, `StackDropTests` (the hotbar's merge row too), `PlaceInBackpackRulesTests` (the pack's container walk and `AttemptPlaceIn3D`'s branches, one table each), `StackLayoutFactsTests`,
`GameStackSplitTests` and the four paperdoll drop tests of `GamePaperDollTests`; the trackers in `ItemMoveTrackerTests`, the stand-in in
`StandInWieldFromWorldTests`. Play checks `PlayChecks.PanelS10.cs` (frames `selection-stack` and `drag-split`, placeholder contents: the stand-in's kit and chest). The OpenAC gate rows (#206, #146, #221, #219) are in `docs/research/openac-m4-map.md` section 2.

**The drag source owner (M4 3.2 h2).** `IUiDragSourceOwner` (`UiDrag.RegisterSourceOwner`) marks a source list whose cells are shortcuts: a release away from the owner's targets goes to the owner, never to another target, and no other target answers the hover for such a drag. The hotbar is the first owner; a list that registers no owner is unchanged.

### 23.11 The vendor window (M4 3.2 s4b)

`gmVendorUI` (class 0x10000017, window 0x10000062, panel id 0x17) is the third window of the environment floaty that Lifestone builds (`RetailUi/Panels/GameVendorPanel.cs`, registered in `GamePanels.D1.cs`). Layout (600 by 110): the tab panel 0x100000B8 with three tabs: items (tab 0x100000B9, page 0x100000BC, list 0x100000BD, name text 0x100000C0, cost text 0x100000C1, buttons buy 0x100000C2 and add 0x100000C3, type menu 0x100000BF); buy list (tab 0x100000BA, page 0x100000C4, list 0x100000C5, texts 0x100000C7 and 0x100000C8, buttons buy line 0x100000C9, buy all 0x100000CA, remove 0x100000CB, clear 0x100000CC); sell list (tab 0x100000BB, page 0x100000CD, list 0x100000CE, texts 0x100000D0 and 0x100000D1, buttons sell line 0x100000D2, sell all 0x100000D3, remove 0x100000D4, clear 0x100000D5); close 0x100000D6. The mapping of the buttons is read from `gmVendorUI::HandleButtonClicks` 11.6096 0x004C5CC0 (11.4186 0x004C50D0). Retail's texts are "Buying %d items worth %sp", "Selling %d items worth %sp", "You have %sp" and "costs %sp (you have %sp)"; its refusals are "You don't have enough money", "That item cannot be sold here", "...has no value and cannot be sold", "...is too cheap to sell here", "...is too valuable to sell here", "You cannot sell that here" and "You can only sell items you are carrying". The close confirm reads "You have not completed all transactions. Are you sure you want to leave this vendor?" (`DragItemAcceptable` 0x004C2CB0; `VendorProfile::InqAcceptability` 0x005D2A90: 1 type, 2 no value, 3 below the minimum, 4 above the maximum unless a promissory note; both bounds are on the value of ONE unit).

Behaviour: a double click on a shop cell buys one at once (`HandleMousePresses` 0x004C4CC0); "add" fills the buy list; a drag onto the window fills the sell list and opens the sell tab (`UpdateDragOver` 0x004C1030, `HandleDropRelease` 0x004C5680). The sell mark is `m_elem_Icon_SellState` (element 0x10000437 of the item cell; `UIItem_Update` 11.4186 0x004E2E60, set by `VendorItemSetSellState` 0x004C0FA0). The close is retail's object-range exit (`gmVendorUI::OnObjectRangeExit` 0x004C0F70, with `gmVendorUI::RecvNotice_CloseVendor` 0x004C0F40; section 37 of docs/session.md). The window acts through `IActionApi.Buy` and `Sell` only (section 7 of docs/session.md). Lifestone adds the vendor's name as a title text on the right of the tab bar (retail's window has none: `TODO(m4-vendor-title)`; the stand-in vendors are named "<real name> (stand-in placeholder)" and the title shows that tag), and refusal text in the first line of the tab it belongs to (retail writes it to the chat: `TODO(m4-vendor-chat-lines)`).

The environment floaty (0,400, 610 by 120, centred) overlaps the inventory page's lower rows (x 510 to 701, y 405 to 485 at 800x600) by design; while a vendor window shows, the lower pack rows are under it. The test moves the floaty up to drag from the pack (`GameVendorPanelTests`). Retail's z-order of the two is not read (`TODO(m4-floaty-stack-retail)`).

The toolbar's stack split (`GameStackSplit`, section 21.7) and the window are joined both ways in `GamePanels.S11.cs`. The split reads the open vendor (`OpenVendor`, `GameVendorPanel.ShownVendor`), so a vendor's shop stack of an ItemType in 0x0DC41CB0 starts at one, and a shop row's shown stack (`GameStackSplit.OutsideStackOf`, `GameVendorPanel.ShopStackOf`); the window reads the split (`SplitSizeSource`) and hears it move (`StackSliderChanged`), 23.11.1.

Named TODOs of 23.11 still open: `m4-vendor-title`, `m4-vendor-pack-space` (retail's "You must empty some slots in your backpack first" test needs the pack capacity), `m4-vendor-magic-rule` (`DealMagicalItems` false refuses a magical item with "You cannot sell that here"; retail's test was not read), `m4-vendor-chat-lines` (it now also covers 23.11.1's new texts), `m4-vendor-out-of-stock-text` (the text for a row of stock 0 is a Lifestone literal), `m4-vendor-window-missing`, `m4-buy-trailer`, `m4-retail-vendor-price`. Closed by the retail-gap slice S11 (2026-11-22, section 23.11.1): `m4-vendor-type-filter`, `m4-vendor-quantity-overlay`, `m4-vendor-split-stack`, `m4-vendor-alt-currency`, `m4-vendor-unlimited-mark`.

#### 23.11.1 The retail gaps (retail-gap slice S11)

Read in the 11.4186 decompile of the whole `gmVendorUI` family, cited at 11.6096; the pure rules are `RetailUi/Panels/VendorRules.cs`, the window's state in the partials `GameVendorPanel.Filter.cs`, `.Quantity.cs`, `.Split.cs` and `.Currency.cs`; the tests `VendorRulesTests` and `GameVendorPanelTests.Gaps.cs`.

**The type filter** (`m4-vendor-type-filter`). On every 0062 `VendorItemsUI::OpenVendor` (0x004C22C0) rebuilds the menu 0x100000BF (a `UIElement_Menu` of layout 0x21000012: popup 0x1000034F, list 0x10000350, text row 0x10000352, selection display 0x1000034D) with one row per category any stock row shares a bit with (`ListContainsType` 0x004C1980; `AddTypeFilter` 0x004C1240 keeps the mask in the row's property 0x10000039), in a fixed order: Armor 0x2, Books, Paper 0x2000, Clothing 0x4, Containers 0x200, Food 0x20, Gems 0x800, Jewelry 0x8, Keys, Tools 0x20004000, Miscellaneous 0x490, Services 0x100000, Spell Components 0x1000, Trade Notes 0x40000, Weapons 0x101, Mana Stones 0x80000, Magic Items 0x8000, Alchemical Items 0x4800000, Cooking Items 0x400000, Fletching Items 0x9000000. There is no "All". The shop lists the selected category's rows in the 0062's order (`UpdateItemsList` 0x004C2A90, through `gmVendorUI::ListenToElementMessage` 0x004C62F0 message 7) and selects the first; opening the items tab rebuilds the list and keeps the selection. The labels are committed literals, as the window's other texts are.

**The shop's rows and the quantity overlay** (`m4-vendor-quantity-overlay`, `m4-vendor-unlimited-mark`). A row's shown stack (`VendorSubUI::SetObjectStackSize` 0x004C1110) is its MaxStackSize for an unlimited stackable, the lesser of what the buy list leaves and the MaxStackSize for a limited stackable, its own stack otherwise; a limited row the buy list holds all of is not listed. The tooltip reads that stack. A shop cell shows no count (in 11.4186 the only caller of `UIElement_UIItem::SetQuantity` 0x004E1F50 is the overlay) except the selected row's: `VendorItemsUI::UpdateQuantityOverlay` 0x004C18B0 writes its listed amount, hidden for -1 (unlimited) and 0. Retail draws no unlimited mark, so that TODO closes as read. Lifestone's `UiItem.SetQuantity` is that override; the buy and sell lists keep Lifestone's pack count (`TODO(m3-quantity-source)`), where retail's show none.

**The amount of a buy.** It is the toolbar's stack slider (`ItemHolder::GetObjectSplitSize` 0x00587D30: the selected object's split, else its whole stack). The window reads it through `GameVendorPanel.SplitSizeSource` and redraws on the slider's change (`CM_UI::SendNotice_StackSliderChanged` 0x0047A550, `gmVendorUI::RecvNotice_StackSliderChanged` 0x004C50F0), both bound in `GamePanels.S11.cs`. A click on a shop cell makes its row the client's one selected object (`GameVendorPanel.SelectObject`; `ACCWeenieObject::SetSelectedObject` 0x0058D110, as every item list's click does). Retail's shop rows are client objects sized to the shown stack (`VendorSubUI::SetObjectStackSize` 0x004C1110); Lifestone's are not in the object table, so the selection display asks the split for them (`GameStackSplit.OutsideStackOf`, `GameVendorPanel.ShopStackOf`): the name ("N plural" above one), the slider at the shown stack and its start, retail's default (`gmToolbarUI::HandleSelectionChanged` 0x004C0010: one for an ItemType in 0x0DC41CB0, else the whole shown stack). When the shown stack changes, the selection runs again, as retail's `RecvNotice_ItemAttributesChanged` does; the per-frame check reads the shown stack alone (`GameStackSplit.OutsideShownOf`, `GameVendorPanel.ShopShownOf`). When the open stock no longer has the row, the selection is cleared (`VendorItemsUI::RemoveFromShop` 0x004C48D0); a closed window leaves it (`gmVendorUI::CloseVendor` 0x004C3C10). A pack stack sells at its split once selected, else whole. A window the shell's split was not given to takes retail's default and logs `GameVendorPanel.SliderUnboundLine` once. The items page writes "N <plural>" and "cost Np (you have Np)" above a split of one (`UpdateItemsUI` 0x004C44D0); Buy and Add take the split (`BuySingleItem` 0x004C3410, `AddToBuyList` 0x004C49B0: an existing line above 5000 is refused with "I can't possibly sell you that much! Please be a little more reasonable."); a non-stackable line shows one cell per unit and Remove takes one unit, a stackable line is one cell and Remove takes it whole (`AdoptAsContents` 0x004C38F0; `HandleButtonClicks` case 0xCB); a double click on a buy cell takes one unit of either (`HandleMousePresses` 0x004C4CC0). The items page's name and cost lines are written, and its Buy and Add buttons are Normal, only while the selection is a cell of the shop list; otherwise both lines are empty and both buttons ghosted (state 13, `UpdateItemsUI`). The name line is built by `RetailObjectName` (section 23.5) over the window's plural (`VendorRules.PluralName`, G9 below), so a material goes in front as `ACCWeenieObject::GetObjectName` (0x0058F510) puts it. The shop-cell drag onto the window is a Lifestone M4 path (retail's `HandleDropRelease` takes drops on the sell list only); it adds the split as Add does.

**Selling from the world.** An item dropped on a vendor in the world, or given to one with the give key, is offered whole (`ItemHolder::AttemptPlaceIn3D` 0x00589430 refuses a part of a stack with "You must split the stack before selling it."): `GameVendorPanel.SellFromWorld`, `ClientUISystem::AttemptSellToVendor` (0x00564DB0). An item the player does not hold does nothing. With this vendor's window shown, the item goes into the sell list at once (`CM_Vendor::SendNotice_AddItemToSell`, `VendorSellUI::AddItemToSell` 0x004C5610: the sell tab opens). Otherwise the vendor is used and the item is remembered, and the next 0062 lists it if it is that vendor's (`ClientUISystem::Handle_VendorInfo` 0x00566AB0, which forgets the attempt on every 0062, a refresh of the vendor already shown included). Retail's `AddItemToSell` runs no acceptability test; Lifestone's sell list keeps its sale prediction, so an item the vendor would refuse shows the refusal's text instead.

**Selling part of a stack** (`m4-vendor-split-stack`). A stack dropped on the sell list with a split below its size is first split (`VendorSellUI::AcceptDragObject` 0x004C5AF0): `ItemHolder::AttemptToPlaceInContainer` 0x00588F70 with the player as the top container, the stack's own container preferred, no auto-merge and place 0 picks the container through the one placement owner (`GamePlaceRules.ChooseContainer`, section 23.10: `_IsItemLegal` 0x00587EF0, `_IsContainerLegal` 0x005887E0 and `WillItemFitInContainer` 0x00588B90 with the hook test): the stack's own container when it fits, else the main pack, else the first side pack that fits (a foci carries no ItemsCapacity in the world database, so it holds nothing, and it takes no main-pack slot, as ACE's `Container.CountPackItems` counts); with none the placement's line ("Backpack is completely full!", notice 0x1A, the spew box) and the window "Cannot split the stack to sell it". Otherwise GameAction 0x0055 goes (`IActionApi.SplitToContainer`), the window writes "Splitting the <plural> before selling them", and the new stack takes the list's place when its object arrives with the split's class and size (its F745, after the 0022 that confirms the split: capture C4); another object landing in the pack first is passed over. While the split is pending the stack counts as listed, so dragging it again is refused. Once the split is confirmed the window waits `GameVendorPanel.SplitArrivalSeconds` (5 s, the Action API's wait for a trade's objects; retail never gives up) and then drops the placeholder with a Lifestone line, so buys and sales are no longer held back. "Sell this" on a stack whose split is below its size is refused "Cannot sell part of a stack" (`SellSingleItem` 0x004C3730), and "Selling N items" counts the stacks' sizes (`VendorSellUI::UpdateTransactionValue` 0x004C41A0). Not built here: the sell list as a drag source ("You cannot split items from this panel", `RecvNotice_ItemListBeginDrag` 0x004C4F70), a container's contents ("Selling contents of %s", `gmVendorUI::AddItem` 0x004C20A0) and a drop on the vendor in the world (`ClientUISystem::AttemptSellToVendor` 0x00564DB0).

**The alternate currency** (`m4-vendor-alt-currency`). The 0062's profile names it (`VendorProfile::UnPack` 0x005D2D20, `VendorTradeCurrency` 0x005D2BD0). The items page writes "This item costs %d %s. You have %d %s.", the buy page "Buying %d %s worth %d %s." and "You have %d %s." (no commas: `VendorBuyUI::UpdateTransactionValue` 0x004C3D40, `UpdateTotalValue` 0x004C3FC0); the sell page stays in pyreals (ACE pays coins), and a sale to such a vendor is allowed. A buy the currency does not cover is refused with "You don't have enough money". The texts are written again when the packs change, so a note picked up or spent elsewhere shows at once. The Action API's buy tracker measures and refuses in the currency (`VendorTradeResult.CurrencyWcid`). `CM_Vendor::Event_Buy` 0x006AB050 appends the currency id after the items; ACE does not read it, so it is not sent (`TODO(m4-buy-trailer)`).

**Glitches** (default fixed, `--retail-vendor-window` restores all ten, part of `--retail-ui-glitches`):

| # | Retail | Default |
|---|---|---|
| G1 | every 0062 and menu choice selects the category's first row, taken before the all-in-cart skip, so it can be a row the shop does not list: the items page then shows no selection, empty texts and ghosted Buy and Add buttons though listed rows exist | the selected row stays while listed, else the first listed row |
| G2 | the rebuilt menu keeps the selected index, so a new category before it shows another one | the category stays by its label |
| G3 | a row of a type no category covers (union 0x2DDCFFBF; ace_world holds one, the Festival Vendor's Pyreal) is never listed | Miscellaneous takes a row with none of the union's bits (a row with a covered bit stays in its own categories) |
| G4 | the overlay is written only on a selection change and stays on every cell selected before until the list is rebuilt; a rebuild that keeps the selection (opening the items tab) shows none | only the selected cell, after any rebuild |
| G5 | "buy this" on a stackable line buys the slider's split and drops the whole line | the line is bought whole and leaves on the confirmation; a non-stackable line buys one unit |
| G6 | the original stack waits in the sell list (marked, sold whole by Sell all), a refused split leaves it there, and any object of its class and size whose attributes change after the send replaces it (`ItemAttributesChanged`), the halved original included | a placeholder cell outside the trade; the split's own new stack replaces it; a refusal removes it with its text; the trades wait |
| G7 | the count is the 0062's less the last spend (ACE sends held plus spent after a buy; m_last_sale is cleared only by `gmVendorUI::OpenTab` 0x004C1010, a sale, a listed item and a fresh open, `OpenVendor` 0x004C5790, so a refresh of the open vendor keeps it) | what the inventory holds, counted as ACE counts it |
| G8 | the shop row and its buy line are one object, so after a 0062 the row shows the line's amount (tooltip, texts, the slider's maximum) | the row's own shown stack |
| G9 | a plural with no plural name adds "es" after a final s only ("Boxs") | every window's plural (section 23.5, "Names"): `--retail-object-plural` restores it, not `--retail-vendor-window` |
| G10 | `/fillcomps` (section 23.11.2) caps what is missing at a limited row's whole stock (`ShopHasItem` 0x004C1760 reads the shop's profile, which `RemoveFromShop` 0x004C48D0 never lowers) and only then takes off the buy line, so a refill puts more in the line than the row holds; the predicted cost adds the amount asked even when the 5,000 line limit refused it, so a price limit can abort on nothing bought | the line is filled to what the row has left beside it, the component is named as not enough when that cuts it, and the cost counts only what was added |

**Stand-in** (`StandInWorld.Vendor.cs`): Ianto, Holtburg's alternate-currency vendor, at his real cell with his seven Gem rows (the world database), a placeholder purse of three Trade Notes (250,000) (`TODO(ui-gap-standin-alt-purse)`), each vendor's own profile in its 0062, a buy from him spent in notes with the refreshed count held plus spent (his open timing borrows Thelnoth's capture, `TODO(ui-gap-standin-ianto-timing)`, logged when his window opens), plural names where the weenie has one (the announced Potions of Healing included), his three reduction tools with their MaxStackSize of 1, and every 0197 (a split, a merge, a partial consume) carrying the stack's Value, one unit's times the new size. Play checks (`PlayChecks.PanelS11.cs`, second session): `vendor-type-filter`, `vendor-quantity-split`, `vendor-split-sell`, `vendor-quantity-overlay` (Renald), `vendor-alt-currency` (Ianto); review frames of placeholder content `vendor-type-filter`, `vendor-split-sell`, `vendor-quantity`, `vendor-alt-currency` (`PanelFramesPlan.VendorGapFrames`).


#### 23.11.2 The `/fillcomps` buy list
`GameVendorPanel` is `IComponentChatCommands`: the chat command (section 21.2) posts `CM_UI::SendNotice_FillComponentBuyList` (11.6096 0x00479F90) with a category (0 to 6, or 8 for every one) and a price
limit (0 for none), and the window runs `gmVendorUI::FillComponentList` (0x004C5130; `GameVendorPanel.FillComponents.cs`):
- With no open vendor it writes "You need an open vendor." (type 0x1A) and nothing else.
- For each of the book's desired components (`Spellbook.DesiredComponents`) of the category that the player carries fewer of than wanted (`SpellPageData.CarriedComponentCount`, Lifestone's stand-in for
  `ComponentTracker::GetNumComponent` 0x00586E10: the main pack and the known side packs), the first stock row of its weenie class (`ShopHasItem` 0x004C1760, the 0062's order) is added to the buy list for
  what is missing less what the list already holds of that row, at most what a limited row has left beside that line (`VendorItemsUI::AddToBuyList` 0x004C49B0, which has no stock test: an existing
  line takes the amount, above 5,000 it is retail's "I can't possibly sell you that much!" line; a new line goes at the end). Retail caps at the row's whole stock before it takes off the line, so
  a refill can overfill it (G10, section 23.11.1). A component the row cannot cover, or no row sells, is named (`AddMissingComp` 0x004C3A80, the SpellComponentTable's name through `ComponentWeenies`), and the names follow as one line, "There was not enough: A, B" (type 0).
- With a limit, a component whose cost (`VendorStock.PriceToBuy` of the amount it would add; under G10 of the amount asked) would take the fill past the limit is not begun, the walk stops and "Buying aborted;
  max price reached." is written (type 0), before the "not enough" line. Retail's limit has two glitches, fixed by default and restored by `--retail-fillcomps` (`UiRetailGlitches.FillComponents`, part of
  `--retail-ui-glitches`): it is tested only before each component, so a component is begun while the cost so far is below the limit and the last one may pass it with no abort; and an abort takes the
  buy list's last line out (`PackableList::RemoveTail` 0x004C1B60), which may be one the player added. Retail ends both lines with a newline, which the chat window's own break replaces.
- The buy tab opens (`OpenTab`, which clears the last sale). Retail also points the items tab at the spell components (`VendorItemsUI::UpdateItemsList` 0x004C2A90 with 0x1000); the items tab is rebuilt from
  its menu whenever it opens, so Lifestone leaves it.
- The walk is the player module's desired-component hash table's (`PlayerModule::GetDesiredCompHashStart` 0x005D5490; `Spellbook.DesiredComponentsInWalkOrder`): bucket by bucket from 0, a component's
  bucket being its weenie class modulo the table's size, and within a bucket the newest key first (`PackableHashTable::add`, 11.4186 0x0052D370, puts a new key at its bucket's head). The size is the
  description's (the table header's second u16, read by `PackableHashTable::UnPack` 0x005D5E40; ACE writes 256 and sorts its rows by bucket), or 256 for a table the client makes at its first set
  (`PlayerModule::SetDesiredCompLevel` 0x005D5A90; the clear deletes the table, keys and size too). A 0 is a key holding 0, whether the component was held or not (`SetDesiredCompLevel` adds
  any amount from 0 to 5,000), so raised again it walks at its old place; the walk passes every key (`Spellbook.DesiredComponentsInWalkOrder` yields the 0s), so retail's limit test runs before a 0
  too and can abort with only 0s left. The order decides what a limit leaves out and the order of the names.
- A component's category is the SpellComponentTable's (`ComponentTracker::DetermineComponentCategory` 0x00586D80, 8 for a class the table lacks); Lifestone reads it through the pinned map, which
  lacks the peas, so a class outside the map is filed as a pea as the components page files it (`TODO(m3-component-category)`, logged once per class).

Tests: `GameVendorPanelTests.FillComps.cs` (real layout), `ChatCommandsS05Tests` (the parse), `ReducerSpellbookTests` (the walk order).

### 23.12 The hotbar (M4 3.2 h2)

The hotbar is `GameHotbar` (`RetailUi/Toolbar/GameHotbar.cs`). It is drawn from `SelfState.Shortcuts` (section 39 of docs/session.md): the item cell (`GameInventoryPage.IconOf`: icon, type background, stack count), the layout's empty-slot art for an empty slot, and the ghosted frame 0x10000349 plus the ghosted number for a missing object (`ShortcutBar.IsMissing`). It redraws on `ShortcutsChanged`, `InventoryChanged` and `ObjectCreated` / `ObjectUpdated` of an object on the bar. A spell-only row is not drawn or used, retail-exact (retail gap S09; `m4-shortcut-spell` closed): retail's toolbar reads only a row's object (`UpdateFromPlayerDesc` 0x004C04A0 adds no cell for it, `UseShortcut` 0x004BDFE0 reads the cell's object, `AddShortcut` 0x004BE630 always sends spell 0), and ACE stores the object alone and sends spell 0 for every row (`Network/Structure/Shortcut.cs`); `IActionApi.UseShortcut` refuses such a row. **Magic mode** (retail gap S09; `gmToolbarUI::RecvNotice_SetCombatMode` 0x004BE2A0) draws every item slot's number from the ghosted array (the digit keys cast from the spell bar then); empty slots keep their art, and the frame is not ghosted. **Retail's glitch (fixed by default):** retail sets that ghost once at the mode change, so a shortcut added, moved or rebuilt by a description in Magic mode (`AddShortcut` writes the number unghosted), or an object that arrives after its shortcut (the delayed number), shows its number plain until the mode changes again; an object update keeps it (`ACCWeenieObject::SetShortcutNum` 0x0058CF30 stores the pair on the object, `UIItem_Update` 0x004E2E60 re-applies it). Lifestone ghosts every item slot while the mode is Magic; `--retail-hotbar-magic-ghost` restores retail's.

**The number** is the cell template's own art, not a placeholder: `UIElement_UIItem::SetShortcutNum` (11.6096 0x004E2220) sets the child 0x1000034A's image from an array property of that child: 0x10000042 (a cell with an item), 0x10000043 (ghosted), 0x1000005E (an empty cell; the toolbar's template has none, so retail's lookup leaves the child hidden). Each array has 18 entries: nine digit images 0x0600109E-0x060010A6 (ghosted 0x06001ACC-0x06001AD4) for slots 1-9, and nine blank images (0x060074D3 / 0x060074D2) for slots 10-18; the child's default image is 0x0600109D. A filled slot shows a white corner box with its digit. An empty slot shows a large dark-blue numeral baked into that list's own empty-cell art (each of the 18 lists has its own template, whose empty state image differs), so every slot shows its number.

**The cooldown overlay** is the template's ten step images 0x1000054F-0x10000558 (images 0x060067CF-0x060067D8). `UpdateCooldownDisplay` (0x004E2AB0) shows the step of phase = timeLeft / duration x 10 + 1 from the item's cooldown in the enchantment registry (`CEnchantmentRegistry::OnCooldown` 0x00595230). Lifestone shows the last step (10) while the action a use started from the bar is incomplete (`TODO(m4-shortcut-cooldown-source)`: a use that did not start from the bar, such as the hunt loop's drink, shows nothing).

**Keys.** `ClientUISystem::OnBeginCharacterSession` (11.4186 0x005645E0) registers input maps 0x10000009 and 0x1000000C at priority 1000; map 0x1000000C holds the shortcut actions. `gmToolbarUI::ListenToGlobalMessage` (11.6096 0x004BF170) turns the action into `UseShortcut(slot, use)` (0x004BDFE0; `RecvNotice_UseShortcut` 0x004BE5A0 is the same with use = true). The keymap dat (KEYMAP 0x14000002) binds the digit keys 1-9 (DIK 0x02-0x0A) to actions 0x10000042-0x1000004A with no meta key and with Ctrl (meta 0x40000000, the same action). Alt (meta 0x20000000) with 1-9 binds 0x1000004B-0x1000004D (slots 10-12) and 0x10000132-0x10000137 (slots 13-18). Shift (meta 0x80000000) binds nothing. Key 0 (DIK 0x0B) binds 0x1000010D, `CreateShortcutToItem(selected, -1)` (a shortcut to the selected object). The select variants (0x1000004E-0x10000059 for slots 1-12, 0x10000138-0x1000013D for 13-18; `UseShortcut(slot, false)`) select the slot's object through the shell's selection (`GameHotbar.SelectRequester`, `ACCWeenieObject::SetSelectedObject` 0x0058D110; retail gap S09 closes `m4-shortcut-select-keys`). The keymap dat binds no key to them (a test pins it), so a person reaches them only through the keyboard configuration (retail gap S03); `GameHotbar.Action` fires one as the keymap would. `UseShortcut` reads the slot list's first cell, and an empty slot has one: `ItemList_Flush` (0x004E49F0) clears cells to the empty state (object 0) and keeps them, and `UIElement::IsVisible` reads the visible flags rather than the clipping, so the clipped row has its empty cells too. In a target mode it runs the mode on the cell's object when there is one (`ExecuteTargetModeForItem` 0x005658D0) and ends the mode either way (`SetTargetMode(0)` 0x005656E0), using and selecting nothing; so an empty slot's key ends a target mode. Outside one, the select variant on an empty slot or a spell-only row selects object 0, which clears the selection, and the use variant's `ItemHolder::UseObject(0)` does nothing (here `IActionApi.UseShortcut` refuses it and nothing is sent). Every shortcut action, the key 0 included, is ignored while the toolbar's stack-size box has the focus (`GameHotbar.StackBoxHasFocus`, set to the focus of `GameStackSplit`'s entry box, section 21.7; a hotbar with none attached logs `TODO(s10-stack-box-focus)` once and its keys always act). A focused chat entry registers the keyboard stop map (1), so no digit reaches the map while it has the focus.

**Drag.** The 18 lists are drag sources and targets (`UiDrag.RegisterTarget`; `UiDrag.RegisterSourceOwner` with `IUiDragSourceOwner`, section 23.10). A pack item dropped on a slot is `IActionApi.AddShortcut(slot, item, Ui)`; h1 moves an item already on the bar. A slot dropped on another slot is a move onto an empty slot (one AddShortcut; h1 sends the old slot's remove), or a swap onto an occupied slot: R(from), R(slot), A(slot, item), A(from, occupant), retail's order (`HandleDropRelease` 0x004BF450, with the drag-begin removal of `RecvNotice_ItemListBeginDrag` 0x004BE5C0). A slot released anywhere that is not a slot (the world view, a pack, a side pack, a toolbar button, a panel's empty area) is removed (`RemoveShortcut`), and the owner keeps the release away from the other targets, so the world target cannot drop the item the shortcut names. Escape or a lost focus keeps the shortcut (retail removes at drag begin: a deliberate difference). An object not carried (a corpse's item) or a pyreal stack (`IsCoinstack`) is refused by the slot (`TODO(m4-shortcut-pickup)`: retail picks the object up first). **A click** (retail gap S09). Each slot list is a plain item list (`gmToolbarUI::InitShortcutArray` 0x004BE9E0 sets no list flags), so `UIElement_ItemList::ListenToElementMessage` (0x004E59E0) decides it: a left press selects the slot's object (through `SelectRequester`, as a select key; in a target mode the list runs the mode on it instead), a left double press uses it once (`ItemHolder::UseObject`), a right press examines it. No sender of the toolbar's UseShortcut notice exists in the decompile, so a single click does not use the item. Until this slice a single click used it (an unsourced M4 3.2 choice, which also used the item twice on a double click); the owner confirms the change before it merges. The cell stays unselectable: the world selection is the selection, and retail's toolbar lists are not single-selection lists, so no cell frame shows. The drag's icon is composed by the template cell from the pressed cell's fields (underlay, overlay and glow; `m4-drag-icon` is closed in M4 4.1 v4, and a test pins it; the warning stays for a template that cannot be made).

**A merge.** A stack merged into another (a drop on a stack of its kind, the auto-merge into the pack) moves its shortcut: `GameHotbar.MoveMergedShortcut`, retail's `gmToolbarUI::RecvNotice_FullMergingItem` (11.6096 0x004BF640) heard from `ItemHolder::AttemptMerge`'s `CM_UI::SendNotice_FullMergingItem` (0x0047A050), which every merge sends, whole or part. The first slot naming the merged stack is removed and the stack it merged into takes that slot (`RemoveShortcut`, then `CreateShortcutToItem(mergeTo, slot, 0, 1)` 0x004BE750, which moves a shortcut the stack already had). `GamePanels.S10.cs` subscribes it to the drops' `GameDropState.MergeSent`.

**Tools and target modes** (section 23.16): `gmToolbarUI::UseShortcut` (0x004BDFE0) ends a target mode in progress for any occupied slot, running it on the slot's object when there is one, and otherwise sends the slot's object through `ItemHolder::UseObject`, as the pack's double click does (`GameHotbar.TakenByItemUse`, `IUiItemUse.TakeShortcut`): a potion shows "Using the ..." and holds the busy pointer, a kit, key or stone asks for its target, and the slot shows the cooldown while the use is out. A slot's left double press goes the same way, and an empty slot's key ends a target mode too (the keys above). A slot with no object and no mode (a spell), and an object the client has no description of, keep `UseShortcut`. The automation's `UseShortcut` routing is unchanged.

Named TODOs of 23.12: `m4-shortcut-cooldown-source`, `m4-shortcut-pickup`, `m4-shortcut-missing-icon`, `m4-shortcut-list-missing`, `s10-stack-box-focus` (retail gap S10's box). Closed by retail gap S09: `m4-shortcut-select-keys`, `m4-shortcut-spell` (retail-exact) and `m3-toolbar-shortcut-ghost` (the Magic-mode ghost of the item numbers, above). Every other item cell shows the number of the slot its object is on (`GameHotbar.ShortcutOf`, section 23.10). The missing object's icon (`m4-shortcut-missing-icon`, narrowed in M4 4.1 v4): retail adds the cell for an object it does not hold and draws no icon until the object arrives (`gmToolbarUI::AddShortcut` 0x004BE630, `UIElement_UIItem::SetDelayedShortcutNum` 0x004E1EC0); whether retail ghosts that cell is unread, so Lifestone leaves it blank and ghosted.

**The examine panel (M4 3.2 s4c).** The window is the floaty `gmFloatyExaminationUI` (class 0x1000004C, element 0x100005F7, 310 by 400 at 180,128) of the gameplay layout, whose children merge layout 0x2100006B (the layout 0x2100001C holds the same tree as class 0x1000001C element 0x1000012C, 300 by 362). It has three fields: item 0x1000012E (name 0x10000138, icon 0x1000013B, the lines text 0x1000013C with scroll bar 0x1000013D, inscription 0x1000013E and 0x1000013F), creature 0x10000140 (level 0x1000014C, sub-panels 0x1000014D and 0x1000014F, the 3D viewport 0x10000148, the extra-info list 0x10000149) and spell 0x10000153 (not built). Title 0x1000012D, close button 0x100005F3. `ItemExamineUI::SetAppraiseInfo` (0x004B7ED0) orders the lines: value, burden, tinkering, set, ratings, weapon and armour data, defence mods, armour mods, short magic, special properties, usage, level limit, wield requirements, usage limit, item level, activation, caster data, boost value, heal-kit values, capacity, lock, mana stone, remaining uses, craftsman, "This item cannot be sold." (bool 0x45 false), rare, magic, description. The panel is opened by the item lists' right button (`UiItemList.ItemExamined`; the inventory page and the paperdoll's slot lists own it) and by the paperdoll figure's right button: the figure reads its click map (`gmPaperDollUI::CreateClickMap` 0x004A4BC0; the nine `RGBAColor_HitTest_*` colours give the equip masks that `gmPaperDollUI::GetPaperDollItemUnderMouse` returns, 11.6096 0x004A4C90, 11.4186 0x004A4920), and the worn item is named by `gmPaperDollUI::GetUpperInvObj` (11.6096 0x004A4AC0, 11.4186 0x004A4750). The panel reads `IGameSessionView.TryGetAppraisal` after `Identify` (section 38 of docs/session.md), and a Failed result still shows the tables without the profiles. A weapon's damage shows as a range (`Appraisal.WeaponDamageVariance`: the low end is the damage x (1 - variance), ACE's rule; retail's exact wording around the range is unread; `m4-examine-damage-range` closed in the 3.2 fix). Its unbuilt parts are named (`m4-examine-*`, section 9 of docs/milestones/m4-plan.md); the container window's items open it too (`GameContainerPanel.OnItemExamined`, through `UiItemList.ItemExamined`; `m4-container-examine` closed in the 3.2 fix).

**The examine icon (M4 4.1 fix and v4; `--examine-icon on|off`, default off).** Retail's merged floaty layout has no icon element (`m_itemIcon` is null there), so retail's window shows no icon, and the default keeps that. With `--examine-icon on` the panel makes the element 0x1000013B from the standalone layout 0x2100001C as a child of the item field, and draws the object's composed icon in it (`GameExaminePanel.IconElement`, `Icon` and `IconPending`; a pending icon is retried each frame). The icon is an addition to retail, chosen rather than read from retail, so `m4-examine-icon` is closed behind the flag. The examine frames of the frame plans show retail's window (no flag).

**The inspection gaps (M5 7 D137).** The inscription box: retail's `ItemExamineUI::SetInscription` 0x004AE670 and its editable state, press and focus handlers (0x004ACAA0, 0x004AC5B0, 0x004AC460, 0x004AE9A0); an inscribable item shows "<Inscribe here>" or its text signed "--scribe", the holder who is or will be its scribe writes it, and losing the focus sends `IActionApi.SetInscription` (GameAction 0x00BF, `CM_Writing::Event_SetInscription` 0x006AA810). Every wield requirement kind (`Appraisal_ShowWieldRequirements` 0x004B0040, `GetAppraisalStringFromRequirements` 0x004ACE40), the heritage and creature-type names from the dats' EnumMappers 0x10000002 and 0x10000005 (`EnumIdMaps.EnumString`, `EnumMapper::GetString` 0x0041B060). The set and gear ratings (`Appraisal_ShowSet` 0x004AEC00, `Appraisal_ShowRatings` 0x004AF400; `ExamineRatingLines`, `ExamineSetLines`); the pieces worn and the set's spells are an addition behind `--examine-set-details on|off` (default off). The failed roll: the creature vitals in `Attribute2ndInfoRegion::Update`'s format (0x004F2640) and an item's "Number of uses remaining:  Unknown". Closes `m4-examine-inscription`, `m4-examine-ratings`, `m4-examine-requirement`, `m5-examine-heritage-name`, `m4-examine-failed-roll-text`; named: `m5-examine-requirement-kind`, `m5-examine-requirement-name`, `m5-examine-set-levels`, `m5-examine-set-table`, `m5-examine-set-unappraised`, `m5-enum-string-idmap`, `m5-examine-inscription-missing`.

**The re-ask, the creature view and the words (retail-gap S17).** *The two ids.* `GameExaminePanel.Open` is `gmExaminationUI::RecvNotice_ExamineObject` (11.6096 0x004ABB30): the id becomes the awaited one (`AwaitingGuid`), the current one (`CurrentGuid`) clears, and the UI's busy count (`UiBusyCount`, §21.8) goes up when nothing was awaited; `SetAppraiseInfo` (0x004ADE60) takes an answer only for the awaited id (a first answer: the busy count goes down and the id becomes current) or the current one (a re-ask's). The item text scrolls to the top only for a new object (`ItemExamineUI::SetAppraiseInfo` 0x004B7ED0's `is_new`). When the shown item moves, its inscription's editable state is read again (`RecvNotice_ServerSaysMoveItem` 0x004ADB80). *The re-ask.* `ExaminePollRules` is `gmExaminationUI::UseTime` (0x004AB8B0): each frame, with the window's own visible bit set, the frame clock at or past the next time and the player out of peace, a creature or character window asks again for the current id and the next time becomes now + 0.75 s (the client's literal); in peace nothing is asked and the timer is not re-armed, so the first frame in combat asks at once. Items never re-ask. The gate reads the server's combat mode (PropertyInt 40 by 0x02CD); retail's client mode starts at 1 (`ClientCombatSystem::Begin` 0x0056B1A0) and is never 0, so Lifestone's 0 (nothing from the server yet) counts as peace, and the re-ask starts one round trip after the mode request, when ACE echoes it. ACE answers a re-ask of the current successful target with no roll (`Player.HandleActionIdentifyObject`, `WorldObjects/Player.cs`). *The selection.* `RecvNotice_SelectionChanged` (0x004AB750): while the window shows, a new selection is examined and a cleared one hides it; the frame listener lives as long as the panel (retail's `PostInit` 0x004ADA20 registers global message 3 once), so a change seen while hidden is not taken for one at the next show. The shell's seam (`GamePanels.S17.cs`) gives it the toolbar's selection. *Lifestone guards* (no visible difference, no flag): a re-selection of the shown or awaited object sends no second Identify; a re-ask is not repeated while the last is unanswered; an Identify the action layer refuses or times out releases the busy count (the id stays awaited, so a late answer still fills); the panel tears itself down when its window is deleted (the shell's end). *The window's lifecycle* (glitch fixes, `--retail-examine-window` restores retail, part of `--retail-ui-glitches`, `UiRetailGlitches.ExamineWindowLifecycle`): Lifestone shows the window at once with the object's name and "???" values, where retail keeps the last object's page and shows the window only at the first answer (`SetAppraiseInfo` 0x004ADE60), so a new selection showed the old object's page under it for a round trip; closing ends the wait, releases the busy count at once, and a late answer does not re-open the window, where retail's close only hides it and the answer shows it again; a NotFound answer to a re-ask (ACE's empty reply for an object it destroyed) keeps the window as it is, where retail, which picks the sub-window by the creature profile alone, flips to an empty item page while the client still holds the object. *The creature view* (`GameExaminePanel.View.cs`, `ExamineCreatureView`, `ExamineViewCamera`): the viewport 0x10000148 of the creature field shows a copy of the examined object that `BasicCreatureExamineUI::Init` (0x004ABD40) makes at each answer: the Setup in its own default state (`CPhysicsObj::makeObject` 0x00514FB0: the Setup's motion table and default script, not the object's), dressed as the object looks (`MorphToExistingObject` 0x00510580), turned to heading 191.3679, animated each frame (`CreatureMode::Render` 0x00452A10) and framed by its box: the box starts at the origin and takes each part's GfxObj box scaled and through its frame (`CPartArray::GetBoundingBox` 0x00519A20, `BBox::ConvertToGlobal` 0x005B3490); with the viewport's aspect a = height / width (read from the element), the fitted height is the box's height when height / width >= a, else width × a, and the camera is the box's centre moved back along -Y by height × 1.2071068 + depth × 0.5, looking along +Y, under creature mode's π/4 lens (`CreatureMode::CreatureMode` 0x00454430; `ICreatureView.FieldOfViewRadians`, the same π/4 the paperdoll and character creation draw at, section 23.5). The view is handed to the host at the first creature answer (as the paperdoll's figure); the viewport's siblings drawn after it whose boxes overlap it are given their own surfaces (the stat list 0x10000149; the information list 0x10000335 and the allegiance text 0x1000053A own one in the dat), so the rows draw over the picture and a press there is the list's, not the world's. A surface given here also erases the pieces it repaints (property 0x51, `UIRegion::SetShouldEraseBackground` 11.6096 0x00464A80), as the information list's and the allegiance text's do in the dat: the stat rows' backing is translucent (alpha 175 in a whole paint, `ExaminePollTests`), and a surface that does not erase blends each repaint over the last. Retail makes the copy again at every answer, so a creature examined out of peace restarts its idle every 0.75 s; Lifestone makes it again only when the object, its Setup or its appearance changed, and `--retail-examine-view-rebuild` (part of `--retail-ui-glitches`, `UiRetailGlitches.ExamineViewRebuild`) restores retail. The copy is `CPhysicsObj::makeObject(template)` (0x00514FB0): `MorphToExistingObject` copies the object's ObjScale (`CPartArray::MorphToExistingObject` 0x00519870), so the copy is drawn at its scale and the box is measured at it (the box starts at the origin, so the fit moves the camera with the scale and the framing is retail's); it plays the Setup's default script, whose particles the binder draws in the view (`ICreatureViewEffects`, `CharGenViewportBinder.DrawEffects` over the spell viewer's `ParticleRenderer`), and while the view shows its hook sounds play from where the copy stands relative to the camera (`CreatureMode::Render` moves the sound listener to the view's frame; `ExamineCreatureView.SoundOrigin`, the copy's own sound table, the Setup's, so a human's SoundTable hooks play nothing, as retail's), and hidden they are dropped (`examine-view-scale`, `examine-view-particles` and `examine-view-sounds` are closed). The copy keeps the object's original translucency (`MorphToExistingObject`) in `ExamineCreatureView.Translucency`, and the binder draws it through `ICreatureView.Translucency` as it draws the paperdoll's figure (`examine-view-translucency` is closed). Still named: the particles' light (`examine-view-particle-light`: the particle shaders have the object and cell-object rules only, so the view's particles take the world's sun and ambient, not creature mode's light); a host with no view data logs `m4-examine-creature-view` and the hole shows what is behind the UI. *The words* (`GameExaminePanel.Properties.cs` over `ExamineItemWords`, the context `ExamineItemContext`): the lines `ItemExamineUI::SetAppraiseInfo` writes that Lifestone lacked, in its order: `Appraisal_ShowSpecialProperties` (0x004B07E0: the unique count, the cooldown and what is left of a shared one, the cleave, then "Properties: " and the slayer, Multi-Strike, the imbues, Magic Absorbing, Unenchantable, attuned, bonded, Retained, the critical and cleaving words, Cast on Strike, Ivoryable and Dyeable, the imbue note and the left-side tether), `ShowLevelLimitInfo` (0x004B2FC0, with a portal's destination), `ShowUsageLimitInfo` (0x004B3110), `ShowItemLevelInfo` (0x004B4300 over `ExperienceSystem::ItemTotalXPToLevel` 0x005C9190 and `ItemLevelToTotalXP` 0x005C90E0, the three schemes, and the cloak sentence with the client's 200), `ShowCapacity` (0x004B2D20), `ShowLockAppraiseInfo` (0x004B2E30, `LockpickSuccessPercentToString` 0x005B56B0), `ShowCraftsman` (0x004B1440), `ShowRareInfo` (0x004B4200, the client's 3 minutes) and `ShowDescription` (0x004B75B0: the expiry, the description decorated by PropertyInt 172, the short description, a portal's restrictions); and the weapon and armour data's missing pieces (0x004B1780): the slots gate (weapon lines only for the weapon, shield and held slots, the speed only for 0x2500000), the client's own weapon-skill table (`AppraisalSystem::SkillToString` 0x005B5AE0, no line for Shield) with the weapon type, a launcher's damage bonus, damage modifier and range (yards capped at the client's `MISSILE_RANGE_CAP` 85, multiples of 5 from 10), the attack bonus rounded half up, ", unknown type", "%.4g" from 10, the shield levels with the player's Shield skill, what clothing covers (`ClothingPriorityToString` 0x005B5FE0) and the ammunition lines. A wield, activation or usage skill is named from the dat's SkillTable (`SkillSystem::InqSkillName` 0x005C96C0); without the table the hand table answers with `m4-examine-skill-names` logged. A decorated description's material and gems are named by `MaterialTypeEnumMapper::MaterialTypeToString` (0x005CE450), through the UI's one lookup (`ExamineItemWords.MaterialLookup` over `UiServices.MaterialName`, section 23.5, "Names"); a material or gem the lookup cannot name is left out of the decoration, as a name leaves it out, the workmanship word and the rest staying, and the lookup logs `material-name` (`examine-material-names` is closed into it). A portal's restriction bits are each tested on their own, so a portal closed to both lite and non player killers says both. Retail's empty `AddItemInfo("")` rows are kept as empty rows (the special properties and the description each open with one). *Double spacing:* `AddItemInfo` (0x004AE020) with its last argument 0 writes two line breaks before the line once the text holds anything, so a blank row goes before it (`GameExaminePanel.AddSpaced`): the usage, the short spells line and the failed roll's "Spells: unknown.", the level limit and destination, the mana conversion and damage bonus headers of a caster, a potion's boost, a kit's healing bonus, the capacity and pages, every lock line, the failed roll's uses, both rare lines, a use cost's "Mana Cost", "Spell Descriptions:" and "Enchantments:"; every other line is one break, a plain row (the 11.4186 calls' last arguments; `examine-double-spacing` is closed). *The spell window* (`GameExaminePanel.Spell.cs`, `SpellExamineUI`, constructor 0x004ABFD0, field 0x10000153): a right press on a list cell that holds a spell and no object (the spellbook, a spell bar; `UIElement_ItemList::ListenToElementMessage` 0x004E59E0 param 8, `UiItemList.Examine`) calls `ClientUISystem::ExamineSpell` (0x00565810, `UiTargetMode.ExamineSpell`; spell 0 enters the examine mode), and in the examine mode a left click on such a cell does the same (`HandleTargetedUseLeftClick` 0x004E3160, `ExecuteTargetModeForSpell` 0x00565910; another mode does nothing with a spell). `gmExaminationUI::RecvNotice_ExamineSpell` (0x004B75A0) lets go of the object the window awaited or showed (the busy count released), fills the spell window (`SpellExamineUI::ExamineSpell` 0x004B6E30) from the SpellTable with no server answer, makes it the active sub-window (`SetActiveExamineUI` 0x004AB7A0) and shows the window: the title is the spell's name; 0x1000015E "School: " and the school (`CSpellBase::SchoolEnumToName` 0x00598370: War Magic, Life Magic, Item Enchantment, Creature Enchantment, Void Magic, else None); 0x10000160 "Mana: " and the base mana with commas ("0" at or below 0) and " + N per target" for a mana mod above 0 (`SetManaText` 0x004B6A60); 0x10000161 "Duration: N min." from a minute, else "Duration: N sec." (truncated), cleared for a spell that does not last (`CSpellBase::InqDuration` asks the spell's type: an enchantment's duration, a portal summon's lifetime, none for any other type; `GameExaminePanel.InqDuration`); 0x10000162 "Range: N.N yds." (`DetermineSpellRange` 0x004AD7D0: the range mod times the player's current level of the school's skill plus the range constant, the radar's 75 m above 75, divided by 0.9144; cleared at 0); 0x1000015F the spell's composed icon; 0x10000163 the description, then "\nCOMPONENTS:" and a line of five spaces and the name a component (`SpellExamineUI::AddItemInfo` 0x004B6C20 writes one break before a line once the text holds anything), the component list 0x1000032D holding one cell of template 0x1000032E a component with its composed icon, moved to centre the row on its place and widened to the formula's count of components, counted before any is skipped (`ClearIcons` 0x004AC170), each cell's mark 0x10000330 shown when the player carries none of the component (`UpdateComponents` 0x004AC1A0 over the component tracker, `CarriedComponents`), again on every change of the pack while the window shows (`gmExaminationUI::RecvNotice_UpdateSpellComponents` 0x004AC3C0; the window follows the pack's changes as the components page does). The components are the formula the player casts (`ClientMagicSystem::GetAppropriateSpellFormula` 0x00568AF0): the scarab-only formula with the school's magic augmentation (PropertyInt 297, 296, 295, 294, 328) or the school's focus among the packs the player holds (`MagicPackIsOwned` 0x0058D9B0 over `SchoolOfMagic2WCID` 0x005BD2C0, `ItemEnumMaps.SchoolFocus`, which the dats' map gives as the five foci ACE knows), else the formula customised for the account (`InqCustomizedSpellFormula` 0x00597F70) over the login account, lower-cased as ACE stores it: the play shell gives it as `UiServices.LoginAccount`, read from the server runtime's secrets file when a spell is examined, hashed and never logged (`GameExaminePanel.FormulaAccount` overrides it). An offline shell has no login, so there such a spell's components are not named and `spell-examine-account-formula` is logged. A component the SpellComponentTable lacks, or one with no icon, has neither line nor cell, as retail skips it. Still named: retail tells the server the window no longer follows its object (`CM_Item::Event_Appraise` with 0), which the action layer refuses (`spell-examine-clear-target`, logged once; ACE keeps its last appraisal target); a press on a component cell, which retail answers by selecting that component in the pack (`gmExaminationUI::ListenToElementMessage`, element 0x1000032D, `GetComponentObjectID` 0x004AC2E0), selects nothing and logs `spell-examine-component-select` once (the window is given no way to select). Tests: `GameSpellPageTests` (the right press, the target mode, the texts and each type's duration, the formula through the shell's login account, the cells and their marks following the pack, the row's count, the dats' school foci), `UiTargetModeTests`; play check `examine-spell-shown` (the spellbook's first cell examined through the list's own right press). Still named: the augmentation cost (`examine-augmentation-cost`, the string table 0x10000001's `ID_Examine_Item_AugmentationCost`), logged for every item that carries PropertyInt64 3. `m3-examine-poll-mode`, `m4-examine-creature-view` (where the host draws) and `m4-examine-words` are closed. Tests: `ExaminePollRulesTests`, `ExamineViewCameraTests`, `ExaminePollTests` (the shell: the ids, the busy count, the re-ask, the selection, the teardown, the view and its flag, the surfaces over the picture against a whole paint), `ExamineCreatureViewTests` (the scale, the translucency, the default script's emitter, the hook sounds and their origin), `ExamineItemWordsTests`, `GameExaminePanelPropertiesTests` (the double-spaced lines as one table); play checks `PlayChecks.PanelS17.cs` with the offline frames `examine-creature-view-standin` and `examine-words-standin` (placeholder content: the stand-in vendor's model and the stand-in item's tables).

**The spew box's portal notice (M5 7).** The last "In Portal Space - Please Wait..." lives 5 s into the world by its row's own media (state 0x10000002: a pause of 5 s, then message 0x10000003, which `gmSpewBoxUI::ListenToElementMessage` 0x004D6420 answers by deleting the row); `gmSmartBoxUI::UseTime` 0x004D7A90 posts it at each tunnel rotation segment and nothing clears it at the arrival. Kept as retail; the live review frames wait for an empty box.

### 23.13 The house guardian's window (M6 villa)

`gmSlumlordUI` (class 0x10000013, window 0x10000060, panel id 0x15) is the fourth window of the environment floaty that Lifestone builds (`RetailUi/Panels/GameSlumlordPanel.cs`, registered in `GamePanels.D1.cs`). Layout 0x2100000E (600 by 110; `cache/m4/2-2/layout-envpanel.txt`): the window is itself a tab panel (property 0x2E): tab "Buy" 0x1000008E with page 0x10000090 (open by default) and tab "Maintenance" 0x1000008F with page 0x10000097; tab bar art 0x1000008D, close 0x1000009E. Each page: a 245 by 87 text on the left (0x10000091, 0x10000098) and a field (0x10000092, 0x10000099) with a one-line text (0x10000093, 0x1000009A, 150 by 16), the button ("Buy" 0x10000094, "Maintenance" 0x1000009B, both with a ghosted state 0x0D) and a one-row item list with its scroll bar (0x10000095/0x10000096, 0x1000009C/0x1000009D). The four strings are the only texts in the dat (table 0x23000001: "Buy" 0x0365C892 and 0x0FB28D0E, "Maintenance" 0x0AAEFAF2 and 0x0C9411BE).

The window shows the open guardian (`GameState.Guardian`, GameEvent 0x021D) and forwards to the guardian window's model (`GuardianWindowModel`, shared with the autopilot; the window keeps no copy of the panes) through the contract's `IGameSessionView.GuardianView` (`GuardianWindowView`, `GuardianWindowPane`, `GuardianPriceLine` in `Session/Contracts`, so the retail UI names neither the session's housing types nor the wire's: `RetailUiArchitectureTests`): the left text is the pane's price lines with what is paid, placed and short (`Lines`); the list is the placed stacks (`Placed`; a pack item dropped on the window is `Place` in the open pane, a double click on a placed cell `Remove`); the one-line text is the model's `ErrorLine`, else the last press's refusal, else a hint; Buy is `PressBuy(Ui)` and Maintenance `PressPay(Ui)`. It opens on the purchase pane for an unowned dwelling and on the maintenance pane for an owned one (both tabs stay, as the layout has both), switching to maintenance when a refreshed profile names an owner; Buy is ghosted for an owned dwelling, Maintenance for an unowned one or one with no maintenance owed. It opens on `GuardianOpened`, redraws on `GuardianProfileChanged` (and every 15 frames while shown) and closes on `GuardianClosed`.

Lifestone's parts: every text is Lifestone's wording (retail fills them in handlers whose addresses are not in the notes), and the title Lifestone adds on the tab bar (the dwelling's kind and owner) says "[placeholder texts]"; the one-line texts are widened to 250 by 32 (at 0,1) so the model's error lines fit. Tests: `GameSlumlordPanelTests` (6); review frames with `LIFESTONE_UI_FRAMES` (`UiReviewFrames`, the rig's UI through the game's compositor at 800x600): `villa-guardian-apartment-unowned`, `villa-guardian-villa-rent-half-paid`, `villa-guardian-refused-drop`, `villa-guardian-buy-refused`.

Named TODOs of 23.13: `villa-retail-slumlord-recv` (retail's handlers of the window), `villa-retail-slumlord-texts`, `villa-retail-slumlord-list` (whether retail's list shows the placed stacks or the price lines), `villa-retail-slumlord-ghost`, `villa-slumlord-status-width`, `villa-guardian-close-model` (the close button hides the window only: the session has no call that closes the model's open guardian; the range rule does), `villa-slumlord-window-missing`, `villa-slumlord-no-model`, `villa-slumlord-title`.

### 23.14 The quest page: contracts, journal and page list

Panel 25 (page 0x10000559, toolbar button 0x1000055A, toggle action 0x10000127) is a tabbed `UIElement_Panel` (300 by 362) with three tabs, as the
layout's tab list (property 0x2E) gives them: **Contracts** (header 0x100005D3, page 0x100005D4, `gmContractsUI` class 0x1000004B, the default tab),
**Journal** (header 0x10000560, page 0x10000563, `gmJournalUI` class 0x10000048) and **Page List** (header 0x10000561, page 0x10000564,
`gmPageListUI` class 0x10000049), plus the close button 0x10000562. The labels are table 0x23000001's strings. The page's subtree is dumped by
`PanelLayoutDumpTests` to `cache/m3/2-2/layout-25.txt` (gitignored; derived from the dats) and its classes are pinned there.

**The seam.** Each tab's slice owns one partial file of `GamePanels`: `GamePanels.E1.cs` (contracts, slice e1) and `GamePanels.E2.cs` (journal and page
list, slice e2), as the M3 2.2 seam does (section 23.1). All three controllers serve panel id 25, so the page is Built once the first of them registers.

#### 23.14.1 The Contracts tab (slice e1)

`GameContractsTab` (`RetailUi/Panels/GameContractsTab.cs`, registered in `GamePanels.E1.cs`; `gmContractsUI` class 0x1000004B, page 0x100005D4, 11.6096 0x00497CF0 to
0x0049A7B0) is the panel's default tab; its texts and orders are `ContractLines` (same folder). Layout 0x21000069: the "Contract" (0x100005CE) and "Status" (0x100005D6)
headers, the list 0x100005CF (row template 0x100005D7: name 0x100005D1, status 0x100005D2) and its bar, and the details: status 0x100005DF, contact 0x100005E0, contact
location 0x100005E1, quest location 0x100005E2, notes 0x100005DE, timer 0x100005E3, Abandon 0x100005DC.

**The data.** The ContractTable (portal 0x0E00001D, `Lifestone.Data.Quests.ContractTableData`) is read from the raw record (Chorizite.DatReaderWriter 2.1.9 reads its header only),
re-expressed from `PackableHashTable<unsigned long,CContract>::UnPack` (0x0059ACD0) and `CContract::UnPack` (0x0059B470): the file id, a hash header (the count in the low half, the
buckets in the high), then per contract a key, a version, an id, eleven `PStringBase<char>` (name, description, progress description, start and end names, six quest flags) and three
positions (giver, hand-in, quest area). The retail dat holds 322 contracts in 4096 buckets and every key is its contract's id (`ContractTableTests`); `GameSession.UseStatTablesFrom` loads
it into `IGameSessionView.ContractTable`. The player's trackers are `GameState.Contracts` (`GameStateReducer.Contracts.cs`; docs/protocol.md section 5.7): GameEvent 0x0314 replaces the
table (`CPlayerSystem::UpdateContractTrackerTable` 0x0055FE30: every tracker added under its own contract id and stamped with its arrival, retail's `_time_of_server_update`); GameEvent
0x0315 adds one, updates one in place (the stage, both times and the arrival; the version stays) or, with its delete word, removes it (`UpdateContractTracker` 0x0055FF00); the world exit
empties it. `ContractsChanged` follows every change.

**What retail does, and Lifestone with it.** `OnVisibilityChanged` (0x0049A7B0) rebuilds (`RebuildContractList` 0x0049A190: per tracker its contract's name and `FillProgressString`)
and sorts (`SortContractList` 0x0049A540: the list box rebuilt, the rows sorted, the box rebuilt again) when the tab shows; the two notices (`RecvNotice_UpdateContractTrackerTable`
0x0049A650, `RecvNotice_UpdateContractTracker` 0x0049A670) do the same. The controller builds nothing while the page or the tab is hidden: a change marks it and the next show rebuilds
(a tab click is noticed in `Step`, as the attributes tab does). While shown, `ListenToGlobalMessage` (0x0049A140) runs `RefreshContractListbox` (0x00499B10) at most every 0.5 s, and only
when the box holds a row per contract: each row's name and status (and the cached status the sort reads), then the details. Lifestone writes a text only when what it shows changed (a
whole second of a countdown), so an idle step allocates nothing.

The status (`FillProgressString` 0x004990C0): 1 "Available"; 2 "In Progress"; 3 "Done" or "Available" by the repeat flag when no repeat time was sent, else "Done (time to Repeat)" until it
runs out, then "Available"; 4 and up "In Progress", or the progress text printed with the counter (the stage less 4). Every progress text of the dat is one `%d`; `ContractLines.FormatProgress`
prints `%d`, `%i`, `%u` and `%%` and nothing else, and logs any other conversion as `TODO(quest-progress-format)`. The times are `ClientUISystem::DeltaTimeToString` (0x00566BB0,
`ExamineCreatureLines.DeltaTimeText`) of the whole seconds left on the session clock since the arrival. `UpdateButtons` (0x004994E0) writes the selected row's notes, contact (the giver and
its place when the contract names no hand-in, or when the stage is neither 2 nor 4 and up and it names a giver; else the hand-in), status, quest place and timer ("None" without a timer
flag, the time left, then "Finished"). A place is the cell's land coordinates (`LandDefs::gid_to_lcoord` 0x00497D70 over `inbound_valid_cellid` 0x00497C80) as `MapCoordinateText` of
`(x - 1024) * 0.1 + 0.5` and `(y - 1024) * 0.1 + 0.5` (Holtburg's cell 0xA9B4001A reads 42.2N, 33.6E), or "Indoors" for a cell the function refuses; the frame inside the cell is not read.
The headers (`ListenToElementMessage` 0x0049A690) sort by name (`ContractInfoSortName` 0x00495EF0: lower-cased, then code unit by code unit) or by status (`ContractInfoSortStatus`
0x00498A80: two done rows by the time left to repeat, otherwise the lower-cased status, equal statuses by the name); a second click on the same header reverses. Abandon sends the
selected row's contract (not 0) through `IActionApi.AbandonContract` (`ActionSource.Ui`; GameAction 0x0316, `CM_Social::Event_AbandonContract` 0x006A6450), refused at once outside the
world, for 0 and for a contract the table lacks, and Confirmed when ACE's delete (0x0315) takes it out of the table (5 s). A selection or a reselection message updates the details
(`CheckForDoubleClick`'s answer is unused, as in retail).

**Glitch fixes (the defaults).** (1) `--retail-contracts-stale-details` (`UiRetailGlitches.ContractsStaleDetails`, 8192): retail's `UpdateButtons` returns without touching the details when
no row is selected or the contract is not in the table, and leaves a place's text as it was when the contract names cell 0 (13 contracts of the dat name no giver's place, 2 no quest
area), so the tab shows an earlier contract's details after the last one is abandoned, after a lost selection, or beside a contract with no place; Lifestone clears them.
(2) `--retail-contracts-row-selection` (`ContractsRowSelection`, 16384): `RebuildContractListbox` (0x00499F80) keeps the selected row's index across a rebuild, so a header click or a tracker
change that reorders the list selects another contract, and Abandon then names it; Lifestone keeps the selected contract. (3) `--retail-contract-delete-adds` (the play options;
`GameSession.RetailContractDeleteAdds`): retail's `UpdateContractTracker` falls through to its add when a delete finds no tracker, so a "deleted" contract appears; Lifestone ignores the
delete and logs it (ACE deletes only a contract it sent). The two UI flags are part of `--retail-ui-glitches`; their values leave 2048 to slice e2.

**Deviations.** A contract the table lacks: retail's `RebuildContractList` reads the lookup's name unchecked (it would fault); Lifestone lists the row as "Contract id" (a placeholder) with
no status (what `AddContractToListbox` 0x004999D0 does for a missing contract), shows no details for it, and logs `TODO(quest-contract-unknown)` once per id. The rows start in the order of
retail's 32-bucket player table (the id modulo 32, then the id; within one bucket retail's order follows its insertion history) and sort stably, as STLport's `sort` does for up to 16 rows
(an insertion sort); beyond 16 its introsort may order equal rows otherwise. The world exit empties the table (whether retail's player system empties it at a log off is not read).

**Named TODOs.** `TODO(quest-contract-table)` (the ContractTable did not load: the rows are named by id), `TODO(quest-contract-unknown)`, `TODO(quest-progress-format)`,
`TODO(quest-display-contract)` (a 0x0315 with its display word: retail's `CPlayerSystem::SetDisplayContractTracker` 0x0055EB30 raises a notice whose listener is not read; ACE never sets it),
`TODO(quest-contracts-layout)` (an element missing from the layout) and `TODO(quest-standin-contracts)`: the offline stand-in's four placeholder trackers (`StandInContract.Placeholders`, on the
play-checks visit so the offline shell shows rows: contracts 187, 183, 50 and 297 at stage 1, stage 2, stage 3 with 20 hours to repeat, and stage 4 + 7). Placeholders on screen: those four
rows in the offline shell, and the "Contract id" name.

**Checks.** `ContractTableTests` (2, dats) in Lifestone.Data.Tests; `ContractCodecTests` (6) and `ContractSendTests` (2) in Lifestone.Net.Tests; in Lifestone.Client.Tests `ContractTests` (6:
the read model and the action), `StandInContractTests` (2), `ContractLinesTests` (24 cases: every stage, the countdowns, the contact rule, the places, the format, the sorts), `GameContractsTabTests`
(15: the controller over the real layout of panel 25, the stand-in answering the abandon) and `RetailUiOptionsTests.The_contracts_flags_restore_their_glitch_alone`. Review frames of the tab
are the lead's (offline Godot: the play-checks visit's four rows).

#### 23.14.2 The Journal and Page List tabs (slice e2)

Code: `RetailUi/Panels/GameJournalTab.cs` (`gmJournalUI`, 11.6096 0x00494CC0 to 0x00497BD0), `GamePageListTab.cs` (`gmPageListUI`, 0x00493420 to 0x00494C60) and `JournalBook.cs` (the page, the file, the
shared rules and the book), registered in `GamePanels.E2.cs`: both classes are `UIElement_Field` windows (`UiField`; `gmJournalUI::Register` 0x00495410, `gmPageListUI::Register` 0x004945A0) driven by the two
controllers, which are queued journal first. The tabs share one `JournalBook`, retail's global vector `g_JournalPages`; the page list deletes and opens pages through the journal controller, retail's
`g_JournalPanel`. Sources: the 11.4186 decompile of both classes, the layout dump (`cache/m3/2-2/layout-25.txt`) and the row template's (`cache/quest-e2/layout-pagelist-row.txt`, written by
`GameJournalTabsTests`; both gitignored). Neither controller builds anything per frame while hidden; an idle frame allocates nothing (the countdowns are compared as whole seconds and written only on a change).

**A page** (`PageInfo`, `PageInfo::PageInfo` 0x00494E50, `Clear` 0x00494F70) holds the label, title and notes, its number, the timer (running, the end on the journal clock, and the days, hours and minutes
typed) and the recorded location (set, east-west and north-south). The journal's fields: label 0x10000569 (16 characters, property 0x1E), title 0x1000056B (32), notes 0x1000056D (2,048, several lines, scroll
bar 0x1000056E), days, hours and minutes 0x10000576, 0x10000578, 0x1000057A (2 each), all editable in the layout (0x16); the location text 0x10000573 is editable in the layout too but never read back (retail's).

**Load and save.** The file is retail's `Journal-<world>-<character>.txt` (`CreateJournalPath` 0x00496940: `"%s%s-%s-%s.txt"` of the preferences directory, "Journal", the world and the character), here in the
host's store, the window layout's (`UiServices.ScreenLayouts`, section 21.8: `user://` on Godot, so `-IsolateUserData` isolates it; `--layout-store=memory` keeps it in memory), the names cleaned as the
layout's are (`ScreenLayoutFile.FileNamePart`). It is read once, at the end of the login: retail's global message 11, which `CPlayerSystem::SendLoginCompleteNotification` (0x00563C30) broadcasts with
LoginComplete, is the session's `SelfTravelChanged` to `Materialising` (or `Present`; a journal built after it loads at once). `ListenToGlobalMessage` (0x00497AC0) then loads (`LoadPages` 0x00496DA0), shows the
first page, or makes an empty one, and from then on the tab answers its buttons (`m_Loaded`). `OnVisibilityChanged` (0x00497BD0), on every show and hide after the load, puts the pages back in page-number
order (on a show), keeps the shown page (`SaveThisPage` 0x00495640: the fields' texts, the timer fields read as numbers, and the page number, into the page and its place in the book) and writes the file
(`SavePages` 0x00497550). A tab switch is a hide or a show, so is the page closing. A missing file is INFO and the empty journal; a file whose first tag is not `<NEWP>` reports retail's "Problem loading
journal: Your journal file does not create a new page!" in the spew box (`ReportInScroll` 0x00496AE0, text type 26; logged too) and loads no page; unreadable lines are one WARNING with their count, the
readable pages kept. A host with no store keeps the pages for the session (`TODO(quest-journal-store)`, logged once).

**The format** (`SavePages`, read back by `LoadPages`; `JournalFile`). Per page: `<NEWP>`, `<LABE> `, `<TITL> ` and `<NOTE> ` with their text (the notes' newlines written as tabs), `<DAYS>`, `<HOUR>` and
`<MINU>` with `%d`, `<LOC?>` TRUE or FALSE, `<LOCX>` and `<LOCY>` with `%f`, `<TIM?>` TRUE or FALSE, `<TIME>` with `%f`, then a blank line; one space between tag and value; CR LF line ends (text-mode
`fopen`; the client never sets `_fmode`). The page number is not written: pages are numbered by their order. The reader matches each line's first token (split at space, tab, CR, LF) whole; a text tag takes the
rest of the line after the one character that ended the tag, a number tag its next token by `sscanf` (a token that does not read keeps the field), a flag tag TRUE exactly; `<PNUM>` is read and dropped, other
tags are skipped.

**The pages.** The corner buttons (0x10000565 back, 0x10000566 on) stop at the first and last page; First 0x1000056F, Last 0x10000571; New 0x10000567 adds an empty page at the end and shows it (`NewPage`
0x00496B60); each first keeps the shown page. A page shows its texts, its timer fields as `%d`, its timer, its location and "~ n ~" (`GotoPage` 0x00496710, `UpdatePageNumber` 0x00495D50: 1 for a page numbered 0).
The page's own visibility message, shown, runs `Update` (0x00496870). `DeletePage` (0x004968B0) removes a page, numbers the rest from 1 and shows the first; the only page is emptied instead (`ClearCurrentPage`
0x004965C0, which leaves it numbered 0 until it is kept again). **Record** (0x10000574, `ResetLocation` 0x00496540) asks `CPlayerSystem::InqPlayerCoords` (0x00560E00): the player body's cell through
`LandDefs::gid_to_lcoord` (0x00497D70; `LandDefs.TryGetLandCoord`), each global cell coordinate turned into `(lcoord - 1024) * 0.1 + 0.5`; indoors (or with no position) the location is cleared and shows
"None". Lifestone reads the body the screen draws through the radar's player provider (the host wires it to the live body, section 21.4), else `SelfState.Position`. The text is `UpdateLocation` (0x00495BD0)'s
"%.1f%s, %.1f%s", north-south first (`MapCoordinateText`, shared with the contracts tab).

**The timer.** Start 0x1000057D reads the fields (`ResetTimer` 0x00495430), sets the end to the clock plus 86,400 times the days, 60 times the minutes and 3,600 times the hours, and shows the countdown text
0x1000057C in the fields' place, the button saying Reset (`ShowRunningTimer` 0x00496470); Reset clears the end and shows the fields again, the button saying Start (`ShowEditableTimer` 0x00495A50, also run at
`PostInit` 0x00496250). `ResetTimer` always answers 0, so its caller's branch to `ClearTimerText` (0x00494DC0) never runs. The countdown is `GetTimerText` (0x00495980): "None" when not running or the end is
not after 0, "Ready" when less than a whole second is left, else `ClientUISystem::DeltaTimeToString` (`ExamineCreatureLines.DeltaTimeText`); it is rewritten every 0.5 s while the tab shows (the frame message,
`UpdateRunningTimer` 0x00495B70). The journal clock is retail's `Timer::cur_time`: the server's time from each TimeSync (`ClientNet::HandleTimeSynch` 0x005448F0, `Timer::set_time` 0x0040FB00), here
`ServerTimeState.ServerSecondsAt(now)`, or, before any, the client's elapsed time (the session clock), as retail's timer counts before its first sync. A saved end is on the server's clock, so it holds across logins.

**The page list.** Its rows (template 0x10000589 of layout 0x21000067: number 0x1000058A, title 0x1000058B, timer 0x1000058C, label 0x1000058D, all text; the rows take no mouse, so a press is the list's own)
are copies of the book's pages (`m_PageListPages`; `RebuildPageList` 0x00494790), in the order (`SortPageList` 0x00494940), rebuilt with nothing selected (`RebuildPageListbox` 0x00493DD0, `AddPageToListbox`
0x00493960). A show (`OnVisibilityChanged` 0x00494C60) lists them again, searched when the field 0x10000587 holds text; every 0.5 s the timer column is rewritten (`RefreshPageListbox` 0x004936F0). The headers
(# 0x1000057F, Title 0x10000580, Timer 0x10000581, Label 0x10000582; `ListenToElementMessage` 0x00494AA0) sort by their column, the same header again reversing it: `PageInfoSortPageNumber` 0x00494CC0 (its
reverse, 11.4186 0x00494A60, has no 11.6096 entry), `PageInfoSortTitle` 0x00495DD0 and reverse 0x00496010, `PageInfoSortLabel` and reverse (folded with the contracts' name sorts, 0x00495EF0 and 0x00496130),
`PageInfoSortTimer` 0x00494CE0 and reverse 0x00494D60 (the running timers first, soonest first, then the rest by number). Texts compare lower-cased (`_wcslwr` under the English locale `gmClient::Init`
0x004049A0 sets) code unit by code unit. Search: 0x10000586 lists the pages whose label, title or notes hold the field's text in any case (`PageContainsString` 0x00493E40; an empty text holds everywhere).
Reset 0x10000588 empties the field and lists every page; retail's code then runs on into Delete's, which finds nothing selected after the rebuild. Delete 0x10000585 deletes the selected row's page through the
journal and lists every page again (retail's: the search field keeps its text). A double click (`CheckForDoubleClick` 0x00493420 on the list's reselect message 0x43: the same row within a second) shows the
row's page in the journal and shows the journal's page, so the panel opens the Journal tab (`UIElement_Panel::ListenToElementMessage` 0x0046C370).

**Deviations and fixes.** Two glitch fixes, each the default with a flag (both in `--retail-ui-glitches`; `UiRetailGlitches`):
- `--retail-journal-double-click` (`JournalDoubleClick`): one press on the list selects the row twice, once when the list hears its own press message (`UIElement_ListBox::ListenToElementMessage` 0x0046E710,
  a left press) and again in `UIElement_ListBox::MouseDown` (0x0046E760); on a selected row both are reselects at the same moment, so retail opens the page on any second click on the selected row, however
  late. Lifestone counts the first reselect of each press only (the router's press count) and forgets the last click when the list is rebuilt.
- `--retail-journal-timer-fields` (`JournalTimerFields`): retail reads the timer fields with `wcstoul(text, 0, 0)` (`ResetTimer`, `SaveThisPage`), so "08" and "09" read as 0 (octal) and "-1" as 4,294,967,295,
  whose seconds wrap in 32-bit products so the timer is Ready at once. Lifestone reads the leading decimal digits (no sign) and multiplies in doubles.

Other differences: equal pages keep their order in a sort (an insertion sort, which is what STLport's `sort` runs for 16 pages or fewer; past 16 its introsort may order ties differently); a countdown past
2^31 seconds is capped (retail's 32-bit narrowing wraps; only a hand-edited end reaches it); the reader counts unknown tags, values that do not read and tags with no value as unreadable lines (retail is
silent, and crashes on a number or flag tag with nothing after it), treats a number past 32 bits as unreadable (MSVC's `sscanf` overflow is not confirmed) and reads each line whole (retail's `fgets` buffer is
2,100 bytes); the file goes through the store as text, UTF-8 on Godot, where retail converts with the system code page (`to_spstring` with code page 0, '?' for what it lacks): an ASCII journal is byte-identical
(`TODO(quest-journal-codepage)`, logged once when a page with other characters is saved). Lifestone also keeps the page and writes the file when the shell ends with the Journal tab open (whether retail's
teardown runs the hide is not confirmed). Kept as retail does them: Record indoors clears a recorded location; a file that does not start with a new page is replaced by the next save; after Delete the list
shows every page while the search field keeps its text.

Named TODOs of 23.14.2: `quest-journal-store` (no host store), `quest-journal-codepage`, `quest-journal-name` (the character's name unknown at the end of the login: the journal lasts for the session),
`quest-journal-layout` and `quest-pagelist-layout` (a page or element missing from the layout). Checks: `JournalFileTests` (12: the format written and read back, a hand-written retail-shaped file, a file with
no first page, unreadable values, the name, the countdown text, every order and its reverse, the search, the timer fields both ways, the timer end, the map location) and `GameJournalTabsTests` (19, over the
real layout and the shell's own controllers with a memory store: the row template, the load at the end of the login and the file read back, the bad-file report, unreadable lines, page turning, edits kept
across turns and hides and the file the hide writes, Record and None, the countdown on the clock and Reset, a running timer kept with its page and shown in the list, the timer fields both ways, an idle frame
allocating nothing, every header and its reverse, search and Reset, Delete and the emptied last page, the double click, two quick clicks, two slow ones, and retail's late second click). Review frames of the
two tabs are the lead's (no Godot run in the slice).

### 23.15 The map page: the map tab

**The page.** Panel 16 (element 0x1000018C, opened by the toolbar's map button 0x1000019A or by F10, the toggle action 0x16 in the real key map) is a `UIElement_Panel` with two tabs: the map (tab text 0x100001F3 over
`gmMapUI`, class 0x10000026, page 0x100001F6, the open tab) and the house (0x100001F4 over `gmHouseUI`, class 0x10000025, page 0x100001F7); 0x100001F5 is the page's close button (the toggle action). Both
classes register as plain fields (`gmMapUI::Register` 11.6096 0x004A1EC0, `gmHouseUI::Register` 0x004A2AC0; `GamePanels.F1.cs`). Layout dump: `cache/m3/2-2/layout-16.txt` (`PanelLayoutDumpTests`) and the
note and house-marker tooltip templates in `cache/map/` (`MapPageLayoutTests`); both derived from the dats, never committed.

**The map tab** (`GameMapPage`; `gmMapUI` 11.6096 0x004A1BA0 to 0x004A2680). `PostInit` (0x004A1FA0) finds the date and time text 0x100001EB, the coordinates text 0x100001EF, and inside the map button
0x100001EC (its picture is the layout's) the player marker 0x100001ED and the house marker 0x100001EE. The map's integer properties 0x1000004E, 0x1000004F, 0x10000050 and 0x10000051 are the marker area's
first and last column and row. `Update` (0x004A21E0) runs when the tab's own visibility message says shown, and every 5 s while it shows (`ListenToGlobalMessage` 0x004A2650 on the frame message):
- the date text is `"Date: %s\nTime: %s"` of `GameTime::GetDateTimeString` (0x005A7640), one space each with no game time, written only when it changed (`MapRules.DateTimeText`). Lifestone's game time is
  the sky's clock (`PlayMode.AttachSky`, the map page's `DateProvider`), so the page names the day the sky is lit for;
- outside (`CPlayerSystem::IsOutside` 0x0055E5C0: the body's cell has a low word below 0x100), the coordinates text is `"%.1f%s, %.1f%s"` of the player's cell (`CPlayerSystem::InqPlayerCoords`
  0x00560E00: `(lcoord - 1024) x 0.1 + 0.5`; `MapCoordinateText`, as the journal's Record) and the player marker is placed there; inside, the text is empty and the marker hidden. The body is the one the
  screen draws (the radar's player provider), as the journal's;
- `PlaceMarkerOnMap` (0x004A1BE0, `MapRules.MarkerPosition`): on each axis the area's first pixel, less half the marker (integer division), plus the area's pixel count times `10 x value + 1024` over
  2048, truncated toward zero; the north-south value is counted down from 2047, so north is up. The marker moves within the map and shows;
- the house marker (`MapRules.HouseMarker`): the owned house's position (`GameState.House`; `RecvNotice_UpdateHouseData` 0x004A1BA0 keeps none for an apartment, type 4, and
  `RecvNotice_FailedHouseTransaction` 0x004A1BD0 clears it) hides the marker when it is not valid (`Position::IsValid`); a valid one goes to its outdoor cell (`Position::get_outside_cell_id` 0x004527F0
  over `LandDefs::adjust_to_outside` 0x005AAC70) and, with land coordinates, to `(lcoord - 1024) x 0.1 + 0.5`; otherwise it stays where it was. The marker's own tooltip is the layout's.

**The town notes** (`AddMapNote` 0x004A1EE0). `PostInit` makes one note per row of a table in the exe (not in the dats): the map's tooltip template (enum property 0x47 = element 0x100001F0 of the layout in
DID property 0x48, 0x21000026: a 10 by 10 button whose 1-pixel frame shows only in its rollover state), as a child of the map, moved to the row's box, sized to it and given the row's name as its tooltip.
Lifestone keeps no copy of the table: `RetailMapNotes` (`Lifestone.Data/Ui`) reads it from the user's own `acclient.exe` beside the dats, read-only, after checking the file's SHA-256 against the pinned
11.6096 build (the table's address and the read: docs/research/retail-addresses-m2.md §1.10). The host reads it once (`RetailUiLayer.MapNotesOnce`, `UiServices.MapNotes`), the page runs the read on a thread of its own at below-normal priority (`LowPriorityWork`, never the thread pool) and adds the
notes in its step once the read has finished. Without the exe, with another build or with a row it cannot read whole, the map has no notes and logs `TODO(map-town-notes)` once.

**Not built.** The map's click teleports a PSR, an administrator, to the cell clicked (`ListenToElementMessage` 0x004A2680); a player's click does nothing, so Lifestone's does nothing. The house tab
is section 23.15.1. `TODO(map-layout)` names a part of the page missing from the layout.

**Checks.** `MapRulesTests` (16 cases on made-up inputs: the pixel, the truncation toward zero, the area's offset, outside, the date text, the house marker's three outcomes), `RetailMapNotesTests` (7, a
made-up PE image: rows in order, a bad name pointer, an empty name, a box off the map, a table past its section, a non-PE file, a missing file and another build's hash) and `GameMapPageTests` (8, over the
real layout through the shell the game builds: the page is built and opens on the map tab with no NotInM3 dialog; the coordinates and the marker outside and their clearing inside; the date line, the
five-second update while shown only and the update at each show; the house marker for a villa and none for an apartment; made-up notes from the tooltip template at their boxes with their tooltips; the notes' read on a thread of its own and not on the pool; no
exe, no notes, one line; and the user's exe when present: 53 distinct notes inside the map and Holtburg's note at the marker of a cell of landblock 0xA9B4). The page has one review frame per tab in
the panel frames (`16a-map`, `16b-house`, `PanelFramesPlan`). F10 now opens the page (`GameShellG4Tests.Every_panel_key_of_the_real_key_map_opens_its_built_page_or_the_NotInM3_message_naming_it`).

#### 23.15.1 The map page: the house tab

`gmHouseUI` (class 0x10000025, tab page 0x100001F7 under header 0x100001F4; 11.6096 0x004A2A40 to 0x004A3850) is `GameHouseTab`, a second controller of page 16 (`GamePanels.F1.cs`), with its text in
`HouseRules`. It was read in the 11.4186 decompile and checked in the user's 11.6096 exe, read-only: every sentence is in its `.rdata` (0x007AC6F4 to 0x007AC8B0, 0x007E83E0 to 0x007E8478), and the colour
pushes and the day count's constants were read from the machine code.

**The list** (`PostInit` 0x004A2A40). The tab is one list box, 0x100001E6. Each line is a row of its first template (layout 0x21000025, element 0x100001E7: a 280 by 28 text element whose colour list is
white, green and yellow), set to fit its text (attribute 0x29) and given the line in font 0 and the line's colour (`AddHousePanelText` 0x004A2B40).

**The lines** (`DisplayHouseData` 0x004A36B0, seven writers in turn, each adding its line or nothing):

1. `DisplayBuyPayment` (0x004A2E60): with no house, the line that says so; otherwise the price head and each price line as its count and name, joined by commas (`HousePaymentList::ComposeText`
   0x005BC210; a name is singular for one, else the plural name, `HousePayment::GetName` 0x005BBC90).
2. `DisplayRentPayment` (0x004A2F50): the rent head and each rent line as paid/required and name (`ComposeText2` 0x005BC2A0).
3. `DisplayBuyTime` (0x004A2FF0): when it was bought.
4. `DisplayRentTimes` (0x004A3090): when this maintenance period ends (the period's start plus 2,592,000 seconds, 7,776,000 for an apartment: the doubles at 0x007E83D0 and 0x007E83D8), and when maintenance is
   next due: one period on, or two when this one is paid or the house is maintenance-free (`HousePaymentList::IsPaidInFull` 0x005BB7E0).
5. `DisplayLocation` (0x004A3210, `GetHouseLocation` 0x004A2AE0): the house's outside cell as map coordinates, north-south first; none for an apartment.
6. `DisplayWarningText` (0x004A3350): the rent paid (or maintenance-free) sentence in green (colour 1), else the warning in yellow (colour 2) naming the period in days
   (`HouseSystem::ConstructRentWarningMessage` 0x005BC4A0: the period times the double at 0x007E83E8, the nearest double to 1/86400, cut to an integer: 30, or 90 for an apartment; the product rounds to
   30.0 and 90.0 in double and in single precision).
7. `DisplayPurchaseTimeText` (0x004A3440): from the player's integer quality 0xC7 (ACE's `HousePurchaseTimestamp`, 0 when absent): more than 2,592,000 seconds after it, the player may buy again (after
   abandoning the house held, if any); otherwise the date the wait ends, noting that apartments are exempt. No player, no line.

**Times** (`HouseSystem::ConvertTime` 0x005BC3F0): 0 reads N/A; otherwise the C runtime's `%c` of the local time. `gmClient::Init` (0x004049A0) sets the "English" locale at start (it pushes the string at
0x00794BB8 to `setlocale` with category 0), whose `%c` is its short date, a space and its time: `M/d/yyyy h:mm:ss tt` (`RetailTimeText.Format`, Windows' English (United States) defaults; a regional-settings
override on the machine, which the C runtime might follow, is not). A negative time has no local time and adds nothing.

**Updates.** The list is rebuilt on the session's `HouseInfoChanged`: a HouseData (0x0225, `RecvNotice_UpdateHouseData` 0x004A3800) or a HouseStatus (0x0226, `RecvNotice_FailedHouseTransaction` 0x004A3810,
which forgets the house), whether or not the tab shows, and once when the controller is made if the house is already known. Before the server's first word the list is empty, as retail's is.
`RecvNotice_UpdateRentTime` (0x004A3820) and `RecvNotice_UpdateRentPayment` (0x004A3850) are not applied: ACE never sends 0x0227 or 0x0228, and the session logs them by name.

**The query at login.** Retail asks for the house when the player is set up: `CPlayerSystem::Handle_PlayerDescription` runs `CPlayerSystem::InitializePlayer` (0x00564310) once per world
entry, and it ends with `CM_House::Event_QueryHouse` (0x006AB960). Lifestone's Action API does the same (`QueryHouseAtSetup`): the world entry's PlayerDescription makes one HouseQuery owed, sent
(source Client) as soon as the player is in the world, since ACE sends the description just before the player's PlayerCreate (`Player_Networking.SendSelf`); a second description in the same entry
asks nothing, and leaving the world resets it. An offline stand-in with no world asks nothing; the stand-in world answers as ACE does for a character with no house. The autopilot's villa track asks
only while the house is unread, so it normally finds it known.

**Fixes** (`--retail-house-tab-text`, `UiRetailGlitches.HouseTabText`, restores both; part of `--retail-ui-glitches`): retail picks S and W by the cell's column or row below 1024, so the cells within half
a unit north or east of the centre read 0.1S to 0.4S; Lifestone follows the sign, as the map's own coordinates do (`MapCoordinateText`). And retail's plural test for a line with no plural name reads the
name's terminator (the machine code at 0x005BBD2C indexes the length that counts it), so it always adds "s"; Lifestone adds "es" after an s or an x. ACE always sends a plural name.

**Checks.** `HouseRulesTests` (12 cases on made-up houses: no house, an unpaid villa's eight lines in order and colours, paid and maintenance-free, an apartment, the purchase wait's edge, the times and the
zone, the names, the separators, and the location's letters both ways), `GameHouseTabTests` (5, over the real layout through the shell: empty before the server's answer, the stand-in's no-house answer to the login query listed,
rows of the template fitted and coloured for an unpaid and a paid villa, and the no-house lines) `HouseTests` (the login query: owed at the description, asked once in the world, once per entry; none without a description) and the play check `the-house-tab-lists-the-answer-to-the-login-house-query` (the stand-in server answers a HouseQuery as ACE does for a character with no house: HouseStatus 0x0226, `StandInWorld.House.cs`).

### 23.16 Using one item on another, the pointers and the busy count (retail-gap S01)

Retail's `ItemHolder` is `GameItemUse` (`RetailUi/Panels/GameItemUse.cs`, built by `GamePanels.S01.cs` on the inventory page and attached to `UiElementManager.ItemUse`), its rules the pure `ItemUseRules`
(`RetailUi/Core/ItemUseRules.cs`), and the pointer's one owner `UiCursorState` (`RetailUi/Core/UiCursorState.cs`). Read in the 11.4186 decompile; addresses are 11.6096. A tool's use goes out as GameAction 0x0035
(`IActionApi.UseOnTarget`, `CM_Inventory::Event_UseWithTargetEvent` 0x006AD3E0), a plain use as 0x0036 (`IActionApi.Use`); ACE's `Player.HandleActionUseWithTarget` and `HandleActionUseItem` decide what they do
and end each with a UseDone. Nothing new on the wire. The automation keeps its own `UseWithTarget`, `UseManaStone` and `UseRecipe`.

**The rules on an object** (`ItemUseRules`). `ItemUses` (0x004FD860 to 0x004FD8F0) reads the CreateObject's Usable word: useable when bit 0x1 is clear (an object whose description carries no Usable field is
useable and untargeted: `PublicWeenieDesc`'s reset sets the word to 0); targeted when any bit of the high word is set; the least-limited source and target uses. `DetermineUseResult` (0x00589290): a loose object
(no container, not Stuck, not wielded by another, not a container unless a component pack) goes in the pack (2); an owned weapon, caster or WieldOnUse item not wielded is wielded (3, or 8 with WieldLeft); an
owned wearable not worn is worn (4); an owned Ust opens the salvage panel (6); a game board not owned begins a game (7); else useable (1), another player (5, trade) or nothing (0). `IsContainer` (0x004A48A0) is
RequiresPackSlot 0x00800000 or a capacity; `IsComponentPack` (0x00589230) asks whether the weenie class is a data id of the DualEnumIDMap of group 0x10000001 enum 5, through the id-to-enum table `DualEnumIDMap::InitLoad` (11.4186 0x00415EE0) fills from both enum-to-id tables (`ItemEnumMaps`). The end-of-retail dats resolve it to 0x27000003, whose data ids are the five foci (ACE's weenies 15268 to 15271 and 43173); a character (ACE's weenie class 1, "human") is not one, so the use of another player is analysed and reaches 5. `TargetCompatibleWithObject` (0x00588350) refuses in retail's words
("You must own the X to use it", "You must wield ...", "You can't use the X on an item you are trading", "... on what you don't own", "... on what you aren't wielding", "Cannot use the X on yourself",
"Cannot use the X with the Y") and otherwise shows "Using the X on Y" for a player target, "Using the X with the Y" for anything else. Names are `GetObjectName` NAME_APPROPRIATE (0x0058F510,
`RetailObjectName`, section 23.5).

**Using** (`GameItemUse.UseObject`, `ItemHolder::UseObject`). In order: a second use within 0.2 s is dropped; an attack in progress refuses ("You cannot move or use an item while attacking"); an item in the
open vendor is ignored; results 2 to 7 go to `UsingItem` (2 is a pick up, `PlaceInBackpack`; 3, 4 and 8 a wield at the first free valid location unless the call site has its own: `AutoWield` 0x005617D0 takes the right side for 3 and the left for 8, and `AutoWieldIsLegal` 0x0055FAD0 refuses a held non-caster outside peace with "Cannot hold X while in combat" in the spew box, silently for `AutoSort`'s 4; 5, 6 and 7 are hooks for the
trade, salvage and mini-game slices, a named TODO until they attach); an item in the trade window or a Wielded-only tool not wielded refuses; a targeted tool enters the use-target mode (`SetTargetMode`
3: "Choose a target for the X", UICURSOR 39 at (14, 14)); a useable object asks first when it is the PK or NPK altar, or a volatile rare with ConfirmVolatileRareUse on, else sends 0x0036 with "Using the X" or
"Approaching X" for a creature; a not-useable object says "You can't open or close this X that way" for a door, "To attack X, click on the dove icon first" for an attackable one in peace, "The X cannot be
used" otherwise (nothing in a combat mode). `UsingItem` runs again after every send with the result recomputed, so a WieldLeft item is used and then wielded on the left; `forceUse` skips both. The double
click in a pack list (`UIElement_ItemList::ListenToElementMessage` 0x004E59E0), the world double click, the toolbar's Use, the use mode's click and every item slot of the hotbar all call it, so each of them asks another player for a trade (result 5, section 23.21). The world double
click (`RecvNotice_SmartBoxObjectFound` 0x004E6760, reason 4) drops an unknown or UiHidden object and uses the selection only when the player does not wield it.

**The tool on its target** (`TargetAcquired` 0x00589D20). The target is whatever the use-target mode's click names: an item cell, the world object (`HandleTargetedUseLeftClick` 0x004E6010; an unknown or
UiHidden object runs nothing), the paperdoll figure (the player), a shortcut slot's item, or the player through `UiTargetMode.SelectSelf` (the select-self action 0x1000002A, which S04 binds). After the
compatibility test: an empty mana stone (no UiEffects Magical: retail reads the weenie word at offset 228, `_effects`, after `_useability` 216, `_targetType` 220 and the float `_useRadius` 224 that three 11.4186 call sites read as a range; ACE's charged stones 4612 and 4613 carry UiEffects 1, the empty 2434, 2435 and 27331 none) refuses a Retained item with a chat line and
otherwise asks "Are you sure you want to attempt to destroy your Y and drain its mana into this stone?"; salvage with UseCraftSuccessDialog off asks "... apply the X to the Y? The Y may be destroyed." (the
tool's " (100)" removed); else 0x0035 goes at once. With UseCraftSuccessDialog on the server asks instead (ACE `RecipeManager.UseObjectOnTarget`, already shown by `ServerConfirmation`).

**The pointer** (`UiCursorState`, `ClientUISystem::UpdateCursorState` 0x005653D0). Busy first (14, or 15 over an object), then the use mode (12/13 at (14, 14)), the examine mode (10/11), the use-target mode
(39, or 40 over a compatible object and 41 over another, at (14, 14)), melee or missile (3/4), magic (5/6), else 1/2; shown as the default pointer only when its image changes. It is chosen again when the
busy count crosses 0/1, the target mode or the combat mode changes, and the object under the pointer changes. That object (`UIElement_SmartBoxWrapper::FindObject` 0x004E60C0, every frame): an item cell
under the mouse names its item (0 when empty), else the world's hover search (`WorldPicking.TryPick`, the click's own polygon pick: `SmartBox::find_object` 0x00451CA0 always passes the polygon flag to `Render::set_selection_cursor` 0x0054C360), filtered
for unknown and UiHidden objects. The player's own figure is found too (third person), as retail's pick has no player test (docs/avatars.md section 18).

**The busy count.** Each use the UI sends raises `UiBusyCount` until its own handle ends (its UseDone, a refusal or the timeout); a UseDone with a code shows the code's line (`Handle_Item__UseDone`
0x005656A0, display only). Deviation: retail decrements at every UseDone, which the automation's own uses would underflow, so the count pairs each UI use with its end; the automation's uses do not raise it.
`OnEndCharacterSession` is `GameItemUse.Dispose`: the mode ends, the holds go, the pointer resets.

**Fixes** (`--retail-target-use`, `UiRetailGlitches.TargetUse`, part of `--retail-ui-glitches`, restores both): retail searches the world at the mouse behind every window, so over a window the pointer can
claim an object (and a target) that a click there cannot reach; Lifestone searches only over the 3D view and item cells. And retail's empty stone used on the player asks to destroy "your" character; Lifestone
sends it without the question (ACE cancels it, `ManaStone.cs` 84-85).

**The repeat guard and the ready test.** `UseObject` ignores a use within 0.2 s of the last (`ItemHolder::m_timeLastUsed`), then asks
`ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest` (0x0058DE80): the one rule `GamePlaceRules.ReadyForUiMove`, which the drops and the paperdoll ask too (section 23.10). It refuses with "You can only
move or use one item at a time" while the drops' outstanding UI move (`GameDropState.LastMove`, retail's `prevRequest`, which `GamePanels.S10.cs` hands the item use as `GameItemUse.Drops`) waits, and with
"You cannot move or use an item while attacking" while retail's `attackInProgress` is set (`AttackSequence.Commenced`: `HandleCommenceAttackEvent` 0x0056BA60, on 0x01B8 alone, sets it, and
`HandleAttackDoneEvent` 0x0056D250 clears it on any code; ACE sends 0x01B8 only before a repeat, so a sequence's first swing leaves the use ready). A use that moves an item records that move: result 2
goes through `GameItemUse.PlaceInBackpack`, which `GamePanels.S10.cs` sets to the drops' `CPlayerSystem::PlaceInBackpack` (0x0055E5E0; `ItemHolder::AttemptToPlaceInContainer` 0x00588F70 sends through
`UIAttemptMerge`, `UIAttemptSplitToContainer` or `UIAttemptPutInContainer`, with the toolbar's split amount), and a wield records its whole-item wield (`UIAttemptWield` 0x0058E3C0); a missing hook sends a
plain pick-up and logs `TODO(target-use-place-in-backpack)`. Every UI use reaches `GameItemUse`, a salvage tool's too, so the guard has one home.

**Hooks and named TODOs.** `UsingItem`'s results 5, 6 and 7 call the hooks the seams set: `GameItemUse.OpenTrade` and `InTrade` (`GamePanels.S14.cs`), `OpenSalvagePanel` (`GamePanels.S13.cs`, section
23.20) and `BeginGame` (`GamePanels.S24.cs`); a missing or declined hook logs `TODO(target-use-open-trade)`, `TODO(target-use-salvage-panel)` or `TODO(target-use-begin-game)` once.
`TODO(target-use-component-packs)` logs when the component-pack map is not attached; a material without a name is the lookup's `TODO(material-name)` (section 23.5).

**Stand-in.** The stand-in key and Handy Healing Kit carry ACE's Usable and TargetType (world weenies 291 and 628), every stand-in placement is Stuck as ACE's portals, vendors, creatures and chests are, and a
tool the stand-in knows no rule for gets ACE's base answer (`StandInWorld.TargetUse.cs`: a missing source or target is a bare UseDone, the tool on itself the two "itself" lines, anything else "The X cannot be
used on the Y."). The Healing Kit and the Potion of Healing stay on the heal rules.

**Checks.** `ItemUseRulesTests` (24: the use words of ACE's kit, key, stones, dye, salvage and potion, the compatibility lines, `DetermineUseResult`'s order, containers and component packs, the attack rules,
names, the pointer table, the confirmations), `UiCursorStateTests` (5), `UiTargetModeTests` (the item use, `SelectSelf`, `RunOnShortcut`), `UseOnTargetTrackerTests` (4), `StandInTargetUseTests` (3),
`ItemEnumMapsTests` (the two dat maps: the material names ACE names, the five foci as component packs and weenie classes 0 to 5 not, the table order), `GameItemUseTests` (19, over the real layout: the kit's mode, send and busy pointer, the key, the stones, salvage, plain uses and altars, the refusals, the repeat guard,
the pick up, the use of another player from the call, the toolbar and the use mode (result 5, never a pick up), a focus as a component pack, the left wield, the hold refusal in combat, the toolbar's use mode, the hotbar hook (every item slot, a spell slot ending a mode), the wielded-item guard, the busy holds, the UseDone line, the pointer over cells and the world), and the play checks `a-tool-double-clicked-in-the-pack-asks-for-a-target`,
`the-target-pointer-reads-what-is-under-it`, `a-click-on-the-chest-uses-the-key-on-it`, `escape-ends-the-target-mode-and-sends-nothing` and `the-tool-used-on-yourself-is-refused-by-the-client`, with the review
frame `s01-target-mode` (the pointer is the system cursor and is not in a frame; the rows read it from the cursor controller). The rows judge the use-target pointer with the mouse moved off the key's cell
to empty world space (over the cell the pointer reads the key itself), find the chest's spot by the click's own pick, and wait out the 0.2 s repeat guard on `GameItemUse.ReadyAt`. The chest's spot is judged
once the camera has settled (`camera-settled`, 1.0 s: the chest's projection moves under 1 px between two frames) and picks the chest 6 px away on every side; the click goes through the router, and a pick
in the click's own frame that is not the chest fails the row with nothing sent. When an element holds the focus at the Escape row (the effects indicator an earlier check clicked, section 8),
the row judges both Escapes: the first gives the focus up with the mode on and nothing sent, the second ends the mode. The key and the chest are the stand-in's placeholders.

### 23.17 The social page: the squelch tab

The social page (panel 12, layout 0x21000005 element 0x1000018F; base 0x1000028B of layout 0x21000031) has four tabs (its tab table, property 0x2E): Allegiance 0x1000028C (gmAllegianceUI 0x1000002C, S07), Fellowship 0x1000028E (gmFellowshipUI 0x1000002D, S08), Friends 0x10000512 (gmFriendsUI 0x10000045, S08) and Squelch 0x1000053B, whose page 0x1000054A is `gmSquelchUI` (class 0x10000047, base 0x1000053C of layout 0x21000060; 11.6096 0x0048C440 to 0x0048D320). `GamePanels.S05.cs` registers the class as a `UiField` (`gmSquelchUI::Register` 0x0048D320; the constructor 0x0048D1B0 builds on `UIElement_Field`) and queues `GameSquelchTab`, so the page opens from the toolbar's social button. The other three tabs have their own controllers (sections 23.18 to 23.18.3), so no tab of the page is a placeholder.

- **Elements** (`PostInit` 0x0048C440): the list 0x1000053E, the name box 0x10000540, Remove 0x10000547, Squelch Character 0x1000054B, Squelch Account 0x1000054C. The boxes are the dats', read through the layout code.
- **Rows** (`RefreshSquelchDisplay` 0x0048C9F0, `AddSquelchDisplay` 0x0048C6C0): one row of the list's template (element 0x10000541) per character entry of the squelch DB (`GameState.Squelches`, GameEvent 0x01F4), its text 0x10000542 the name in state 0x10000056 (a character) or 0x10000057 (an account squelch, ACE's `CharactersPlus`); each inserted before the first name that compares greater, ordinally (`FindSortedInsertPosition` 0x0048C5E0: "bob" sorts after "Zed"); nothing selected after a rebuild. An entry with an empty mask is skipped; retail's `NextSquelchIteration` (0x0058A790) stops the list there (G5; ACE never sends one). The list is rebuilt on the session's `SquelchesChanged` (retail's UpdateSquelchPanel notice 0x004DD27C), shown or not; showing the tab does not refresh it.
- **Buttons** (`UpdateButtons` 0x0048C520, `ListenToElementMessage` 0x0048CB40): Remove is enabled (state 1) with a selected row, else disabled (13); the two squelch buttons are enabled while the name box holds text. Retail's `UpdateButtons` (run by a refresh and by a list selection) enables them whatever the box holds (its 50-entry cap reads a list that is never filled, so no cap applies), and a squelch click clears the box and disables the clicked button alone, which `--retail-chat-commands` restores (G4).
- **Clicks**: Remove sends ModifyAccountSquelch(0, name) for an account row and ModifyCharacterSquelch(0, 0, name, 1) for a character row; Squelch Character sends ModifyCharacterSquelch(1, 0, text, 1) and Squelch Account ModifyAccountSquelch(1, text), and the box clears. ACE answers with an F7E0 line and a new SetSquelchDB (`SquelchManager`), which rebuilds the list.
- **Offline**: the stand-in answers the squelch messages as ACE's `SquelchManager` does, finding names and ids in its one registry (`StandInWorld.FindPlayerByName` and `FindPlayerByGuid`, ACE's `PlayerManager.FindByName` and `FindByGuid`): the player, the character list's other entries (the player's own account, so an account squelch of one is "You can't squelch yourself!") `StandInWorld.KnownName` (a placeholder of another account) and, from its invitation on, the placeholder fellow (another account, online); "NAME not found." for any other.
- **Checks and frame**: `GameSquelchTabTests` (the page's four tabs and the tab's elements from the dats; the rows' template, order and states; the buttons; a squelch typed in the chat coming back from the stand-in as a row and Remove taking it away; the rules' G4 and G5 both ways); play check `squelch-command-and-tab-agree` (`PlayChecks.PanelS05.cs`, with the six chat checks of section 21.2); review frame `12d-squelch.png` (`PanelFramesPlan`; S07 and S08 add 12a to 12c).

### 23.18 The social page

Page 12 (0x1000018F, a `UIElement_Panel`, 300 by 362; toolbar button 0x10000197, toggle action 0x0D) holds four tabs, in the dats' order (the panel's tab table, property 0x2E): allegiance (header
0x1000028C, page 0x10000291, flagged to open first), fellowship (0x1000028E, 0x10000292), friends (0x10000512, 0x10000513) and squelch (0x1000053B, 0x1000054A). Each tab is a controller of its own on
page 12, as the map page's two tabs are, registered by its seam (`GamePanels.S07.cs`, `GamePanels.S08.cs`, `GamePanels.S05.cs`); the first registered makes the page Built. The fellowship and friends
tabs are sections 23.18.2 and 23.18.3; the squelch tab is section 23.17. One review frame per tab (`PanelFramesPlan.TabbedPages[12]`: 12a-allegiance, 12b-fellowship, 12c-friends, 12d-squelch). A tab
page whose class has no runtime (the class registry stands a generic element in) is a placeholder: `SocialTabPlaceholders` writes "Placeholder: this tab (<class>) is not in Lifestone yet; it shows
retail art only." each time it comes to show and logs `TODO(social-tab-placeholder)` once; a tab whose slice registers its class is quiet (all four are registered on this tree).

#### 23.18.1 The social page: the allegiance tab

`gmAllegianceUI` (class 0x1000002C, a `UIElement_Field`; `Register` 11.6096 0x004914D0; 0x00490B90 to 0x004933F0) is `GameAllegianceTab` (`GamePanels.S07.cs`), with every rule in `AllegianceRules`. It
was read in the 11.4186 decompile; the layout, the vassal row template and the strings were read from the user's dats (dumps in `cache/social/` and `cache/ui/build/S08-fellowship-friends/`, never
committed).

**The elements** (`PostInit` 0x00491170): the allegiance name 0x10000251, the player's followers 0x10000252 and rank 0x10000253 (texts); the monarch field 0x10000255 with its label 0x10000256, name
0x10000257 and followers 0x10000258; the patron field 0x1000025A with its name 0x1000025C; the vassal list 0x10000260 (rows of template 0, layout 0x2100002F element 0x10000266: the name 0x10000268, the
pass-up 0x10000269 and the offline mark 0x100004AA, a text carrying the layout's offline string); the "Ignore allegiance requests" box 0x10000262 (`UIOption_Checkbox`); the Swear 0x10000263, Break
0x10000264 and Kick 0x10000265 buttons. The pass-up sub-field 0x10000490 and its value text 0x10000492 exist twice, once in each field: the controller looks each up inside its field, as retail does
(a lookup from the tab finds the monarch's copy). A missing element is named in one error (`TODO(social-layout)`) and its part does nothing.

**The strings** (table enum 0x10000001; their variables read from the dats): `ID_Allegiance_CharacterName` {NAME}, `_Followers` {FOLLOWERS}, `_Rank` {TITLE, RANK}, `_RankBuffed` {TITLE, RANK, RANKBUFF},
`_MonarchLabel`, `_PatronSlashMonarchLabel`, `_VassalExperiencePassedUp` {VALUE}, and the four dialogs `_SwearConfirmation`, `_BreakConfirmation`, `_KickConfirmation`, `_AcceptSwearConfirmation`
{PLAYER}. The box's label and tooltip are `ID_PlayerOption_IgnoreAllegianceRequests` and its `_Help` (table enum 0x10000003). A token that does not resolve draws the token and logs
`TODO(allegiance-strings)` once.

**When it asks.** `Event_UpdateRequest` (GameAction 0x001F {u32 on}, 0x006A81C0) with the busy count up: at the build, when the tab shows (`OnVisibilityChanged` 0x00491520), when the player's description
arrives (`RecvNotice_PlayerDescReceived` 0x00491020) and when the player's Patron (25) or Monarch (26) instance id changes (`OnQualityChanged` 0x00491090, one body for a change and a removal); off (0)
when it hides, which ends the wait. ACE ignores the word and always answers 0x0020 then 0x01C8 (`GameActionAllegianceUpdateRequest.cs`). A shell built before the world entry asks again when the world is
entered (retail's `PostInit` always runs in the world). The build draws a profile the session already holds but keeps the wait: only an answer ends it (`PostInit` 0x00491170 never runs
`Update`). **Lifestone's guard:** retail holds the busy count until an answer comes; the wait also ends, logged, when the newest request's handle ends without one
(refused, failed, timed out or cancelled: a 0x0020 the codec refused, a replay). ACE always answers, so this is not a glitch fix and has no flag.

**Update** (`Update` 0x00492950, on every 0x0020 and on a 0x0003 while waiting; the profile is the session's copy, `GameState.Allegiance`, as `ClientAllegianceSystem::Handle_Allegiance__AllegianceUpdate`
0x0056AEC0 keeps it):
- `UpdatePlayerData` (0x00491610): the allegiance's name; the player's followers (the profile's total vassals); the rank from the player's own record, the buffed rank from PropertyInt 30 AllegianceRank.
  Equal, the rank line; else the buffed line with RANKBUFF = buffed - rank, in the text's state 0x10000014 (green). The enchantment notice re-runs it alone (`RecvNotice_EnchantmentsChanged` 0x00492330).
  The buffed rank is read as `CBaseQualities::InqInt(0x1E)` reads it with `raw` 0 (11.6096 0x00590C20): when the portal's enchantable quality filter keeps the int (`QualityFilter::QueryInt`;
  the shipped filter 0x0E010001 keeps AllegianceRank), the player's multiplicative and then additive int enchantments keyed 30 apply in a float, and the result is 0 at or below 0.5, else rounded half
  up (`CEnchantmentRegistry::EnchantInt` 0x00595710; `PlayerQualities.TryGetEnchantedInt`, `EnchantmentRules.EnchantInt`).
- `UpdateMonarchData` (0x00491E20): with a monarch that is not the player, the field shows, labelled Patron/Monarch with the pass-up sub-field when the player's patron is the monarch, else Monarch with the
  sub-field hidden; the name is the full name (`AllegianceData::GetFullName` 0x005B7A40: the title of `AllegianceSystem::GetTitle` 0x005B9F10, a space, the name); the followers are total members - 1 (the
  profile word at offset 272, `_total_members`, read from `AllegianceProfile::operator=` and `Pack`); the field Normal when the monarch is logged in, else Ghosted. Otherwise hidden.
- `UpdatePatronData` (0x00491AA0): with a patron that is not the monarch, the field shows with the full name and the pass-up, Normal or Ghosted by its login. Otherwise hidden.
- The player's pass-up value is the player's own record's `_cp_tithed` (ACE `AllegianceXPGenerated`): an inference, as the decompile lost the argument; the vassal rows pass `_cp_tithed` explicitly.
- `UpdateVassalsData` (0x00492620): the list flushed, one row per vassal with its guid in the row's InstanceID attribute 0x10000001, the full name, its `_cp_tithed` and the offline mark shown when it is not
  logged in. The vassals are listed in the reverse of the wire's order, as `AllegianceHierarchy::Add` (0x005B7F80) puts each node at the head of its patron's list. A row template missing a child stops the
  list (retail would retry the same vassal without end: a glitch on a broken layout only).
- The buttons: Swear Normal when the player has no patron and the selection is someone else, a player and not in the profile (`UpdateSwearButton` 0x00490BC0; "a player" reads the object's virtual slot 4
  as `ACCWeenieObject::IsPlayer`, an inference); Break Normal with a patron (`UpdateBreakButton` 0x00490CB0); Kick Normal with a selected vassal. A ghosted button takes no click.

**Clicks** (`ListenToElementMessage` 0x00493310): Swear opens a type-1 dialog with PLAYER = the selected object's name (`MakeSwearConfirmationDialog` 0x00492A90) and on Yes sends GameAction 0x001D
SwearAllegiance; Break, with PLAYER = the patron's name (0x00492ED0), sends 0x001E BreakAllegiance with the patron; Kick, with the vassal's name (0x004930F0), sends 0x001E with the vassal it opened with (an
update that flushes the list while the dialog is open does not change it). Each is refused while its dialog is open. A row selection sets the selected vassal; key action 0x27 (Escape) clears it
(`ListenToGlobalMessage` 0x00490B90). The box applies at once (`UIOption_Checkbox::ListenToElementMessage` 0x00486D60 and `Apply` 0x00487020: no options page owns it) and follows the option when it
changes elsewhere.

**Someone swears to the player.** ACE asks the patron with a type-1 question whose text is the would-be vassal's bare name (`Player_Allegiance.cs` 89-94, 30 s). Retail routes type 1 to this window
(`ClientUISystem::Handle_Character__ConfirmationRequest` 0x00564E40, `RecvNotice_SwearAllegianceRequest` 0x004933F0), so the tab claims it (`ServerConfirmation.ClaimType(1, ...)`, a hook shared with the
fellowship tab's type 4) and shows `_AcceptSwearConfirmation` with PLAYER = the server's text (`MakeAcceptSwearConfirmationDialog` 0x00492C70); Yes or No sends 0x0275 once. A 0x0276 for type 1 closes it
(`RecvNotice_AbortConfirmationRequest` 0x00491060).

**Notices.** A 0x027A login notice for a member of the player's profile writes the chat line "(name) is logged in." or "(name) has logged out." (`RecvNotice_AllegianceLogin` 0x00492500); ACE sends it to
every online member of the whole allegiance, so a notice about a co-vassal writes nothing, as in retail. With G2 fixed, the notice marks only that member: its block, or its vassal row's offline mark
in place; the list, its scroll, the selection and Kick stay as they are. A 0x027C (the `@allegiance info` answer; its send is the chat commands', section 21.2) writes retail's
lines (`Handle_Allegiance__AllegianceInfoResponseEvent` 0x0056AF70): the asterisk note, the target, its patron and its vassals, " *" after each one logged in. 0x01C8 has no handler in retail
(`UIQueueManager::ProcessNetBlobData` 0x0055BCD0) and is logged once a session; 0x0003, which ACE never sends, re-runs the update while waiting. The session decodes all five with retail's version gates
(`AllegianceHierarchy::UnPack` 0x005B8660: the older versions' fields and the skipped word of versions 1 to 5) and refuses a short or over-long message where retail keeps a partial profile; the two differ
only on bytes ACE never writes.

**Glitches** (`--retail-allegiance-tab`, `UiRetailGlitches.AllegianceTab`, part of `--retail-ui-glitches`):
- G1: retail starts the buffed rank at 0, so a member whose AllegianceRank property is absent reads a negative buff; Lifestone treats an absent property as not buffed.
- G2: the login notice writes only its chat line, so the online marks stay as the last 0x0020 drew them (ACE sends a new 0x0020 only when the tree changes); Lifestone marks the member from the notice.
- G3: retail's close of the accept dialog for a question the server closed runs the dialog's callback with the context still held, so a No goes out (inferred from the code's shape; ACE's own comment in
  `ConfirmationManager.EnqueueAbort` says the abort triggers a response from the client, and ACE ignores it). Lifestone sends nothing. Under the flag the tab answers No through the Action API, which
  refuses a reply to a type-1 question the server closed, so the No is made and logged but no 0x0275 reaches the wire.
- Kept as retail: the reversed vassal order; Break offered only to a member with a patron (a monarch breaks with a vassal through Kick); the monarch not counted in its own followers.

**The talk focus.** The talk-focus enables (`gmCCommunicationSystem::SetTalkFocusEnabled` 0x00589EB0: Patron 4 when the patron is online, Monarch 5 when a monarch other than the player is online,
Vassals 6 when a vassal is online) are computed and raised as `GameAllegianceTab.TalkFocusEnabled`; the seam (`GamePanels.S07.cs`) gives them to the main chat's `ChatTalkFocus.SetEnabled` and
refreshes its rows (section 21.2), with the tab's enables at its build. A shell with no main chat logs `TODO(allegiance-talk-focus)` once. **Not built.** Koji, the monarchy's buff bot, answers no confirmation, so a swear to it times out at the server (30 s). No automation swears, breaks or answers a type-1 question.

**The stand-in** (`StandInWorld.Allegiance.cs`, re-expressing ACE@95ef426d, AGPL-3.0, docs/third-party/effects.md) answers an update request from a scripted allegiance (`StandInVisit.Allegiance`,
`StandInServer.SetAllegiance`; names are placeholders) in ACE's record order (the monarch, the patron under the monarch even with levels between, the player, its vassals) or ACE's no-allegiance form; a
swear to a stand-in player (an object with description bit 0x8) is accepted at once (a placeholder: the stand-in has no second client to ask, `TODO(standin-allegiance-patron-confirm)`, logged once at Warning) with ACE's line,
the Monarch instance id and the rank (`AllegianceNode.CalculateRank`); a break or kick with ACE's line; `AskSwearRequest` asks the type-1 question and a Yes adds the vassal; `SendAllegianceLogin` sends a
0x027A; `AnswerAllegianceInfo` answers the chat command's 0x027B (`StandInWorld.CommandAction`) by ACE's rules (0x0414 out of an allegiance, 0x0535 below Seneschal, "not found", "not found in this allegiance", else 0x027C built from the target's own node in ACE's record order: the monarch, the target's patron under the monarch when it is not the monarch, the target, its vassals, and the target's
followers). The members between the monarch and the patron are counted, not carried (`TODO(standin-allegiance-between)`), and a player record missing its level, heritage or gender logs
`TODO(standin-allegiance-player-...)`.

**Checks.** `AllegianceCodecTests` (against ACE's writers written from ACE's source), `ReducerAllegianceTests`, `StandInAllegianceTests`, `AllegianceRulesTests`, `GameAllegianceTabTests` and
`AllegianceTabLayoutTests` (over the real layout and strings), `ServerConfirmationTests` (`ClaimType`), and the play checks in `PlayChecks.PanelS07.cs`: the tab opens and asks, the empty state, a
scripted tree, kick, a swear request in the tab's dialog, swear, break, the box and a login notice (placeholder names: the stand-in's).

#### 23.18.2 The social page: the fellowship tab

`GameFellowshipTab` (`RetailUi/Panels/`, retail-gap S08) drives the tab page 0x10000292 (layout 0x21000030, class 0x1000002D registered as a `UiField`: `gmFellowshipUI`'s constructor 11.6096 0x0048E610) over
the session's one fellowship, `GameState.Fellowship` (`FellowshipState`; `GameStateReducer.Fellowship.cs`). Pure rules are in `FellowshipRules`.

- **The session's fellowship** (`ClientFellowshipSystem`): GameEvent 0x02BE FullUpdate replaces it (`Handle_Fellowship__FullUpdate` 0x0056A160; a new leader of the same fellowship also raises the leader
  change), 0x02C0 UpdateFellow adds or replaces one fellow (`Handle_Fellowship__UpdateFellow` 0x00569E60, `Fellowship::UpdateFellow` 0x005BA870; with no fellowship it is ignored and logged once: retail
  dereferences none, ACE never sends it then), 0x02BF Disband (11.4186 `Handle_Fellowship__Disband` 0x00569E70), 0x00A3 Quit and 0x00A4 Dismiss (0x0056AC30, 0x0056ACB0; the player's own id deletes the
  fellowship; an id that is no member changes nothing, `RemoveFellow` 0x005BA7C0, and the notice still goes out) and the world exit (`OnEndCharacterSession` 0x00569E40, silently).
- **Two member orders.** Both walk the buckets in turn (the guid modulo the table size the message carries, ACE 16). `add` (0x0056A530) puts a new key at its chain's head and every table copy
  (`operator=` 0x0056A9C0) re-adds each chain from its head, so each copy reverses each bucket: the unpack reverses the wire order, the system's copy reverses it back (`SystemOrder`: wire order inside a
  bucket, a fellow added later at its bucket's head), and the tab's copy (`gmFellowshipUI::Update` 0x0048F720) reverses it again (`Members`: the rows and `GetNonLeaderFellowID` 0x005BA340). The next and
  previous fellow keys walk the system's order (`SelectNextFellow` 0x0056A290, `SelectPreviousFellow` 0x0056A360; `KeyboardSelectionRules.NextFellow` and `PreviousFellow` over the members
  `GamePanels.S08.cs` gives `GameWorldKeys.FellowMembers`). `IsFull` is 9 or more
  (`Fellowship::IsFull` 0x005BA1B0; ACE `MaxFellows` 9). 0x01C9 and 0x01CA are decoded and logged once: retail does nothing visible with them.
- **Even split.** A FullUpdate's flag is kept as sent. An added, changed or removed fellow recalculates it (`Fellowship::RecalculateEvenXPSplitting` 0x005BA420, from `AddFellow` 0x005BA5C0,
  `UpdateFellow` and `RemoveFellow`): with shared experience it is even unless the lowest level is under 50 and either the highest is above the leader's plus 5 or the lowest plus 5 is below the leader's
  (32-bit unsigned, a missing leader reading 0xFFFFFFFF, `GetLeadersLevel` 0x005BA2F0). ACE sends no FullUpdate after a non-leader's quit or a level-up (`Fellowship.QuitFellowship`, `OnFellowLevelUp`),
  so this is what keeps the share right: a leader at 40 with fellows at 41 and 30 goes even when the 30 quits.
- **Built** (`PostInit` 0x00490020): the four option boxes 0x10000270-0x10000273 (IgnoreFellowshipRequests, FellowshipAutoAcceptRequests, FellowshipShareXP, FellowshipShareLoot) take their option,
  their label `ID_PlayerOption_<Name>` and tooltip `_Help` (table 0x10000003); the tab claims the type-4 questions from `ServerConfirmation` and wraps the radar's and the selection indicator's relations
  with `FellowshipRelations` (data only: `IsFellow`, `IsFellowshipLeader`; the allegiance question passes to the wrapped relations).
- **The not-in frame** 0x1000026B: Create 0x10000274 is ghosted while the name entry 0x1000026F is empty; Create formats the entry as a character name (`ACCharGenData::FormatName` 0x005BE6A0,
  `CharGenNames.Format`), writes it back and sends GA 0x00A2 with the player's ShareXP option (`CreateFellowship` 0x0048FA10), even when the name formats to nothing (glitch f).
- **The in frame** 0x10000275 (`Update` 0x0048F720): the name 0x10000276 and one row of template 0 per member in member order (instance id 0x1000000D the guid; the name `ID_Fellowship_FellowName`
  {NAME}; the stats `ID_Fellowship_FellowStats` {LEVEL, EXPERIENCE}, `UpdateFellowStats` 0x0048EE00; three meters and `ID_Fellowship_Fellow<Health|Stamina|Mana>Status` {CUR, MAX},
  `UpdateFellowVitals` 0x0048F040, a maximum of 0 guarded to an empty meter). The EXPERIENCE share is 0 without shared experience; the even share (`GetEvenSplitXPPctg` 0x005BACE0, 1 to 10 members);
  else the fellow's level step (`GetExperienceProportion` 0x005BACC0, the XpTable's) over the members' sum as a whole percent (glitches d and e). Retail's even share for nine is 31 and ACE grants 30%;
  that is a finding, not a fix (the tab shows the client's number).
- **Selection and buttons** (`UpdateFellowSelection` 0x0048F3D0 on a change of the world selection; `UpdateButtons` 0x0048E9A0): the leader gets Quit, Open and Disband, Recruit for a selected player
  who is not a fellow while the fellowship is not full, and Leader and Dismiss for a remembered fellow other than herself; a non-leader gets Quit and, in an open fellowship, Recruit by the same rule. A row
  click selects the fellow in the world (and runs an active target mode on it). The Open button reads `ID_Fellowship_CloseFellowshipButtonText` while open, else `..._Open...`.
- **Clicks**: Leader (`AssignLeadershipToFellow` 0x0048F4C0: "That person is not in the fellowship." for a non-fellow, `ID_Fellowship_Error_SelfAlreadyLeader` for herself, else GA 0x0290); Quit (a
  leader first hands the leadership to the first non-leader, then GA 0x00A3 {0}); Open (GA 0x0291); Recruit (`RecruitFellow` 0x0048E810: `..._CantRecruitSelf`, `..._PlayerAlreadyInFellowship`, else
  GA 0x00A5; nothing for no player selected); Dismiss (`DismissFellow` 0x0048E750: `..._DismisseeNotInFellowship`, `..._CantDismissSelf`, else GA 0x00A4); Disband (GA 0x00A3 {1}). The errors go to the
  spew box (type 0x1A). A change of whether the tab shows sends GA 0x00A6 {shown} (`OnVisibilityChanged` 0x0048E740 overrides `UIElement::OnVisibilityChanged`): a tab switch, and the page opening on
  the tab or closing while it shows. The controller hears every visibility message under the page (the page hides and re-shows itself on a tab switch, so whether the tab shows settles only with the
  page's own message) and sends only a change, so ACE's `FellowshipPanelOpen` follows and its vitals updates stop while the page is closed.
- **The option boxes** apply at once, as `UIOption_Checkbox` (0x00486D60) does outside the options page: each is an auto-save option (`CPlayerModule::IsAutoSaveOption` 0x0059B600), so it goes to the
  server alone as GA 0x0005 SetSingleCharacterOption {PlayerOption, value} (`GameOptions.TrySet`, section 21.8); turning Ignore on turns AutoAccept off first and the reverse, the nested change sent first
  (`CPlayerModule::OnChanged` 0x0059B8F0). PlayerOption numbers are ACE's `CharacterOption` (0x02, 0x12, 0x0F, 0x11).
- **The chat lines** (the client's own literals, each as type 0): "You have created the Fellowship of <name>." or "You have been recruited into the <name> fellowship, an open|a closed fellowship led by
  <leader>." for a new fellowship; "You have disbanded your Fellowship." or "<leader> has disbanded your Fellowship."; "<leader> has dismissed you from the Fellowship.", "You dismiss <name> from your
  Fellowship.", "<name> has been dismissed from the Fellowship."; "You are no longer a member of the <name> Fellowship.", "<name> has left your Fellowship."; "<name> is now a member of your Fellowship.".
- **The invitation** (`RecvNotice_FellowshipRequest` 0x00490B60, `MakeFellowRequestDialog` 0x00490900): a confirmation dialog, not modal, with `ID_Fellowship_FellowshipRequest` {PLAYER = the server's
  text, ACE's inviter name}; a second one while one is open is dropped; its close answers GA 0x0275 {4, context, yes} (`RecvNotice_CloseDialog` 0x0048F5A0), and a close by any path but Yes is a No
  (the answer property 0x92 reads false unless Yes set it); a 0x0276 closes it with no answer
  (`RecvNotice_AbortConfirmationRequest` 0x0048E710; ACE has already answered No itself at its 30 s timeout: `TODO(m5-6-abort-no-unverified)` as in `ServerConfirmation`).
- **Glitches** (`--retail-fellowship-tab`, `UiRetailGlitches.FellowshipTab`, in `--retail-ui-glitches`): a. a world selection of a fellow selects its row without refreshing the buttons, after every
  `Update` too (default: the buttons follow every selection); b. a non-leader of an open fellowship with no player selected keeps Recruit's state (default: ghosted); c. Open/Close flips the shown word
  before the server answers, so a locked fellowship's refusal shows the wrong word until the tab's next `Update` copies the system's fellowship back in (default: the server's word); d. the share sums
  32 bits (default 64); e. the share is a float: the even share multiplies the float constant by 100.0 on the x87 stack and truncates (11.6096 0x0048EFAD: no store to a float between the multiply and
  the conversion; `ClientMain::ConfigureFPU` 0x00401120 sets 53-bit precision, and `RenderDeviceD3D::Startup` 0x005A3910 keeps it: its `or ebx, 106h` at 0x005A3A17 puts D3DCREATE_FPU_PRESERVE 0x2 in
  the CreateDevice flags), so six fellows show 44 and eight 34, and a proportional share held in a float truncates the same way, an exact 7/20 showing 34 (default: the decimal table, 45 and 35, what ACE
  grants, and floor(step * 100 / sum) in whole numbers); f. Create sends a name that formats to nothing, and ACE's `Player.FellowshipCreate` makes a fellowship with no name (default: nothing is sent,
  and the log says so). Not reproduced, no flag: the 34-character entry's one-byte overrun, the null dereferences, the ghost friend rows.
- **The talk focus**: `gmCCommunicationSystem::SetTalkFocusEnabled(3, ...)` (0x00589EB0) is on after every FullUpdate and every UpdateFellow, off on the disband and the player's own quit or
  dismissal. The tab raises it as `GameFellowshipTab.TalkFocusEnabled` (`TalkFocusNow` holds the last), and the seam `GamePanels.S08.cs` gives it to the main chat's Fellows row
  (`GameChat.FocusRules.SetEnabled(TalkFocus.Fellows, ...)`, `RefreshFocusRows`); a shell with no main chat logs `TODO(fellowship-talk-focus)` once.
- **What retail does nothing with.** The tab registers for global messages 1 (an unclaimed key action) and 3 (the frame), 3 only while not in a fellowship, but `gmFellowshipUI` has no
  `ListenToGlobalMessage`: its listener slot holds an inherited empty function (11.6096 0x004F64C0, a bare return), so Lifestone registers neither. ACE's FullUpdate ends with a lock table that
  `Fellowship::UnPack` (0x005BA630) never reads, as it stops after the departed table; Lifestone counts it for the log and shows it nowhere, as retail.
- **Not built**: `TODO(fellowship-xp-table)` (no XpTable: a proportional share shows 0).
- **The verbs** (Action API, `SocialTrackers.cs`): each is confirmed by the event that answers it, read after the send: Create by a new fellowship the player leads, Quit by the disband or the player's
  own quit or dismissal, Dismiss by that fellow's dismissal (a stranger is refused), a new leader by the leader change to that guid, the openness by a FullUpdate showing it; Recruit and the update
  request are only sent. A refusal that ACE gives as a chat line or a WeenieError times out.
- **Stand-in** (`StandInWorld.Social.cs`, ACE's behaviour for one player; a placeholder world): Create, Quit and Disband, Dismiss, the update request, a new leader (0x050E to the old leader, then 0x050D
  and the FullUpdate) and the openness answer as ACE does;
  Recruit finds no one (ACE finds online players only); `StandInServer.AskFellowshipInvite(inviter)` asks a type-4 question whose Yes makes a two-member fellowship led by a placeholder fellow outside the
  world (guid 0x50000F01, mirroring the player's level and vitals), closed, sharing experience evenly (ACE's `CalculateXPSharing` for a level difference of 0), so both rows show 75.
- **Checks** (`PlayChecks.PanelS08.cs`, the lead runs them): the create form and the update request; Create lists the player with vitals (extra frame `12b-fellowship-members`, placeholder: the stand-in's
  fellowship); Open and Close through the server; Disband; the invitation's own dialog, Yes at 75 and Quit. Tests: `FellowshipRulesTests`, `FellowshipReducerTests`, `GameFellowshipTabTests` (real layout).

#### 23.18.3 The social page: the friends tab

`GameFriendsTab` (retail-gap S08) drives the tab page 0x10000513 (layout 0x2100005D, class 0x10000045 as a `UiField`: `gmFriendsUI`'s constructor 11.6096 0x0048E380) over `GameState.Friends`
(`FriendsState`, from GameEvent 0x0021 FriendsListUpdate; until the world entry's full list it is unknown). Pure rules are in `FriendsRules`.

- **The list** (`RecvNotice_UpdateFriendsList` 0x0048E550; ACE's `FriendsUpdateTypeFlag` agrees): type 0 replaces it (`RefreshFriendsDisplay` 0x0048DF20), 1 puts the first friend at the list's head
  (`ServerSays_AddFriend` 0x0048E1D0), 2 and 3 remove it (`ServerSays_RemoveFriend` 0x0048E290), 4 changes its status (`ServerSays_UpdateFriend` 0x0048DFB0); another type logs
  `TODO(friends-update-type)` once. The list keeps retail's order (wire order, adds at the head), which `/friends remove` walks; the rows are sorted (`FindSortedInsertPosition` 0x0048D650: online
  first, each group in ordinal name order, an equal name after the existing one). A row (template 0, `AddFriendDisplay` 0x0048D760) carries the friend's id (0x10000085) and its name text 0x1000051A in
  the state 0x10000054 (online: white, the green "Online" status) or 0x10000055 (offline: grey, "Offline"); the state reaches the status text through the state's pass-to-children.
- **Buttons** (`UpdateButtons` 0x0048D580): Remove with a selected row; Send Tell only for an online one; Add under 50 friends. Until the first list arrives they keep their layout states (all ghosted;
  `PostInit` 0x0048D3D0 calls no `UpdateButtons`). Typing in the entry 0x1000051B enables Add for a name (nothing at 50).
- **Clicks**: Add (`ListenToElementMessage` 0x0048D800 to `Request_AddFriend` 0x0048D520: under 50 GA 0x0018 with the entry exactly as it is, ACE trims it; at 50 WeenieError 0x561; then the entry is
  cleared and Add ghosted); Remove (GA 0x0017; the Action API refuses an id not on a known list, and confirms on that friend's removal, an add on an added friend of that name);
  Send Tell (`CM_UI::SendNotice_StartTell` 0x0047A5B0 to `ChatInterface::StartTell` 0x004F4E50: the main chat's entry becomes "@tell <name>, " with the focus and the caret at its end;
  `GameChat.StartTell`, a minimal hook S06 refines). The Appear Offline box 0x1000052C (word 2, bit 0x1000, `PlayerModule::SetAppearOffline` 0x005D4790; its layout label kept, as there is no
  `ID_PlayerOption_AppearOffline`) sends GA 0x0005 {0x27, value}: ACE tells the friends only through that message.
- **`/friends`** (the tab is `IFriendsChatCommands`: the chat commands parse the words, section 21.2, and post `Add`, `Remove`, `RemoveAll` and `Display(onlineOnly)`): `/friends` and `/friends online` list "Your friends:" and the rows' "  <name> (Online)" or "  <name>",
  "Your friends list is empty!" with none and "  You have no friends that are online." when nothing was listed (`RecvNotice_ChatCommand_DisplayFriends` 0x0048DA40); `/friends add <name>` is
  `Request_AddFriend` (the entry untouched); `/friends remove <name>` takes the first listed friend whose name, a leading '+' trimmed, matches ignoring case (none: WeenieError 0x563); `/friends remove
  -all` sends GA 0x0025, clears the list locally (ACE answers nothing; local notice 14, `FriendsCleared`) and writes "Your friends list has been cleared.".
- **Glitches** (`--retail-friends-tab`, `UiRetailGlitches.FriendsTab`): a. a status change of the selected friend deletes its row and reselects nothing, so Remove and Send Tell ghost (default: its new
  row is selected; another selected row survives in both modes); b. Add is enabled with an empty entry after a list change or a selection, and its click sends the empty name, which ACE answers with
  "That character does not exist" (default: it needs a name).
- **Stand-in**: an AddFriend for the player's own name, a name its one registry does not find (the squelch tab's, section 23.17: the player, the list's characters, `KnownName` and the fellow once it has invited), or a listed friend
  gets ACE's chat line, which ends the add as a ServerError (`AddFriendTracker`); another character is kept (on the responder, across visits) and listed offline, but the fellow online, as ACE reads the bit from `PlayerManager`; RemoveFriend and RemoveAllFriends as ACE; the next visit sends the kept list after the description (ACE's `SendSelf`; with no friends the stand-in sends nothing, so the
  earlier checks' events stand). Checks: add and remove one of the stand-in's characters; Appear Offline's single send and the stored bit. Tests: `FellowshipRulesTests`, `FellowshipReducerTests`,
  `GameFriendsTabTests` (real layout).

### 23.19 The books page

`gmBookUI` (class 0x10000019; the page element 0x10000182 of panel 2, layout 0x21000019 from source layout 0x2100006E; 11.6096 0x004BB6E0 to 0x004BCB30) is `GameBookPage` (`GamePanels.S12.cs`), with every
decision in `BookModel` and its text in `BookRules`. Read in the 11.4186 decompile (the class's functions, `PageDataList` and `PageData`, the five `CM_Writing` senders and four notices,
`UIQueueManager::ProcessNetBlobData` cases 0xB4-0xB8, `UIElement_Menu::Flush` and `ReplaceTextItem`, the object range checks), checked against the 11.6096 symbol table (every gmBookUI entry sits 0xC90
above its 11.4186 address; `OpenBook` and `BookPageDataResponseEvent` are absent from the table and are cited at 0x004BC930 and 0x004BC100 by that offset), and in the user's own exe: its seven sentences
("Page %d" 0x007B4450, "(blank)" 0x007B4460, "- %hs" 0x007B4470, "- %hs <%hs>" 0x007B447C, "The %s is already open to a blank page" 0x007B4498, "You cannot change this page" 0x007B44E8, "Only %hs can
change this page" 0x007B4520). The server side is ACE's `Book.cs` and `Player_Book.cs`; no book text of the world database is quoted anywhere (the stand-in's pages are Lifestone's own placeholders).

**The page** (`PostInit` 0x004BB9F0): the title 0x1000010F (one line, centred), the page text 0x10000111 (multi-line, at most 999 characters: the layout's 0x1E, below ACE's 1,000 or 2,000; editable in the
layout), Prev 0x10000114 and Next 0x10000115 (Normal or Ghosted), the page menu 0x10000470 (a class 6 menu: its rows are text items whose own text is the author and whose child 0x10000479 reads "Page N";
its closed face's label 0x1000047B reads "Page N" too), and the close button 0x1000010E, whose input action is the page's own toggle 0x10000004, so the host closes it. The page is an overlay
(0x10000049): the page below it comes back when it closes.

**The wire.** In: 0x00B4 BookDataResponse (u32 book, i32 maxNumPages, the `PageDataList`: i32 maxNumPages, i32 maxNumCharsPerPage, i32 count and the pages; String16L inscription, u32 scribe, String16L scribe
name), 0x00B6 BookAddPageResponse and 0x00B7 BookDeletePageResponse ({u32 book, i32 page, u32 success}), 0x00B8 BookPageDataResponse ({u32 book, i32 page, a page}); a page is u32 author, two String16L
(name, account), a word (0xFFFF0002, then u32 textIncluded and u32 ignoreAuthor; any word whose high half is not 0xFFFF is itself textIncluded), and the text when included (`PageData::UnPack` 0x005D3460).
0x00B5 BookModifyPageResponse has no case in retail and is dropped. Out: 0x00AA BookData, 0x00AB BookModifyPage (book, page, String16L text), 0x00AC BookAddPage, 0x00AD BookDeletePage, 0x00AE BookPageData
(`BookCodecs`; `IActionApi.ReadBook`, `ReadBookPage`, `AddBookPage`, `ModifyBookPage`, `DeleteBookPage`: lane Immediate, a 5 s answer time that is a Lifestone policy, each confirmed by its own answer's book
and page in `GameState.Books`). Two refusals of the reader are Lifestone's (ACE never writes either): a version word 0xFFFF in its high half but not 2 in its low half (`TODO(book-page-version)`; retail reads
no flags and then the text) and a negative page count (retail reads it as no pages). A book is opened by an ordinary Use: ACE's `Book.ActOnUse` sends the 0x00B4 before the UseDone.

**Opening** (`OpenBook`): the page shows; a book already open is closed first (its current page saved), and the same book reopened keeps its page; the pages are copied, the menu built, the page turned to
(the kept page clamped to the last, or 0 for a book with none, which asks the server to add one). The title is the inscription when the scribe id is not 0, else the book's NAME_APPROPRIATE name
(`ACCWeenieObject::GetObjectName` 0x0058F510, `RetailObjectName`, section 23.5: the plural for a stack over 1, the material in front; the world's books
carry no material). ACE sets the scribe only through an inscription (`HandleActionSetInscription`), and no world book has one, so a world book's title is its name. The scribe's name is stored and shown nowhere,
as retail. A book in the object table (`ClientObjMaintSystem::GetWeenieObject` 0x005583F0) that the player does not own (`IsOwnedByPlayer`: worn, in the pack or a pack it holds) gets a range check: once a second it closes when it is beyond its use radius in 3D with both radii counted
(`ObjectsInRange` 0x0058CFD0), or gone from the object table (`OnObjectRangeExit` 0x004BB6E0); the radii are unread, so the vendor model's margin stands in (`TODO(m4-vendor-close-rule)`); a book with no
position of its own is measured where retail's physics object is: a held one at its holder (`CPhysicsObj::UpdateChild` 0x00513850 moves a child with its parent; the holding offset is left out), any other at landblock 0x0000's corner, since `CPhysicsObj::leave_world` (0x005160A0) zeroes the cell id and `LandDefs::get_block_offset` (0x0043E7D0) measures cell 0 from landblock 0x0000 (so such a book closes anywhere but there; the local origin the object kept is not tracked, and the corner stands in for it: a placeholder, `TODO(book-range-cell0-origin)`, logged once); the player before its first position waits. A book owned when it opened, or not in the object table then, has no check, as retail; the missing object's title is "" (`TODO(book-no-object)`, logged once).

**The menu** (`UpdateMenu` 0x004BBC10, `AddPageInfo` 0x004BBB20 through `UIElement_Menu::ReplaceTextItem` 0x0046D420): one row per page, "" for a page with no author name, "- NAME", or "- NAME <ACCOUNT>" for a
PSR (the player's bools 0x61, 0x2C or 0x2D: `PlayerIsPSR` 0x00593E30, `PlayerIsPSRLead` 0x00593DE0); then "(blank)" up to the window's maxNumPages. Choosing a row turns to it; the closed face's label is set
after the turn from the selection read again, so a refused choice shows the current page's number; Prev, Next and the open set it through the MenuSelection their own select raises.

**Turning a page** (`SetCurPage` 0x004BC200, `CloseCurPage` 0x004BBFD0): nothing without a book, while a request is out, out of range or to the page shown. Paging forward from the player's own blank last page
is refused with "The <book> is already open to a blank page". Otherwise the page left is closed: the player's own blank page (only spaces, line feeds or NULs: `PageTextBlank` 0x004BBF10) is deleted
(0x00AD, the menu rebuilt, a later target shifting down), and any page the player may write is saved (0x00AB, even unchanged: ACE ignores an equal text), its text first narrowed as `PStringBase<unsigned short>::to_spstring` (0x00408FD0) narrows it:
a character the code page lacks becomes its best fit or "?" in both the window's copy and the request (retail uses the system's ANSI code page, Lifestone the wire's Windows-1252). A write or delete that
is not confirmed is logged; retail drops the answers and keeps the window's copy. Lifestone's fix asks for the open book again (0x00AA) after a write the server refused, so its pages show as the server holds them (`BookModel.AskBookAgain`; `--retail-book-unconfirmed` restores retail's). It asks once the request out has ended, and once until a write of the book is confirmed, since the reopen saves its current page. It does not ask after a write that went unanswered: ACE answers a modify (always true) and a delete (with its success) whenever `FindObject(MyInventory | LastUsedHook)` finds the book (`Player_Book.cs`), and `ReadBook` runs the same search, so that request would go unanswered too. The ask again is Lifestone's own request, so it is dropped at its time even under `--retail-book-wait`. Then a page held is shown (`DisplayPageData`
0x004BBE70: editable when its author is the player or it ignores its author); a page without its text is cleared and asked for (0x00AE); a new page is cleared and asked for (0x00AC); either way the request
is out until its answer. The add answer (`BookAddPageResponseEvent` 0x004BC4B0) inserts the player's page (its row "- NAME", even for a PSR) when it is for the current page; a failure or another page asks for
the whole book again (0x00AA), and the request stays out until that book arrives. The page answer fills its page. The delete and modify answers change nothing.

**A click on a page that cannot be written** (`ListenToElementMessage` 0x004BC6A0, message 0x19): a page that ignores its author becomes editable; else "Only NAME can change this page", or "You cannot change
this page" for an empty or " " author name, in the spew box (text type 0x1A).

**Closing** (`OnVisibilityChanged` 0x004BC8F0, `CloseBook` 0x004BC190): by the close button, the toggle, another page, or the range check: the current page is saved or deleted as on a turn, and the book is
forgotten.

**Fixes** (each restored by its flag; all part of `--retail-ui-glitches`):

| Flag | Retail | Lifestone |
|---|---|---|
| `--retail-book-stale-page` (`UiRetailGlitches.BookStalePage`) | the close leaves the title, page, menu, label and the text's editable state, so the toggle shows the last book frozen (still editable when its last page was the player's; nothing typed is sent); before any book the layout's editable page | the close clears them (the menu's face too: `UIElement_ListBox::Flush` 0x0046E460 drops the selection without `NewSelection` 0x0046D140, so Lifestone selects nothing after it) and the page is read-only, also before any book |
| `--retail-book-blank-jump` (`BookBlankJump`) | a "(blank)" row past the first new page is refused with the blank-page sentence whatever page is open | it goes to the first new page under the turn's own rules |
| `--retail-book-wait` (`BookUnansweredWait`) | a request the server never answers (ACE answers nothing for a book outside the pack and the last-used hook, an add to a full book, or a page that does not exist) leaves the book waiting until it closes | the request is dropped when its action times out (logged once): Prev and Next work again; the page left unshown (cleared while it waited) is neither saved nor deleted when it is left, and a page without its text is asked for again when turned to |
| `--retail-book-unconfirmed` (`UiServices.RetailBookUnconfirmed`, no bit) | a page write or delete the server refused keeps the window's copy, so the page shows as written though the server never changed it | the open book is asked for again (0x00AA) and the reopen shows the server's pages |

Not glitches, kept: the modify on every turn, the inscription as a scribed book's title, the 999-character cap, the blank page's delete on leaving, the delete and modify answers ignored.

**The stand-in** (`StandInWorld.Books.cs`): ACE's rules on its own Book (weenie 364: 50 pages of 1,000 characters) and Parchment (365: one page), the counts from read-only SELECTs of the world database: a
Use answers 0x00B4 (every page with its text, the book's IgnoreAuthor on every page, the account hidden as ACE hides it) and then the UseDone; nothing is answered for a book outside the pack or an add to a full
book; a write is answered true always and re-authors an accepted page to the writer; a delete succeeds for the author or an ignore-author page. Its books carry ACE's Book and Inscribable description bits and
their world-database Setup and icon, and an inscription written through the examine window makes the player the scribe. Its pages are Lifestone's own placeholder text (`TODO(s12-standin-books)`, logged once).

**Cross-slice.** The examine window's "%d of %d pages full." line (`ItemExamineUI::Appraisal_ShowCapacity` 0x004B2D20, from the appraisal's ints 0xAE and 0xAF) is the examine window's (S17), not built here.
Which key binds the page's toggle 0x10000004 by default is S04's ActionMap work.

**Checks.** `BookCodecTests` (the five events against ACE's writers, both page forms, the refusals, the five requests' bytes), `StandInBookTests` (the stand-in answers as ACE; two writes answered in one tick both confirmed), `BookRulesTests` (every
branch of the turn, the close, the two answers, the click, the menu texts, the title, the plural, the narrowing and the open clamp), `GameBookPageTests` (14, over the real layout through the shell and the stand-in: the layout pinned,
the never-opened page both ways, a blank book over the inventory with its added page and the inventory back on close, a page saved on Next with the label following and a blank page deleted on Prev, a
"(blank)" row two past the end both ways, another author's page read-only with its click line and no write on close, the book-level ignore-author, the inscribed title, an unanswered add both ways, an unanswered page request that leaves its page unwritten, the range
close by distance and by deletion, a pack book left open and a book with no object left unchecked), the widget test of `UiMenu.Flush` and `ReplaceTextItem`, the three flags' option tests, and the play checks of `PlayChecks.PanelS12.cs` (opens and
adds a page, saves on a turn, deletes a blank page, the menu to the first new page and back, the inscribed title, another author's page, the close button) with the extra review frame `book-page`
(`PanelFramesPlan.BookPageFrame`; placeholder content: the stand-in's book and line). Page 2 no longer answers NotInM3.

### 23.20 The salvage window

`gmSalvageUI` (class 0x10000011, element 0x1000005E of the environment floaty 0x100005FD, panel id 0x13, 600 by 110; base 0x10000073 of layout 0x2100000C) is `GameSalvagePanel`, registered in `GamePanels.S13.cs` (`gmSalvageUI::Register`, 11.6096
0x004CBF50) and attached in a staged unit of its own. It is read from the 11.4186 decompile; addresses are 11.6096. Its parts: the fixed text 0x10000077 (string 0x0A96DC87 of table 0x23000001, which retail never changes), the salvage
list 0x10000074 (an item list that grows, template 0x1000033A of layout 0x2100003D; property 0x10000014 makes it the salvage list, an alias list; 0x10000016 lets it start a drag; 0x10000017 keeps one empty slot at its end), its scroll
bar 0x10000075, the Salvage button 0x10000076 (string 0x0E7E5315, "Salvage"; ghosted, state 0x0D, while the list is empty) and the close button 0x10000078.

**Opening.** A use of a salvage tool (the Ust, wcid 20646, ItemType 0x20000000) sends nothing: `ItemHolder::DetermineUseResult` (0x00589290) answers 6 for a salvage tool the player holds whose use is not a wield, and
`CPlayerSystem::UsingItem` (0x00563D10) sends the UI notice `CM_Inventory::SendNotice_OpenSalvagePanel` (0x006AD4F0) and no GameAction (ACE agrees: `CraftTool.ActOnUse` does nothing). Lifestone's `IActionApi.Use` of such a tool is
`IActionApi.OpenSalvagePanel`: local, it publishes `SalvagePanelOpened` (recorded as Action API notice 17, so a replay opens it again). `RecvNotice_OpenSalvagePanel` (0x004CC090) then `OpenSalvagePanel` (11.4186 0x004CB380; 11.6096
inferred 0x004CBF70 from its neighbours, which moved by 0xBF0: `TODO(salvage-open-address)`) keeps the tool, empties the list (clearing the trade states it set), forgets the material, ghosts the button and shows the window over the
floaty's other windows. Opening again empties the list again.

**Adding** (`OnItemListDragOver` 0x004CC330, `HandleDropRelease` 0x004CC3C0, `AcceptDragObject` 0x004CC380, `DragItemAcceptable` 0x004CC240, `AddNewItem` 0x004CC020, `_AddContainedItems` 0x004CC0E0, `_AddItem` 0x004CBEC0). A drag that
began in the hotbar, a vendor list or the salvage list (retail's DropItemFlags bits 0xE, read here from the source list's properties 0x10000012, 0x10000013 and 0x10000014) is refused; retail gives it no accept state, and Lifestone's cell
highlight draws nothing for it either (`IUiDropTarget.ShowsAnswerFor`; retail's `OnItemListDragOver` sets no accept state for it or for a drag of no item). Otherwise the item must be the player's (in a pack, a side pack or worn; a
release of another is refused and says "You can only salvage items that you own!" on the spew box, `IUiDropTarget.Refused`), not listed, and either hold items (a side pack
with contents: "Adding contents of <name>", then each contained item in order, a pack inside again) or be suitable (`IsItemSuitable` 0x004CBC30, `SalvageRules.IsSuitable`): a valid material (`TinkeringSystem::IsValidMaterialType`
0x005CA650: 1, 2, 4-8, 0x0A-0x37, 0x39-0x40, 0x42-0x47, 0x49-0x4D), a Structure below 100, SalvageMultiple on (bit 0x80 of the second option word, `PlayerModule::SalvageMultiple` 0x005D4A50) or no material yet or the window's
material, and not retained (description bit 0x01000000). An empty side pack with a material is listed itself. The first item sets the material and ungrays the button.

**The trade state is a lock.** Each listed item's trade state becomes 1 (`ACCWeenieObject::SetTradeState` 0x0058CF70; Lifestone's `GameState.TradeStates`, written only through `IActionApi.SetTradeState`): every cell of the item shows
the trade mark (`UiItem.SetTradeState`, element 0x10000438, `UIElement_UIItem::UIItem_Update` 0x004E2E60; the window sweeps the marks whenever the store changes, shown or not, so the secure trade's states are drawn too), and the Action
API refuses what retail's `ItemHolder` refuses, with retail's line (`TradeLockText`) as the handle's detail and on the spew box (the event `ItemRefusalLine`, which the window writes as text type 0x1A, whatever path asked): a drop, a
give or a split to the ground of a listed item (`AttemptPlaceIn3D` 0x00589430, any state), a move, a split or a pick-up into a listed container, naming the container (`AttemptToPlaceInContainer_IsContainerLegal` 0x005887E0 tests the
destination; a listed item itself moves freely), a merge of either stack (`IsMergeAttemptLegal` 0x00587D60), a listed tool, stone or bag used on anything ("You cannot use the ... because you are trading it", `UseObject`
0x005898B0), a tool used on a listed target, naming the tool (`TargetCompatibleWithObject` 0x00588350; `UseWithTarget`, `UseManaStone`, `UseRecipe` and the item use's `UseOnTarget`), and a plain use. A use that wields or wears the item or opens the salvage window is not refused: `UseObject` skips the test
when `ItemHolder::DetermineUseResult` (0x00589290) answers 2 to 7 (`SalvageRules.HeldUseResult`: 3 a wield, 4 a wear, 6 the salvage tool; a WieldLeft wield is 8 and is refused). A wield is not refused. The secure trade window (S14)
shares the store, the guards and the marks.

**The use of the salvage tool** asks `ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest` (0x0058DE80) first: while an attack is in progress it is refused with "You cannot move or use an item while attacking", and while an inventory
request waits "You can only move or use one item at a time" (on the spew box as above). A use from the UI asks the UI's one rule over retail's flags (section 23.16), and `IActionApi.OpenSalvagePanel` with
`ActionSource.Ui` asks nothing more; any other caller is refused by the Action API's lanes (an attack in flight on the Attack lane, any caller's request on the Inventory lane). A use of the Ust from the UI goes through the item use (section 23.16): its 0.2 s repeat guard and ready test come first, then `CPlayerSystem::UsingItem`'s result 6 is
`GameItemUse.OpenSalvagePanel`, which `GamePanels.S13.cs` sets to `IActionApi.OpenSalvagePanel`. The Action API keeps no repeat guard of its own: the guard is `ItemHolder`'s, the UI's.

**Removing.** A double click on a listed cell removes it (`ListenToElementMessage` 0x004CC540, `RemoveItem` 0x004CBBC0); the list's own select and examine stay and no use is sent. A drag that begins from the list removes the item at
once (`RecvNotice_ItemListBeginDrag` 0x004CBE10), and the release does nothing anywhere: the alias list's drag carries DropItemFlags 8, which every drop target refuses (`UIElement_ItemList::InqDropIconInfo` 0x004E3380), so the window
owns the drag (`IUiDragSourceOwner`): released on the list it is not re-added, over the packs, the paperdoll or the world nothing is sent, and an Escape leaves it removed.

**The Salvage button** (`gmSalvageUI::Salvage` 0x004CC430) collects the ids from the last listed to the first, clears every trade state, sends GameAction 0x027D CreateTinkeringTool {tool, count, ids}
(`CM_Inventory::Event_CreateTinkeringTool` 0x006AC790; `IActionApi.Salvage`, lane Inventory, Confirmed on the first 0x02B4, ServerError on ACE's WeenieError 0x052A NotASalvageTool or 0x04BD YouDoNotOwnThatSalvageTool, timed out after
Lifestone's 5 s when ACE salvaged nothing; Confirmed too, 1 s after every sent item the player held has left the packs with no 0x02B4, since ACE sends none while Salvaging text is squelched; ServerError 0x04C3 when every item was
refused as in a trade), empties the list and ghosts the button. The window stays open. **The close button** hides it, and any hide closes the panel (`OnVisibilityChanged` 0x004CC060, `CloseSalvagePanel` 0x004CBFD0):
the tool is forgotten, the trade states clear, the list empties.

**The results.** GameEvent 0x02B4 SalvageOperationsResult {u32 skill, PackableList of the ids that were not salvageable, PackableList of {u32 material, f64 workmanship, u32 units}, i32 augmentation bonus}
(`SalvageOperationsResultData::UnPack` 0x005CA770, `SalvageResult::UnPack` 0x005CA850; ACE writes an empty id list and one event per skill) becomes `GameState.LastSalvage` and `SalvageResultsReceived`; the window writes retail's lines
to the chat as text type 0 whether it shows or not (`ClientUISystem::Handle_Inventory__Recv_SalvageOperationsResultData` 0x005663C0, `SalvageText`): the obtain line, with each material as its units, its name and its workmanship to two
places (an exact tie such as 8.125 follows .NET's "F2"; the tie rule of retail's "%.2lf" is not read: `TODO(salvage-ws-tie)`, logged once), joined by ", " and " and " (`GenerateMaterialsSalvagedString` 0x005660A0), the material's name from the dats (`MaterialTypeEnumMapper::MaterialTypeToString` 0x005CE450: the DualEnumIDMap of enum 1 in group 0x10000001, "_"
made a space, "Unknown" when it has none; `UiServices.MaterialName`, section 23.5), the skill's English name (`AppraisalSystem::SkillToString` 0x005B5AE0, the whole table), and the augmentation sentence when the bonus is not 0; the
not-suitable line for the ids the client knows (`GenerateNonSuitablesString` 0x00566220); "Salvaging Failed!" when both lists are empty. Retail ends each line with a newline; the chat window breaks before each line itself, so it is
dropped. Retail asks `gmCCommunicationSystem::IsSquelched(0, "", 0x19)` (0x0058A000) first and writes no line when the type is squelched; with no speaker only the global squelches (`/filter -Salvaging`, `SquelchState.IsSquelched`) can hold it.

**Fixes** (`--retail-salvage-list`, `UiRetailGlitches.SalvageList`, restores both; part of `--retail-ui-glitches`): retail keeps the first item's material until the list is empty. A list holds two materials only while SalvageMultiple
is on; when the option is turned off afterwards, removing the first leaves a list that refuses the material of what it still holds. Lifestone's material follows the first item still listed. And retail lists worn items and keeps an
item that left the packs listed (drawn empty), and sends both, which ACE's `Container.GetInventoryItem` skips in silence (it searches only the packs); Lifestone lists only items in the packs (a worn one is refused, `SalvageAdd.Worn`)
and drops one from the list at the next sweep when it leaves them: a server-side removal (a destroy, a quest taking it) or a wield.

**Named unknowns** (logged once): `TODO(salvage-open-address)`; `TODO(salvage-add-notice-sender)` (no sender of the add and remove notices is in the decompile: the window's own drop and double click reach them);
`TODO(salvage-floaty-stack)` (retail's floaty shows one panel at a time through a stack whose address is unknown; the window closes when another panel window of the floaty shows); `TODO(salvage-ws-tie)`.
A material without a name reads "Unknown", and the lookup logs `TODO(material-name)` (section 23.5). The secure trade window is section 23.21.

**The stand-in** (`StandInWorld.Salvage.cs`; placeholder `TODO(salvage-standin-model)`) answers 0x027D as ACE's `Player.HandleSalvaging` does (`WorldObjects/Player_Crafting.cs` 124-345): the tool must be the Ust (else 0x052A); each item
with a material and a workmanship gives `CalcNumUnits` units (single precision, `1 + floor(skill / 194 * workmanship * (1 + 0.25 * augs))`) over the session's Salvaging, or the highest trained tinkering skill capped at the
workmanship, whichever is larger (the five skills' formulas are the dats' SkillTable, pinned by a test); the units fill bags of 100 per material named "Salvage (N)"; the items leave the pack (0x0024), the bags arrive (their CreateObject, then 0x0022 and the burden, as ACE's `TryCreateInInventoryWithNetworking` sends them; a bag's Value starts from its weenie's 10 and the whole is capped at 75000, as in ACE's `AddSalvage`), and one 0x02B4 goes per skill
(the highest tinkering skill is read in ACE's `TinkeringSkills` order, Armor, Weapon, Item, Magic Item, so a tie names Armor Tinkering). Its tool path grants the six weenies it serves (the Ust 20646, Stormwood Axe 53308 and Mace 53312 of Oak, Jaleh's Leggings 24173 of Armoredillo Hide, and the two bags 20989 and 20981),
with the world database's ItemType, MaterialType, Workmanship, Value and Burden (a read-only SELECT of `ace_world`, 2026-11-22) and their art rows.

**Checks.** `SalvageCodecTests` (7: ACE's bytes and retail's layout, the refusals, the dispatcher, the action's bytes, the session's phase), `SalvageRulesTests` (4), `SalvageActionTests` (11), `TradeLockTests` (4),
`SalvageTextTests` (6, the whole skill table), `ItemEnumMapsTests` (the material names, section 23.16), `StandInSalvageTests` (7), `GameSalvagePanelTests` (12, over the real gameplay layout) and `SalvageLayoutTests` (2: the parts, places and flags of the dats, the
trade mark in the list's and the pack's templates); the play checks `salvage-window-opens-from-the-ust`, `salvage-window-takes-oak-and-refuses-another-material` (the review frame `salvage-window`, placeholder content: the stand-in's
granted items), `salvage-listed-item-is-locked`, `salvage-button-salvages-and-reports`, `salvage-window-closes` and `salvage-checks-leave-the-pack-as-found` (`PlayChecks.PanelS13.cs`).

### 23.21 The secure trade window

`GameSecureTradePanel` is retail's `gmSecureTradeUI` (class 0x10000012, `Register` 11.6096 0x004CA8B0, `PostInit` 0x004CAD50), the window 0x1000005F (panel id 0x14) of the environment floaty, over the
session's trade model `GameState.Trade` (retail's `ClientTradeSystem` and its `Trade`; docs/session.md section 202). The design and the sources read are in the slice's notes (`cache/ui/build/S14-trade/`).

**Layout** (layout 0x2100000D, 600 by 110; `cache/m4/2-2/layout-envpanel.txt` lines 103-130). The partner's half on the left: the name 0x1000007E, the acceptance light 0x1000007F (state 6 accepted,
0x0D not), the total 0x10000080 and the list 0x10000081. The player's half on the right: the layout's own name text 0x10000085 (never written by retail), the trade toggle button 0x10000086 (property 0x0B),
the total 0x10000087, the list 0x10000088 (the drop target) and Clear All 0x1000008A. The close button is 0x1000008B. The totals are `ID_SecureTrade_TotalItemsLabel` of enum 0x10000001 with the integer
ITEMS (`SetMyItemNumber` 0x004CA4C0); a string that does not render shows a labelled placeholder (`TODO(trade-total-string)`).

**Behaviour.** A RegisterTrade (0x01FD) shows the window with the partner's name and starts the range watch (`RecvNotice_RegisterTrade` 0x004CB1B0). Both lists are drawn from the model; an add the window
sent shows at once at the head of the player's list while its handle is pending (`AddItem` 0x004CB370 inserts at position 0 and sends slot 0; ACE echoes slot 0, so the newest item is first). A drop on the
player's list takes an item the player carries and has not offered, an add still waiting for the server counting as offered (`DragItemAcceptable` 0x004CB290 tests the list's own cells); a drag from an alias list
(the shortcut bar's, a vendor's, the salvage window's or a trade list's: properties 0x10000012 to 0x10000014, `InqDropIconInfo` 0x004E3380) is ignored without a line (`HandleDropRelease` 0x004CBA00). A pack with
items offers its items, not itself ("Trading contents of ..."). An item whose trade state is set is never dropped in the world: "You are trading the ..., it cannot be dropped" (`AttemptPlaceIn3D` 0x00589430). The trade button is a toggle:
highlighted it accepts (`AcceptTheTrade` 0x004CA600: the whole `Trade::Pack` 0x005BB130 on the wire), normal it declines; it is ghosted while both lists are empty (`UpdateTradeButtonState` 0x004CA2F0). The
partner's light reads the partner's acceptance; any add on either side clears both acceptances (ACE clears its flags on an add). Clear All sends ResetTrade; the window changes nothing until the answer.
Hiding the window for any reason ends the negotiations (`OnVisibilityChanged` 0x004CB060). Another window of the environment floaty showing hides it, as retail's floaty shows one window at a time
(`gmEnvPanelUI::RecvNotice_SetPanelVisibility` 0x004CD350), so opening a chest during a trade ends the trade. The use of another player asks for a trade instead of a Use: every use (the toolbar's Use, the world's double click, the use key and the use mode's click) goes through the item use of
section 23.16, whose `DetermineUseResult` answers 5 for another player, and result 5 calls `GameItemUse.OpenTrade`, which `GamePanels.S14.cs` sets to the window's request
(`GameSecureTradePanel.UseOpensTrade`; a use the trade rule does not take is the plain use). The seam also sets `GameItemUse.InTrade` to the trade's own list. The rule
(`CPlayerSystem::UsingItem`'s case 5, 0x00563D10, reached from `ItemHolder::UseObject` 0x005898B0, over `DetermineUseResult` 0x00589290: a world object, not the player, with a capacity, `Usable` present with bit 0 set, BF_PLAYER) refuses out of peace mode with
"You need to be in peace mode to trade." The window sets the client trade state of its own items (`ACCWeenieObject::SetTradeState` 0x0058CF70) where retail does; every item cell shows the trade
mark 0x10000438 while its object's state is set: a cell reads the store when it takes an object, and every cell is synced once a frame after a change (`UiItem.SetTradeState`,
`UiElementManager.ItemTradeStateOf`, `UiTradeMarks`: the store shared with the salvage window). A right click on a trade cell examines it.

**The range watch.** Every 1.0 s while the window shows, a partner farther than 5.0 m by the bodies' cylinders, or gone, closes the negotiations once (`OnObjectRangeExit` 0x004CB0B0; `CalculateObjectRangeChecks` 0x005600D0 then drops the handler). The distance is
`IGameSessionView.BodyDistance` (the shot check's bodies); without them the watch logs `TODO(trade-range-no-body)` and only the server closes the trade.

**The options.** IgnoreTradeRequests (word 1 bit 0x20000) is the server's (ACE refuses a request to a player who sets it); DragItemOnPlayerOpensSecureTrade (word 1 bit 0x4000000) makes a drop on a player
trade the item (`AttemptPlaceIn3D` 0x00589430, `AttemptToTradeItem` 0x0056ED30): the world drop's pick (`GameWorldDrop.ObjectAt`, section 23.10) names the player, `GamePlaceRules.WorldDrop` takes its
trade branch through `GameWorldDrop.TradesWith`, and `GameWorldDrop.TradeWith` calls `GameSecureTradePanel.TradeItemWith`; the give key takes the same branch (section 10.1). An offered item is refused by the drops' trade test (`GameStackSplit.IsTraded`).

**The split.** A drag onto the player's list carries the toolbar's split (`UiDragPayload.Amount`; `gmSecureTradeUI::AcceptDragObject` 0x004CB630 reads `GenItemHolder::splitSize`), so a part of a stack is first split and the new stack
offered. The split goes where `AttemptToPlaceInContainer` puts it from the stack's own container, without an auto-merge (`SecureTradeRules.SplitDestination` over `GamePlaceRules.ChooseContainer`):
that pack, else the main pack, else the first side pack with room, and the line names the stack in the plural ("Splitting the Arrows before trading them", NAME_APPROPRIATE). With no room the
walk's line ("Backpack is completely full!") comes before "Cannot split the stack to trade it", and nothing is sent. A drop on the partner in the world, and the drag that asked for the trade once it registers, go through `TradeAnItemForDummies` (0x004CB940; `GameSecureTradePanel.SplitOf`, the
stack split's `AmountFor`, set by `GamePanels.S14.cs`): an item already in the player's list, a pending add included, does nothing; then the selected stack with a split below its size is refused with "You must split the stack before trading it."; anything else is offered whole. Retail also toggles IgnoreTradeRequests from input action 0x10000074 (`CPlayerSystem::OnAction` 0x00562600): that key is S04's, and the 49-option table is S23's (these two rows: owner S14).

**Glitches.** G1: after a server CloseTrade retail's window stays shown, emptied and nameless (`RecvNotice_CloseTrade` 0x004CB140); Lifestone hides it, and `--retail-trade-close-stays-open` restores retail.
G2: retail sends CloseTradeNegotiations on every hide even with no trade open; Lifestone sends it only while a trade is open (ACE answers nothing to the other). G3 and G4: retail's window and model can
disagree (after a ClearTradeAcceptance, or an accept with an add in flight) and the accept then goes out as an empty trade; Lifestone keeps one model (no flag: ACE reads only the first six fields).
The `--retail-trade-close-stays-open` window restores only the look: it takes no drop and sends nothing, where retail's sends actions the server ignores. G5: a hide's close that ACE ignores (during
the 0.5 s finalize, `TradeTransferInProgress`) or does not answer (the partner offline) leaves the trade open; retail's window stays hidden over it (`RecvNotice_ResetTrade` 0x004CB260 only resets),
Lifestone shows it again when the close goes unanswered or a reset arrives, and `--retail-trade-hidden-while-open` restores retail.

With the option off, or on a creature that is not a player, the drop is retail's give (`UIAttemptGive` 0x0058E450; the world drop, section 23.10).

**The stand-in.** `StandInWorld.Trade.cs` answers the six actions as ACE does with one scripted partner, the "Stand-in Trader (placeholder)": a person the stand-in creates (no `Place`) with ACE's player
fields (Usable 1, ItemsCapacity 102, ContainersCapacity 7: the shard's characters, a read-only SELECT) and a Handy Healing Kit; `StandInServer` scripts its moves for the play checks. Its finalize
holds ACE's `TradeTransferInProgress` for the 0.5 s, so every trade action is ignored meanwhile. The trader is a stand-in person in a drawn run, which needs the owner's ruling (CLAUDE.md, no stand-in creature)
before the play checks run.

**Checks.** `TradeCodecTests` (Net), `TradeStateTests`, `TradeTrackerTests`, `StandInTradeTests`, `SecureTradeRulesTests`, `GameSecureTradePanelTests` (the real layout), `RetailUiOptionsTests`,
`RetailUiFramesPlanTests`, `NoStandInCreatureInDrawnRunsTests`; the play checks of `PlayChecks.PanelS14.cs` (`trade-window-opens-on-the-traders-request` to `trade-the-partner-walking-away-closes-it`) and
the review frame `trade-window-standin` (placeholder content: the stand-in trader and its kit).

### 23.22 The barber window (gmBarberUI)

`gmBarberUI` (class 0x1000004A, element 0x10000598 of the world view `gmSmartBoxUI` 0x1000049A, 20,20 and 500 by 440, hidden by its layout; 11.6096 0x004DEE40 to 0x004E1B50) is
`GameBarberWindow`, an element class of its own (`GamePanels.S20.cs` registers it and hands it the session), with its rules and the exe's constants in `BarberRules`. It was read in the 11.4186
decompile; the constants (Setups, scripts, motion tables, the 3 s turn, the camera, the places) were read in the user's 11.6096 exe, read-only.

**How it opens.** A barber's emote (ACE `EmoteType.StartBarber`, 101, `EmoteManager.cs` 1281-1285) runs ACE's `Player.StartBarber`
(`Player_Character.cs` 398-402), which sets `BarberActive` and sends GameEvent 0x0075 StartBarber: sixteen u32, the player's base palette, head object, hair, eyes, nose and mouth textures with
their defaults, skin, hair and eye palettes, Setup and two option words (`BarberCodecs`; retail `CM_Character::DispatchUI_StartBarber` 0x006A2BF0). The session keeps it
(`GameState.BarberStart`, cleared at the world entry as ACE clears `BarberActive` at login) and publishes `BarberStarted`; the window opens on it (`RecvNotice_StartBarberNotice` 0x004E1B50).
In the bundled world database four NPCs carry that emote: weenies 42720 (Ealdred, in Holtburg), 42721, 42722 and 42723 (a read-only SELECT on `weenie_properties_emote_action` type 101
joined to `landblock_instance`). Ealdred's chain takes one MMD note after a server Yes/No (`InqYesNo`), then starts the barber.

**The open** (`InitializePage` 0x004E0CD0). The window keeps a `CharGenState` of its own: a random character with no hat (the 3D figure wears character creation's random outfit, kept from
retail), then the player's gender (int 113) and heritage (int 188). Each index comes back from the server's ids through retail's lookups (`CharGenAppearanceIds`: the hair style by its head
object and bald flag, the strips by their texture change #0, or #1 for an Undead skeleton, the shades as (k + 1) / n of the PalSet), clamped into its list. The Gear Knights and the Olthoi lose
the nose and mouth spinners, take their own labels, ghost the eyes' arrows and move the skin spinner to y 88. The option row shows only for an Empyrean (`ID_Barber_Empyrean_Earthbound`, checked when the
event's option word is set), an Undead (`ID_Barber_Undead_NoFlame`, checked on a no-flame Setup) and the Umbraen and Penumbraen (`ID_Barber_Shadow_NoCrown`, on a no-crown Setup), labels of STRINGTABLE enum 0x10000001; options 2 and 3 never show, and Apply and Cancel move
below the row (352,298 and 232,298; 352,274 and 232,274 without it). For heritages 11, 5 and 10 the view's alternate Setup (`Cg3DViewModel.AlternateSetupId`, retail's
`gmCG3DView::m_alternateSetupID`) is pinned to the server's. Each open resets the heading (180), the camera ((0, -0.65, 1.7), or (0, -0.8, 1.5) for the Gear Knights and the Olthoi) and the
alternate Setup.

**The controls** are character creation's face half (`SetSelection` 0x004DFA80, `SetColor` 0x004DF7D0, `SetShade` 0x004DF060): the selected spinner highlighted, the wheel of up to nine
colours (hair: the hair-colour PalSets; eyes: the eye palettes; nose, mouth and skin: the one skin swatch), the shade slider (none for the eyes, whose disk shows the plug), the arrows stepping and
wrapping (the skin's arrows are ghosted). The turn buttons turn the figure once in 3 s (`DoRotation` 0x004DF0E0; character creation's takes 5 s); the turn runs whether the window shows or not, as
retail's. The option's click gives the view the Setup it names (`BarberRules.PreviewSetup`).

**Apply** (0x100005A6) composes the sixteen words (`BarberRules.Compose`: `ACCharGenData::GenerateBaseAppearanceData` 0x005C38B0, the hair style's texture change #0 as the head textures, 0 for
heritages 6, 12 and 13, and Apply's Setup: the Undead skeleton or zombie with or without its flame, the Umbraen or Penumbraen crown or none) and sends GameAction 0x0311 FinishBarber
(`IActionApi.FinishBarber`, retail `CM_Character::Event_FinishBarber` 0x006A2CE0), then hides. ACE checks every field (`Player_Character.cs` 404-596) and answers a valid request with F625
ObjDescEvent, which confirms the action; an invalid one is dropped silently and the action times out after 5 s. ACE's hair check takes the first style with any part change of the head object,
whatever its bald flag, which differs from retail's lookup; on the shipped data no bald style is refused by it. **Cancel** hides the window and sends nothing; ACE keeps `BarberActive` until a
FinishBarber or the next login.

**One FinishBarber a start.** ACE clears `BarberActive` at every FinishBarber it reads, refused (`Player_Character.cs` 490) or applied (594); only a check that throws (728) leaves it set.
So the action marks the start finished when it sends (`BarberStart.Finished`, a recorded local notice), refuses a second FinishBarber at once until a new StartBarber, and the window does not
reopen on a finished start when the shell is rebuilt. Retail cannot send twice either, as Apply hides the window. The action is confirmed only by an F625 whose model carries the requested hair
palette and head object (ACE's `AddBaseModelData`, `WorldObject_Networking.cs` 984-1011), so an unrelated F625 (a wield) does not confirm a request ACE dropped.

**The Gear Knights and the Olthoi keep their body style.** For heritages 6, 12 and 13 the "hair style" is a body style of several part changes. ACE stores no head object for it
(`SexCG.GetHeadObject`, so StartBarber sends 0 and the window opens on style 0 whatever the body) and draws the body from PropertyInt Hairstyle (`WorldObject_Networking.cs` 984-1000), which
`HandleActionFinishBarber` never changes. Retail offers the choice, and Lifestone keeps it, but the new body style shows only in the window's preview; Apply logs it once
(`TODO(barber-body-style)`, a placeholder on ACE's side). It cannot be fixed in the server mod as the mod stands: ACE offers no public hook after a FinishBarber, the mod patches nothing (`server/mod/README.md`), and the Gear Knights send head object 0, so their chosen style is not on the wire at all (only the Olthoi's head object names a style, ACE's `ValidateHairStyle` taking the first match). The owner's question.

**Apply's local effects** (`gmBarberUI::ListenToElementMessage` 0x004DFEF0, before `CM_Character::Event_FinishBarber`): an Empyrean's motion table becomes the bound or float one (`CPhysicsObj::SetMotionTableID` 0x00513280), and for an Undead, Umbraen or Penumbraen the player's particles are destroyed (`destroy_particle_manager` 0x00511820) and the Setup's script played (none for no flame or no crown). The window hands `BarberApply` to `GameBarberWindow.LocalEffects`, which the play mode sets to `AvatarSet.BarberLocalEffects` on the player (through `GamePanels.Barber`); a window with no world logs `TODO(barber-no-world)` once. The particles and the script are done there (`AvatarBody.DestroyParticleManager`, `EffectObject.PlayScriptId`). The motion table is not swapped: the player's pose is driven by the walker's interpreter, built once on the avatar's part array (`OfflineWalker.Create` from `PlayerRig`), and retail's swap makes the movement manager again (`MakeMovementManager`), so it is logged (`TODO(barber-player-motion-table)`) and ACE's table (sent as a PrivateUpdateDataID) applies at the next login.

**Fixes.** Retail never recomputes the pinned alternate Setup on a hair change, so an Undead stepped from a skeleton style (Setup 0x02001A9C) to a zombie one (0x02001A9D) is still shown as a
skeleton while Apply sends the zombie. Lifestone recomputes it after each hair change with the option's mapping; `--retail-barber-preview` (`UiRetailGlitches.BarberPreviewSetup`, part of
`--retail-ui-glitches`) restores retail's. Two retail crashes cannot be restored: a hair style with no part change #0 or a strip with no k-th texture change is skipped by the lookups
(`TODO(barber-hair-lookup-null)`; none in the shipped data). Two retail lookups were checked over the dats and need no fix: every bald style's head texture is `BALD_TEXTURE_57` (0x050010B7), and a
skin palette outside the skin PalSet (retail's shade (n + 1) / n, which sends skin palette 0) cannot come from ACE, which makes and checks the palette from the set (`PlayerFactory.cs` 92), so it is
only logged (`TODO(barber-skin-miss)`). The Gear Knights', Lugians' and acid Olthoi's styles that share their part #0 open on the first of them; their ids are the same.

**The figure's pose.** Retail's barber never starts or stops the view's animation, so the figure keeps the pose `gmCG3DView::Update` (0x004EF660) makes it in: `CPhysicsObj::makeObject` of the Setup, playing its default motion table's default state, else its default animation, else its resting placement, stepped each frame (`Cg3DViewModel.KeepsMadePose`); the human CharGen Setups name neither, so a human stands in its placement pose, not character creation's rest animation.

**Placeholders.** The layout puts the window (z 1) behind the world
view's viewport 0x10000436 (z 0), which would take every click; how retail's clicks reach the window is unread. Lifestone moves the window to just in front of the viewport when it opens
(`UiElement.MoveChildAfter`), so the z-0 siblings drawn after the viewport, the notices among them, still draw over it as in retail's order (`TODO(barber-zorder)`).

**Stand-in.** `StandInServer.StartBarber` sends 0x0075 from the visit's barber (`StandInVisit.Barber`, `IStandInBarber`; the hosts' is `StandInDatBarber` over the dats), sending ints 113 and
188 first when the stand-in description lacks them (`TODO(barber-standin-description)`). A FinishBarber is ignored without `BarberActive`, checked by `StandInBarberCheck` (ACE's validators
re-expressed, the throw at 728 that leaves `BarberActive` set included) and answered with F625; the Empyrean motion-table update is not modelled (`TODO(barber-standin-empyrean)`). The start's words
are the ids as ACE's character creation stores them (`StandInDatBarber.StartIdsOf`, `PlayerFactory.cs` 83-88): no head object for the Gear Knights and the Olthoi, and the hair texture from the
style's texture change #0 for every heritage. The Setups, motion tables and heritages both the rules and the stand-in name live in `BarberSetups` (Lifestone.Data), pinned to the dats by
`BarberSetupsDatTests`.

**Checks.** `BarberCodecTests` (the wire both ways and the routing), `CharGenAppearanceIdsTests` (the lookups on a made-up sex, and every list of every heritage and gender of the dats through the
ids and back), `BarberRulesTests` (Apply and the option for every heritage with an option, both genders), `BarberSessionTests` (the session's StartBarber, the action's refusal, confirmation and
timeout, the stand-in's checks), `GameBarberWindowTests` (the layout, the open, the controls, the turn, Apply and Cancel, the Undead's preview both ways, the Empyrean's option, the Umbraen's and Penumbraen's crown, the Gear
Knights' and Olthoi's restricted page, the draw order and no reopen on a finished start), `BarberSetupsDatTests` and four play checks (`PlayChecks.PanelS20.cs`) with the review frame
`barber-standin` (`PanelFramesPlan.BarberFrames`, pinned in `RetailUiFramesPlanTests`).

### 23.23 The support pages: link status, abuse report, urgent assistance, the portal storm and the admin window

Three pages of the panel host and two classes with no page, each read in the 11.4186 decompile (by name; addresses are 11.6096 from the symbol map) and, for the numbers, in the user's 11.6096 exe, read-only
(SHA-256 checked against `RetailMapNotes.PinnedSha256`). The seam is `GamePanels.S21.cs`; ACE's side was read at @95ef426d.

**How the pages open.** Page 8 opens from the link indicator (element 0x100000F8, action 0x10000009). Pages 1 and 14 have the actions "Show/Hide Abuse Reporting Panel" (0x10000003) and "Show/Hide Urgent
Assistance Panel" (0x1000000B) on map 0x10000009, but no default key binds either; retail's Gameplay-tab buttons open a support web address instead (`gmGameplayOptionsUI::ListenToElementMessage`
0x0049E390). So in the end-of-retail client the two pages open only from a key the player binds, through the host; Lifestone's Gameplay-tab buttons open them too, in place of the web
address that is gone (section 21.8.2). Each page's X (0x100000FC) toggles it shut and keeps
its state; Cancel and Done start it over.

**The link status page** (page 8, `gmLinkStatusUI` class 0x1000001D, `GameLinkStatusPage`, rules in `LinkStatusPageRules` and `LinkPageClock`). The text 0x10000169 is set to `ID_LinkStatus_Info`, then
`_Colors`, `_Disconnect`, `_PacketLoss` with `PACKET_LOSS` at two decimals and `_Ping` with `PING` in whole milliseconds, or "????" when the round trip is not above 0 (`Update` 0x004AB220; table enum
0x10000001). Shown, the page updates at once and asks for a ping; each frame while shown it updates when 5.0 s have passed (`ListenToGlobalMessage` 0x004AB490, the double at 0x0079A1B0); an update asks for
a ping when one is wanted or the last is 120.0 s old (the double at 0x007AFCD8). A ping is GameAction 0x01E9 (`CM_Character::Event_RequestPing` 0x006A27C0, `IActionApi.RequestPing`, Sent at once), and ACE
answers GameEvent 0x01EA at once (`GameActionPingRequest`). The answer (`RecvNotice_Ping` 0x004AB4D0, the session's `PingReturned`) times the round trip against the latest request on the UI clock and, while
the page shows, asks for the next ping. So while the page shows there is one ping per 5 s update, and each update shows the previous ping's round trip, plus up to one frame, as retail's per-frame clock does.
Hidden, nothing runs. The loss is `IGameSessionView.PacketLossPercent` (`LinkStats.LossPercent`: 100 x (NAKs + resends) / (received + sent) over 40 snapshots of 2 s). The numbers go through
`UiStringVariables.SetFloat` (`StringInfo::AddVariable_Float` 0x0042E080) and `UiLanguageInfo.FormatNumber` (`StringInfoDataHelper::NumToString` 0x0042F4A0, with the decimal separator). Idle frames
allocate nothing.

**Offline.** The stand-in is in process and sends no datagram, so none is lost and the loss reads 0.00, a true zero (retail has no offline session); its ping is answered by the stand-in after its delay.

**The abuse report page** (page 1, `gmAbuseUI` class 0x10000018, `GameAbusePage`, rules in `SupportPageRules`). The page's three states 0x10000008, 0x10000009 and 0x1000000A pass to its children, and the
three sub-fields 0x100000FF, 0x10000103 and 0x1000010A each show in one (property 0x3B). Page one's Report Abuse (0x10000102) goes to page two and puts the selected object's name in the name box when it is a
known player other than oneself (`HandleSelection` 0x004BCF50; description flag 0x8, `ACCWeenieObject::IsPlayer` 0x0058D6C0); Continue is not re-checked then, as in retail. Typing or deleting in the name
box (32 characters) or the complaint box (255; the layout's property 0x1E) makes Continue (0x10000109) live only when both hold text (`HandleTextEntry` 0x004BCD00). Continue with a field empty puts retail's
client line "Please specify character and complaint." in the spew box and sends nothing; otherwise it sends GameAction 0x0140 {name, status 1, complaint} (`CM_Character::Event_AbuseLogRequest` 0x006A3850,
`IActionApi.ReportAbuse`) and page three shows `ID_Abuse_PageThree_WaitText` (`ReportAbuse` 0x004BD010). The answers WeenieError 0x04B8, 0x04B9 and 0x04BA print no chat line
(`ClientCommunicationSystem::HandleFailureEvent` 0x00572760 hands them to `CM_Character::SendNotice_AbuseReportResponse` 0x006A32D0; `WeenieErrorText.IsAbuseReportAnswer`) and set page three to
`ID_Abuse_Response_NoSuchCharacter`, `_Self` or `_Success`, whatever the page's state (`RecvNotice_AbuseReportResponse` 0x004BCE40). Cancel (0x10000101, on pages one and two) and Done (0x1000010C) hide
the page, empty both boxes, ghost Continue and go back to page one (`Reset` 0x004BCE90). The page's own default state is 0 while its children start on page one; the controller names page one on the page
at construction, which changes nothing on screen.

**ACE answers no abuse report.** ACE has no handler for 0x0140 (`InboundMessageManager.HandleGameAction` logs it unhandled) and sends none of the three answers, so page three keeps its wait text until Done:
ACE's limit, nothing to build client-side. A Lifestone wire rule, not a glitch fix: the name is not the last field, so it must be ASCII (ACE reads a client string by UTF-8 characters); a report the Action API
refuses puts a short `[Lifestone] `-labelled line in the spew box (retail always sends, so the line is Lifestone's; the full reason goes to the log) and goes back to page two.

**The urgent assistance page** (page 14, `gmUrgentAssistanceUI` class 0x1000001F, `GameUrgentAssistancePage`). States 0x1000000E, 0x1000000F and 0x10000010 pass to the children. OK (0x100001B7) goes to
page two; typing in the request box 0x100001BA (255) makes Continue (0x100001BD) live when it holds text (a space counts); Continue sends the text on the Help chat channel 0x400
(`CM_Communication::Event_ChannelBroadcast` 0x006A4E50: GameAction 0x0147) and shows page three; Cancel (0x100001B6) and Done (0x100001C0) hide the page, empty the box, ghost Continue and go back to page
one (`ListenToElementMessage` 0x004A7CC0). `GamePanels.S21.cs` gives the page the chat channel API's send (`IActionApi.ChatChannel(0x400, text)`, section 23.17's GameAction 0x0147),
counted as sent unless the Action API refuses it at once. A page built with no sender (only tests build one) stays on page two, logs why once and puts a `[Lifestone] `-labelled
line in the spew box (a refusing sender gets a labelled line too): the page never shows "sent" for a request that was not sent. ACE answers the Help channel with its own placeholder server line, "GameActionChatChannel TellHelp Needs
work.", as chat type Broadcast, and broadcasts the text only to senders whose ChannelsActive holds Help (an Advocate); the stand-in answers a ChatChannel on 0x400 with that line (`StandInWorld.HelpChannelAnswer`).

**The portal storm** (GameEvents 0x02C9 Brewing {f32 extent}, 0x02CA Imminent {f32 extent}, 0x02CB PortalStorm, 0x02CC Subsided; `CM_Misc::DispatchUI_PortalStorm*` 0x006B03B0 to 0x006B0440). Retail's
four handlers belong to `ClientUISystem`, a client system that lives for the session, so the session does their work (`GameStateReducer.Support.cs`) in their order: the line, the player's script, then the
level notice (`PortalStormChanged`, `CM_Misc::SendNotice_PortalStormLevel` 0x006B04C0).
- Brewing (`Handle_Misc__PortalStormBrewing` 0x00565D70) and Imminent (0x00565E40) add retail's client lines as notices of text type 0x1A (the spew box), play `PS_PortalStorm` (PlayScript 115) on the player
  with mod 0.0 and 1.0 when the player is known, and pass the extent on.
- The storm itself (`Handle_Misc__PortalStorm`, 11.4186 0x00565170, no 11.6096 row) adds its line with log text type 0 (a System line, whose mapping keeps type 0; a Notice of type 0 would show as System, type 5), and passes level 0.
- Subsided (0x00565CD0) adds its line with type 0x1A and passes level 0.

The lines are client strings held in the exe, typed in `GameStateReducer.Support.cs` with each handler cited. The indicator (`gmUIElement_PortalStormIndicator` class 0x10000005, `UiPortalStormIndicator`,
driven by `PortalStormNotices`, which the link page's controller owns) is ghosted by a level not above 0 and lit by one above 0 for 120.0 s (`Update` 0x004E6EE0, `ListenToGlobalMessage` 0x004E6F90, the
double at 0x007C17B0); the extent is not drawn. Its only instance is element 0x100000F1 of layout 0x21000015 (`classic_indicators`), whose bar sits only in the classic status bar (`classic_statusbar`,
layout 0x21000013: a plain 800 by 28 field, class 3, around that bar and a template of layout 0x21000014; `RetailScreensDatTests`). The end-of-retail gameplay root reaches neither
(`ResolveAllElementsTests`) and the 11.4186 decompile names no status bar, so retail draws neither the status bar nor a storm indicator, and Lifestone builds neither: the
storm shows as its lines and the player's script, and the driver logs once that there is no indicator. ACE sends the four events only from the developer command `/portalstorm` (`DeveloperCommands.cs`
3918-3947; extents 0.4 and 0.6), so no automation account sees one; unit tests prove them and the stand-in sends none.

**The admin window** (`gmAdminQualitiesUI` class 0x1000003F, `Register` 0x004CD910, a plain field with no behaviour). It is in the gameplay root as the hidden window 0x100004D1, a copy of layout
0x21000058's root 0x100004AC: a list box of layout 0x21000059's rows and three buttons, and a close button that sends the unnamed action 0x10000002 of map 0x10000009, which no key binds. The window has no
visibility-toggle action, the 11.6096 exe holds no dword 0x100004D1, 0x100004AC, 0x100004AF or 0x21000058, and the decompile names none of them, so nothing in retail shows it: retail's gate is total. The
class is registered (no stand-in warning) and the window stays hidden. ACE's admin tools are its `@` commands (AccessLevel), outside this window.

**Fixes** (each part of `--retail-ui-glitches`):
- `--retail-link-loss-units` (`UiRetailGlitches.LinkLossUnits`): retail's loss is twice the ratio, never x100 (`CLinkStatusAverages::GetAveragePacketLoss` 0x005471D0: (NAKed + retransmitted) / (received +
  sent), then doubled; read from the exe), printed before the string's "%", so a 1% loss reads 0.02. Lifestone shows the percentage.
- `--retail-number-carry` (`UiRetailGlitches.NumberCarry`): `NumToString` rounds each digit on its own and stops at the value's own top place, so a value that rounds up into a new top digit loses it: a
  9.6 ms ping reads 0, 99.7 ms reads 00, a 9.996 loss reads 0.00. Lifestone rounds to the precision first (10, 100, 10.00). Integers read the same both ways.

**Wire** (docs/protocol.md): GameAction 0x01E9 PingRequest and 0x0140 AbuseLogRequest (`SupportActionCodecs`), GameEvent 0x01EA PingResponse and 0x02C9 to 0x02CC (`SupportEventCodecs`).

**Frames.** The pages' own (`1-reporting-abuse`, `8-link-status-details`, `14-customer-assistance`) and four extras (`PanelFramesPlan.SupportPageFrames`: `1b-abuse-form`, `1c-abuse-wait`,
`14b-assistance-form`, `14c-assistance-sent`). Placeholder content offline: the loss reads 0.00 and the ping is the stand-in's delay.

**Checks.** `UiLanguageInfoNumberTests` (the number format both ways), `SupportCodecTests` (the bytes and the parsers), `SupportReducerTests` (the ping notice, the storm's lines, script and level, the
abuse answers, the two actions), `LinkStatusPageRulesTests`, `SupportPageRulesTests`, `SupportPagesLayoutTests` (the ids, states, limits and strings in the dats; where the storm indicator and the admin
window are), `GameLinkStatusPageTests`, `GameAbusePageTests`, `GameUrgentAssistancePageTests`, `PortalStormIndicatorTests`, and the play checks `the-link-page-opens-from-the-link-indicator`,
`the-link-page-pings-the-server-and-shows-the-round-trip`, `the-abuse-page-walks-its-three-states` and `the-assistance-page-walks-its-three-states` (`PlayChecks.PanelS21.cs`; the last judges page three, or, for a
page with no sender, the placeholder line).

### 23.24 The mini-game page: chess

`gmMiniGameUI` (class 0x1000001E, page 9 "Game Center", element 0x10000188; 11.6096 0x004A7F40 to 0x004AB050) is `GameMiniGamePage` (`GamePanels.S24.cs`), with its board in `ChessBoardGrid`
(retail's `GameBoardGrid`), its rules in `Lifestone.Client.Chess.ChessLogic` (retail's `CChessLogic`, 0x004A85D0 to 0x004AA1C0) and its texts in `MiniGameText`. The mini-game indicator
(`gmUIElement_MiniGameIndicator`, class 0x10000004, element 0x100000F3 of the indicators window) is a `UiStateIndicator` the page sets. Read in the 11.4186 decompile; the layout is the user's dats.
The wire is docs/protocol.md section 5.9.

**Beginning a game.** Retail's use of a board sends no Use. The world's Chess Board (weenie 14341, WeenieType 60 Game, ItemType Gameboard, Stuck, no ItemUseable) is not useable, so
`ItemHolder::UseObject` (0x005898B0) goes straight to `CPlayerSystem::UsingItem` (0x00563D10). Its result 7 (`ItemHolder::DetermineUseResult` 0x00589290: a stuck object the player does not own,
ItemType bit 31) sends the BeginGame notice. `GameMiniGamePage.BeginGame` is that notice: the page shows (`SetPanelVisibility(9, true)`; the page has the overlay property, so the page shown before
it comes back when it hides), the indicator takes state 1 and `TryToJoinGame` (0x004AA4A0) runs. The same board again, or another board, answers with a spew line ("You are already playing this
game." or "...another game."). Otherwise the board becomes the current game, the join (GameAction 0x0269, team -1) is sent, Resign takes state 1 and the chat says "Attempting to join game, please
wait...".

**The steps** (`m_state`: 0 idle, 1 joining, 2 joined, 3 the player's turn, 4 a move sent, 5 the opponent's turn). Each server event is read only for the current game, most only in one step:

- JoinGameResponse (joining): team -1 refuses ("You could not join that game.", idle, no game); a team joins, and the board is set up and drawn from the player's side.
- StartGame (joined): the turn goes to the player or the opponent.
- MoveResponse (a move sent): at 0 or below the move is undone and the turn comes back with the refusal's text; above 0 it is committed ("Waiting for your opponent to move.").
- OpponentTurn (the opponent's turn): the board plays the move and the turn comes back ("It is your turn to move.", after "You are in check!  ", or "You have been checkmated!").
- OpponentStalemateState (any step): the offer or its withdrawal.
- GameOver (`RecvNotice_GameOver` 0x004AACD0): "You are victorious!", "You have been defeated!" or the stalemate, then "To join a game, select and use the game board.", and the page's default
  state (`GotoDefaultState` 0x004AA920: no game, idle, no team, Stalemate to state 1, the board's turn state back to its start; the pieces stay drawn). Winner -2 has no outcome text: it first ends
  the game mode (the page hides and the indicator ghosts, state 13), then writes the join hint alone. ACE sends -2 when a match still waiting for players ends (`ChessMatch.QuitDelayed`, for example
  when the waiting player is more than 40 m from the board).

The default state's game is 0, so a later GameOver for board 0 matches. ACE's `ChessMatch.Finish` sends no such -2, so the server mod sends it (below): two seconds after a won, lost or drawn game
the page hides and the indicator ghosts. The two seconds are a Lifestone choice: retail's server delay is not known (`TODO(chess-exit-delay)`; a retail packet capture of a finished game would answer
it), and the only source is ACE's placeholder chain for an unbuilt game (WorldObjects/Game.cs:249-283), which waits two seconds before its own GameOver(0, -2). Without the mod
(`LIFESTONE_ACE_CHESS_END=ace`, or not installed) the indicator stays lit; Resign does not ghost it then (with no current game, Yes only sends the quit), and it ghosts when a later game ends in a
resignation or a GameOver -2 arrives.

**The client's bounded wait** (`ChessEndWatch`, `Client/Chess/`). The page does not take the mod for granted. A mate (the answer to the player's mating move, or the opponent's mating move) starts a
wait of `MateGameOverWaitSeconds` (10 s) for the GameOver; a GameOver with a result starts a wait of `EndOfGameModeWaitSeconds` (the mod's 2 s and the same 10 s) for the -2. A -2, a resignation
or a new game ends both waits. A wait that runs out logs `TODO(chess-checkmate-no-gameover)` or `TODO(chess-exit-game-mode)` once, naming the mod and its flag. The page's tick is registered only
while a wait runs. `ChessEndWatch.ServerExitDelaySeconds` is the client's copy of the mod's delay, which the stand-in uses too; `ChessEndRulesTests` pins the two equal.

**The board** (`GameBoardGrid`). The list box 0x10000174 (256 by 256, eight columns) gets 64 cells from its template 0x10000178 (32 by 32, with the hidden selection mark 0x10000179). Squares are
(file, rank), White on ranks 0 and 1. The cell of a square is `x + 8 * (7 - y)` for team 0 and `(7 - x) + 8 * y` otherwise (Black's view, also before a join). A square with a piece shows its picture,
alpha-blended, from the list box's array 0x10000021 (white pawn, bishop, knight, rook, queen, king, then Black's: `GetPieceDID` 0x004A84C0); an empty square's cell is hidden.

A left press (`HandleMousePresses` 0x004AA9A0) counts only on the player's turn. A piece of the player's team becomes the selection, and the selected square again clears it. Another square tries the
move on the client's rules: a refusal clears the selection and says why ("You cannot attack your own pieces, try again.  It is your turn to move."); an accepted move is promoted when a pawn reached
the last rank, sent (GameAction 0x026B, `DoMove` 0x004A8090), marked on its destination and announced ("Move in progress.", with "  Your opponent is in Check.", or "You have checkmated your
opponent!"). Lifestone's hit test gives a hidden cell no mouse, so a press on an empty square arrives from the list box; the page asks the list box for the cell under the mouse, which is geometric.

**The rules** (`CChessLogic`) are retail's: the piece shapes, the path walk, captures, the pawn's double step and en passant, castling with its refusals (out of check by the last-move flag, through
check, into check, after the king or the rook moved, a piece between), promotion to a queen, check, and the result codes (1 to an empty square, 2 a capture, 3 en passant; bits 0x400 check, 0x800
mate, 0x1000 promotion; refusals -100 to -111, and the server's -1 to -3). Neither retail's rules nor ACE's return -101; it is a text only.

**The buttons** (`ListenToElementMessage` 0x004AADB0). Resign asks "If a game is in progress, resigning will be recorded as your loss. Are you sure you want to resign?" (a confirmation shown at
once) when no question is open. Yes sends the quit (GameAction 0x026A, even with no game, as retail sends it), and a current game ends with the join hint and the end of the game mode
(`RecvNotice_TryToQuitGame` 0x004AB050). Stalemate flips the player's offer and sends it (GameAction 0x026E); without a game it says "You are not currently playing a game." in the spew box. Pass
(0x10000176) is hidden by `PostInit`, as in retail. The close button fires the page's toggle action: the page hides and the game goes on, and the lit indicator opens it again.

**Fixes** (both part of `--retail-ui-glitches`).

- `--retail-chess-rules` (`UiRetailGlitches.ChessRules`) restores three. A move the server refuses is undone on the board only (`UndoMoves` 0x004A8410), so the turn stays the opponent's and every
  next move is "not yours"; Lifestone restores the whole game and clears the selection, which retail leaves on the empty destination. An opponent move the client's rules refuse is dropped
  (`OpponentMove` 0x004AAB90), with the same result; Lifestone applies the server's move by force and logs `TODO(chess-move-disagreement)`. The mate test never tries capturing a checking pawn en
  passant (`IsPlayerInCheckMate` 0x004A9BA0), a false mate; Lifestone's mate is "in check with no legal move".
- `--retail-chess-page` (`UiRetailGlitches.ChessPage`) restores three. A refused join leaves the indicator lit; Lifestone ghosts it. A resign question closed without an answer keeps its id, so Resign
  never asks again (`MiniGameQuitDialogCallback` 0x004A9EF0); Lifestone forgets it. The default state clears the board's selection without drawing (`GotoDefaultState` 0x004AA920), so a selection
  mark shown when a game ends (a piece picked when the opponent resigns, or a sent move's destination) stays until the next join draws the board; Lifestone redraws and the mark goes.

Kept as retail: the hidden Pass button, the quit sent with no game, the question shown with no game, "Its not your turn, please wait for your opponents move." as retail spells it (ACE never
sends -3), and the board drawn from Black's side before a join.

**The server, read in ACE.** The join walks the player to the board (UseRadius 6.5, `Game.SetEphemeralValues`) and answers the first free colour, White then Black, or -1. A board not on the
player's landblock, or a failed walk, gets no answer at all, and the page stays joining until Resign (`TODO(chess-join-unanswered)` at the join's 30 s timeout). The game starts when a second side
joins: another player, or ACE's AI after `chess_ai_start_time` seconds. This server keeps that at -1 (off; a read-only SELECT of `ace_shard.config_properties_double`), so a lone player waits for a
second player. ACE answers a move once its 32 piece creatures (drudges for White, mosswarts for Black) have walked, and drops a move sent out of turn unanswered. `ChessMatch.FinishTurn` never ends a
game on a mate, and the AI's own turn tests the wrong colour: when the AI finds no move, `FinishAiMove` tests the player's colour while the turn is still the AI's, so a mated AI is taken for a
stalemate (Entity/Chess/ChessMatch.cs:438-470; `ChessLogic.AsyncCalculateAiSimpleMove` returns NoMoveResult without moving). A quit while waiting ends with -2, in progress with the other side's win; both sides offering a stalemate end with -1.
Ranks (PropertyInt 181, 1400 by default, factor 50) and game counts (PropertyInt 182, every winner but -2) follow `Finish`.

**The server mod's fill** (`server/mod/Lifestone.ServerMod/ChessEndGuard.cs`, rules in `Core/ChessEndRules.cs`; an ACE gap, not a retail behaviour). A pass in the world loop's DelayManager stage looks at
the online players' matches. A settled position is tested once with ACE's own full mate test (`ChessLogic.InCheckmate(color, true)`), and a mate calls ACE's `ChessMatch.Finish` for the other
colour, which sends GameOver and counts the game and the ranks. Settled (`ChessEndRules.Settled`) means no piece moving, and then either a player to move with ACE's AI idle and no queued action, or
ACE's AI to move before it has moved: waiting to start, or waiting to finish with no move found (ACE's `StartAiMove` works the move at once, so the pass may first see either). A player who leaves a
match with its game count up gets GameOver(0, -2) two seconds later unless a new game has begun; a quit while waiting (ACE's own -2) adds no count and gets none. `LIFESTONE_ACE_CHESS_END=ace`
restores ACE's. The page logs each mate at Info and waits for that GameOver, bounded (above). The deployment (`setup-server.ps1 -ModOnly`) is the lead's.

**The use of a board.** The shell's item use (section 23.16) calls `BeginGame` for result 7: `GamePanels.S24.cs` sets `GameItemUse.BeginGame` to the page's, so a double click on a board
sends no Use (0x0036). A shell with no item use would send a plain Use, which ACE turns into a join the page never hears (`TODO(chess-begin-game-hook)`, logged once by the seam).

**Placeholder (offline only).** The stand-in places weenie 14341 with the world database's Setup and icon (`StandInServer.PlaceChessBoard`) and answers as one board of ACE's `ChessMatch`
(`StandInWorld.Chess.cs`). The player is White. A made-up second player joins as Black, says so in the chat ("Stand-in placeholder: ..."), plays the first legal move in board order and
offers a stalemate when it has no move (`TODO(chess-standin-opponent)`). It plays the server mod's fill too: either side's mate ends the game, and a result is followed by GameOver(0, -2) two seconds
later. It moves no piece creatures and keeps no ranks.

**Checks.** `ChessLogicTests` (the rules, both fixes against retail's behaviour, the legal moves and the forced move), `MiniGameTextTests`, `ChessReducerTests` (the six events and the five actions),
`StandInChessTests` (the stand-in's match), `ChessEndRulesTests` (the server mod's fill), `GameMiniGamePageTests` (20, over the real layout through the shell; its build-time budget test is in the Timing tier), `ChessCodecTests` and `ChessSendTests` (the wire), and the play checks
`PlayChecks.PanelS24.cs` (`chess-*`, on the stand-in) with the review frames `9-mini-games` and `extra/chess-game` (placeholder opponent).
