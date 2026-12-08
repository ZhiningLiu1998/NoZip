# No design standard

NoPlayer and NoZip share one visual standard. Its values live in
`src/<App>.App/Styles/NoFoundation.axaml`, which is identical in both repositories; this file
explains them. Each app keeps its own layout and the components only it has.

The standard uses the NoTools design language (`design/apple/spec.md`, Windows values): one accent,
each app's own from the hue of its logo, muted status colours, one surface per window, solid or one even
glass that keeps text readable over any desktop, and every general preference in one Settings flyout. The values are copied, not shared at run time; the apps depend on
nothing outside their own package.

## Using it

- Add `<StyleInclude Source="/Styles/NoFoundation.axaml" />` as the first entry of
  `Application.Styles`. It loads `FluentTheme` with the NoTools palette, so the app does not load
  Fluent itself.
- Read theme brushes (the Light and Dark keys below) with `DynamicResource`, so they follow the
  theme and live changes. A `StaticResource` to one of them from window or control markup does not
  resolve at load; inside a `Light` or `Dark` dictionary, a `StaticResource` alias to a theme key
  resolves for that theme, as the shared menu aliases and NoPlayer's slider aliases do. Sizes,
  radii, geometry, the fixed accent brushes, `FocusRing` and app-only fixed brushes can use
  `StaticResource`.
- The accent is the one theme value the apps do not share: each keeps its colours in
  `src/<App>.App/Styles/NoBrand.axaml`, which `NoFoundation.axaml` includes and reads (see "Color").
- Values only one app needs stay in that app, named for their role (for example NoPlayer's
  `SurfaceContentBrush` and NoZip's `ScrimBrush`).
- The glass window backdrop is `src/<App>.App/Appearance/WindowBackdrop.cs` (namespace
  `No.Appearance`), also identical in both repositories; see "Window backdrop". So is `Appearance/AppSettings.cs`, the settings file the glass
  and icon choices share, the icon styles and the loader of each app's icons; see "App icons".
- To change the standard, edit both copies of the shared files and this document the same way, then
  render both apps.

## Roles

| | NoPlayer | NoZip |
| --- | --- | --- |
| Theme | Dark only; a video plays on black | Follows the Windows light or dark setting, including live changes; the title bar follows |
| Layout | Brand row, then video above a control bar that never covers it; play is centered on the window | Brand row, toolbar, file list, status banner, and a footer of two rows: where the output goes, with the option that changes it, then the summary with the actions, which a running task's progress and Cancel replace. New archive shows the items to add in the list area, and Save as, Advanced and Create in the footer; Close (Esc) returns to the open archive. |
| Small windows | Narrow below 600 px; mini player that stays on top | Compact below 640 px; minimum 480 × 380 |

## Color

| Key | Light | Dark | Use |
| --- | --- | --- | --- |
| `SurfaceBaseBrush` | `#F2F2F2` | `#1E1E1E` | The one surface: the window under everything it shows, solid or under the glass; menus, flyouts, tooltips, cards, the drop layer and dialogs |
| `SeparatorBrush` | `#14000000` | `#18FFFFFF` | 1 px hairlines: NoZip's column header line and the list's lower edge; menu groups; the drawn window frame |
| `OverlayEdgeBrush` | `#33000000` | `#29FFFFFF` | The one edge of menus, flyouts, tooltips and in-window cards |
| `TextPrimaryBrush` | `#1C1C1E` | `#F2F2F7` | Text and glyphs |
| `TextSecondaryBrush` | `#6C6C70` | `#A1A1A6` | Captions, counts and glyphs on content, cards and flyouts |
| `ChromeSecondaryBrush` | `#4A4A4E` | `#AEAEB3` | Secondary text and glyphs on chrome, glass or not; icon buttons at rest; field placeholders |
| `TextTertiaryBrush` | `#9B9BA0` | `#76767B` | Inactive window titles only |
| `FillHoverBrush` | `#0F1C1C1E` | `#0FF2F2F7` | Hover, 6 % of the text colour |
| `FillPressedBrush` | `#0A1C1C1E` | `#0AF2F2F7` | Pressed, 4 % of the text colour, lighter than hover |
| `FillSelectedBrush` | `#141C1C1E` | `#1AF2F2F7` | Keycaps |
| `ControlFillBrush` | `#1A1C1C1E` | `#1AF2F2F7` | A field that has focus, and a card's field, such as NoZip's password: the text colour over the surface, no outline |
| `SelectionBrush` | `AccentBrush` at 32 % | `AccentBrush` at 34 % | Selected rows, icon toggles that are on, the chosen segment, drop targets; on the solid surface NoPlayer `#C4BED4` and `#504C60`, NoZip `#CFBEA5` and `#5B4C3B` |
| `AccentBrush` | NoPlayer `#615193`, NoZip `#845002` | NoPlayer `#B0A4DF`, NoZip `#D2A473` | The one accent: primary button, selected text in fields, switches that are on, slider and progress fills, focus ring, text actions, checkmarks, toggled glyphs, folders, the current item |
| `OnAccentBrush` | `#FFFFFF` | `#141414` | Text and thumbs on the accent |
| `DangerBrush` | `#A14A46` | `#D98A86` | Error glyphs and messages |
| `SuccessBrush` | `#3F7A5A` | `#7FB08F` | Success glyph |
| `TrackBrush`, `ThumbBrush` | `#C6C6C6`, `#FFFFFF` | `#4E4E4E`, `#E6E6E6` | Slider, progress and switch tracks; slider and switch thumbs |

Color marks state, errors and the one primary action of a view; everything else is neutral. Status
colours are glyphs and short text, never backgrounds. The accent takes the hue of the
app's logo, NoPlayer's violet and NoZip's amber, at the OKLCH lightness of the graphite accent it
replaced (`#4A6076` / `#9AB0C4`, L 0.48 and 0.75; chroma 0.105 and 0.085), so the apps differ only in
hue and every contrast stays as it was. Contrast, as in NoTools: text on the selection 9.52 light and
7.52 dark in NoPlayer, 9.44 and 7.48 in NoZip; the accent with its foreground 6.76 and 8.09 in NoPlayer,
6.71 and 8.16 in NoZip; secondary text on content 4.67 and 6.48. The primary button is 88 % opaque under
the pointer. Every fill is the text colour, or for the selection the accent, laid over the surface, so
over the glass it is the surface's own material. The control fill, which only fields take, stands
1.22:1 (light) and 1.34:1 (dark) from the solid surface; text on it keeps at least 12.4:1 and 11.1:1
there, and the chrome secondary tone of placeholders 5.6:1.

## Type

- Font: `Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Yu Gothic UI, Malgun Gothic,
  Microsoft JhengHei UI, Noto Sans SC` (`ContentControlThemeFontFamily`, also set on every window).
  Windows 10 has no Segoe UI Variable and uses Segoe UI. Characters a font lacks fall back to the next
  one, so file names in other scripts do not show missing glyphs; Microsoft YaHei UI comes first among
  the CJK fonts and also draws Japanese kana and kanji. Chinese names were checked on Windows.
- Sizes: `CaptionFontSize` 12 for captions, times, column headers, keycaps and menu section titles;
  `BodyFontSize` 14 for text, controls, menus and titles; `BrandFontSize` 15 for the app name in the
  brand row only. Titles are SemiBold at the body size; the size and position carry the hierarchy,
  not extra weight.
- Weights: Regular and SemiBold only. Sentence case; an ellipsis marks a command that asks for more
  input. Metadata stands in columns (NoZip's footer parts are an em space apart), never joined
  by `·` or `•`.

## Spacing, shape and size

- Spacing on a 4 px grid (4, 8, 12, 16, 24, 32). A main window's content edge is 16 px from the
  window's edge, 12 px in small windows. The first and last visible marks of every band and row lie on
  it: a filled control by its fill, a transparent one by its glyph or text, with the hover shape
  reaching past (6 px for icon buttons, 4 px for small ones, 10 px for push buttons, 8 px for rows).
  Dialogs are 24 px inside on
  every side, with 16 px between blocks and 24 px above the buttons at the end. A few insets are set
  so text lines up with a glyph edge, such as 10 px between a 20 px icon and its text.
- No visible right angle: every shape that stands on its own is rounded. `ControlCornerRadius` 7
  for buttons, fields, header cells and tooltips; `OverlayCornerRadius` 10 for menus,
  flyouts, in-window dialog cards and the drop tint, with a 4 px inset and
  `ItemCornerRadius` 6 for the items inside, so the corners stay concentric; `ItemCornerRadius` 6 also
  for list rows: NoPlayer's playlist and NoZip's file list; `SwatchCornerRadius` 12 for the 40 px icon
  swatches only; `CompactCornerRadius` 5 for the small buttons inside fields and the choices of a segmented control;
  4 for keycaps and check boxes; half the thickness (a pill) for switch, slider and progress tracks and
  scroll bar thumbs and tracks; 8 for the window outline on Windows. NoPlayer's play, previous and
  next buttons are round. The liquid style rounds the controls fully instead (`CapsuleCornerRadius`):
  push, primary and text buttons, fields and the buttons inside them, segments, and NoZip's path and
  Advanced buttons are capsules, square icon buttons circles, and the focus ring follows
  (`CapsuleFocusRing`); rows, header cells, swatches, overlays and the window keep their radii. The
  shapes follow the style alone, with or without the glass.
- One surface: the brand row, toolbar, list, banners, footer, control bar, playlist and NoPlayer's empty
  video area have no fill or edge of their own. The window's background lies under all of them, and
  alignment, space and type tell them apart; only the media picture, overlays and state fills differ
  from it. Lines are few: under NoZip's column header; one at the list's lower edge, over the banner
  while it shows and otherwise over the footer; and between menu groups. NoPlayer draws none: its
  playlist's title row is not a column header, and the playlist meets the full-width control bar over
  part of its width only.
- No fill on a control at rest, except the primary button, the selection (which icon toggles that are
  on also take), a field that has focus or that a card asks for, and slider, progress and switch tracks.
  Push, choice and icon buttons, menu items, header cells, and NoZip's search and path fields are their
  glyph or text until the pointer is over them or presses them.
- One edge per shape, and none on a control at rest. A menu, flyout, tooltip or in-window card is the
  opaque surface with one `OverlayEdgeBrush` edge, deeper than a separator so it still shows where it
  ends over the same surface, without a shadow. A field with a fill is that fill; the other lines are
  a focused field's accent edge, the keyboard focus ring, separators and an unchecked check box.
  Nothing is framed twice: no card inside a card and no plate under a preview.
- Straight on purpose: the full-width lines of NoZip's list, its column header and lower edge; the
  media picture, which is never cropped; rows cut by a scroll edge; system-owned UI such as file pickers and native
  caption buttons; and windows that are maximized or full screen, whose edges are the screen's.
- Window outline (`Appearance/WindowCorners.cs`; each window calls `WindowCorners.Attach` in its
  constructor). macOS rounds titled windows itself. On Windows 11 with a hardware graphics adapter
  the app requests rounded corners and Windows draws them with its shadow and native title bar.
  Elsewhere on Windows (Windows 10, software rendering) the app draws the frame: radius 8 with a
  `SeparatorBrush` hairline, and a 32 px title bar with the window icon, the title in
  `CaptionFontSize` (a main window leaves both to its brand row; NoPlayer shows the open file's
  name there) and 46 px minimize, maximize and close buttons with 1.5 px glyphs. Hover and press
  fill a rounded shape inset 4 px, red for Close, while the whole button takes the pointer; an
  inactive window dims its title and glyphs; F1 and dialogs show only Close. The window keeps
  its native styles, and the title bar and buttons answer Windows' hit test as the caption and as
  minimize, maximize and close; in a restored window Close is handled by the app below the top
  resize rows, so its hover, press and click have no seam. Like a native window, it resizes from its
  visible edge, the hairline, and from transparent strips just outside the left, right and bottom
  edges, so content up to the frame keeps the pointer; the top edge resizes from the frame's top
  rows. Dragging, double-click, snapping, Win+Arrow,
  Alt+Space, resizing from every edge and the taskbar behave as usual, and Windows 11 shows snap
  layouts. Maximized and full-screen windows are flush with the screen, and full screen has no
  title bar. A window region is not used: it turns off the frame Windows draws, and Avalonia's
  composited windows cannot paint a caption in its place.
- Icon buttons 32 px, small icon buttons 28 px, both with 20 px icons. Push and primary buttons 32 px
  high; push buttons as wide as their content with 10 px side padding, primary buttons at least 80 px
  wide with 16 px. Text actions 28 px high. List rows 32 px, menu
  items 28 px, settings rows at least 36 px with a 38 × 22 switch, a 26 px segmented control or a 112 px slider
  and its 30 px reading; the icon row under Advanced is 48.
- Brand row, as in NoTools: the main window's first line, under the title bar and never on the
  line of the window buttons or traffic lights. It holds the app's own icon (`Image.brand`, 22 px,
  the frame of the window's `.ico` drawn for that size at the window's scaling) and its name (`TextBlock.brand`, `BrandFontSize` SemiBold) 8 px
  apart, on a line of `BrandRowHeight` 38 px, and nothing else; it moves the window, and a double
  click maximizes or restores it. The window carries the `brandRow` class: a title bar the app
  draws keeps its drag area and window buttons, and in NoPlayer the open file's name alone, so
  the app name is not shown twice; a native title bar (Windows 11, macOS) keeps the system's
  window title, a platform difference. `Window.Title` and `Icon` still name the window to the
  system. In both apps the icon lies on the content edge, as the outer glyphs of the banners and
  NoPlayer's control bar and the first button of NoZip's toolbar, by its fill while Open is the
  primary action and otherwise by its glyph: 16 px, 12 in small windows.

## App icons

Each app has three icons, chosen in Settings: Simple (the default), Dot and Pixel. They change only the
icon; the interface keeps the simple design. Each is one ICO in `Assets/AppIcons/<app>-<style>.ico`
(`simple`, `dot`, `pixel`) with frames 16, 20, 22, 24, 28, 30, 32, 33, 36, 40, 44, 48, 64 and 256,
generated by `Assets/AppIcons/render.js` from `Assets/AppIcons/windows/<app>-<style>.svg` and never
drawn at run time. The brand SVGs beside it set the glyph, its colours and the three styles on a tile;
the Windows sources draw the glyph alone, as large as common Windows apps draw theirs: scaled to the
Windows 11 app icon keylines (on a 48 grid, circle 48, square 42, landscape 48 × 36), so NoPlayer's
circle is 48 of 48 and its Dot and Pixel triangles 44, and NoZip's box 42 wide. Simple fills the
details the tile showed through in white, and its gradient runs from the brand colour to the same
hue at OKLCH lightness 0.56, so it keeps an outline on light backgrounds; above 48 px it keeps the
brand's edge and highlight and casts no shadow. Dot's black dots and Pixel's white lines lie on the
glyph's own white or black body, its outline grown by a pixel at 16 px, so each reads on light and
dark backgrounds. Up to 48 px each frame is fitted to its pixel grid, and Simple is drawn from
`windows/<app>-simple-small.svg`, without edge and highlight. The Windows sources choose the fitting
with `data-fit`: `edges` (Simple) keeps the outer edges symmetric, a ring or margin along them equally
wide and a pill's two round ends alike; `pixels` (Dot, Pixel) also draws without anti-aliasing, so each
pixel has one colour and mirrored shapes match pixel for pixel, joins the dots into one-pixel lines,
fills the cells between them, keeps the handle's three dots (`data-join="none"`) whole-pixel squares a
pixel clear of the others and, with `data-outline`, the glyph's outline whole. Windows takes
an exact size first and otherwise scales the next larger one down, so 30 and 36 are the taskbar at
125 and 150 %. The window takes the ICO, so Windows picks the frame for the title bar, Alt+Tab and the
taskbar. The brand row
(22: 22, 28, 33 and 44 px at 100 to 200 %), the swatches (32: 32, 40, 48, 64), the update window's 40 px
icon and an app-drawn title bar's 16 px icon show the frame drawn for their size at the window's
scaling (`AppIconAssets.GetBitmap`), again when the window moves to a screen with another scaling,
instead of scaling the 256 frame down. A choice
applies at once to the window, the taskbar and the brand row, and dialogs opened afterwards. The
executable keeps the Simple icon, so Explorer and pinned shortcuts show Simple whatever is chosen.

## Icons

Each app's `Controls/Icon.cs` (the same code) strokes `Data` at 1.5 px with round caps and joins
and fills `FillData` without an outline, scaled from `DesignSize` (default 20). Glyphs are drawn
on a 20-unit grid, so one unit is one pixel at 100 %: straight strokes sit on n.25 or n.75, and
filled shapes keep their straight edges on whole units where the shape allows. Smaller marks use their own grid at their own size (16, 14, 12).
`IconInfo`, `IconError`, `IconClose` and `IconSettings` (the NoTools gear) are shared; a meaning that
already has a glyph reuses it.

## States

| State | Look |
| --- | --- |
| Hover, pressed | `FillHoverBrush`, `FillPressedBrush`, push buttons included; a field with a fill keeps it |
| Selected row | `SelectionBrush`, also under the pointer; hover never covers the selection |
| Toggled icon button | `SelectionBrush`, also under the pointer and while pressed, with the glyph in `AccentBrush` (`GlassAccentBrush` on glass) |
| Field | A card's field `ControlFillBrush`; NoZip's search and path fields (`TextBox.field.bare`) none at rest and `FillHoverBrush` under the pointer; with focus `ControlFillBrush` and a 1 px `AccentBrush` edge; selected text `OnAccentBrush` on `AccentBrush` |
| Switch | Track `TrackBrush` with a `ThumbBrush` thumb; on: `AccentBrush` track, `OnAccentBrush` thumb |
| Segmented control | No track; the choices take hover and press, and the chosen one `SelectionBrush` |
| Slider | 4 px `TrackBrush` pill with the value in `AccentBrush`; 12 px thumb, `AccentBrush` in light, `ThumbBrush` in dark |
| Disabled | The resting look at 40 % opacity; a label beside a disabled field dims with it |
| Primary button | `AccentBrush` with `OnAccentBrush` text |

Shared classes: `Button.icon` and `ToggleButton.icon` (with `Button.icon.small`), `Button.push`,
`Button.primary`, `Button.link`, `Button.row`, the `NoSwitchRow`, `NoDisclosureRow`, `NoIconChoice` and
`NoSegment` themes (rows carry the `row` class), `Border.segments`, `Grid.settingRow`, `Slider.setting`,
`TextBlock.reading`, `Ellipse.badge`, and the `settings` flyout presenter class.

## Keyboard focus

`FocusRing` is a 2 px `AccentBrush` ring 1 px outside the control with radius + 3 (10 for the
7 px controls; `ItemFocusRing`, 9, for the rows of a flyout, which carry the `row` class), not
clipped by the parent. It is set for `Button`, `ToggleButton`, `ListBoxItem`, `CheckBox` and
`Slider`, and Avalonia shows it only after keyboard navigation, never after a click. A row whose
highlight is inset makes the highlight its own bounds, so the ring follows it. NoPlayer's round
transport buttons use the same ring with radius 21 and 25. A text field has no ring: its 1 px accent
edge shows focus however it was focused, since that is where typing goes.

## Feedback

A banner is one row on the window's surface, without a fill, frame or radius: a 20 px status glyph, the
message (14 px, wraps), an optional text action (`Button.link`) and a dismiss button
(`Button.icon.small` with `IconClose`). The glyph carries the kind. NoZip's banner, under the list,
takes the list's lower edge while it shows; NoPlayer's, above the video, has no line.

| Kind | Glyph | Used for |
| --- | --- | --- |
| Info | `IconInfo`, `TextSecondaryBrush` | Confirmations and outcomes that are neither success nor failure, such as an extraction that wrote no files |
| Success | NoZip's check in a circle, `SuccessBrush` | Work that completed and wrote files, or a test that found no errors |
| Error | `IconError`, `DangerBrush` | Failures; the banner stays until it is dismissed or replaced |

An empty view says so in one line of `TextSecondaryBrush` text, without a large glyph, a frame or a
second line: NoZip shows “Drop an archive to open it”, “No results” or “This folder is empty”. A drop
target takes `SelectionBrush` without an outline: NoZip's list, covered by the opaque surface, 8 px
inside its edge with radius 10; NoPlayer's playlist as a whole.

NoPlayer shows banners above the video and closes info banners after a few seconds; NoZip
shows them below the list. A one-click destructive action offers Undo in its banner.

## Menus and tooltips

The opaque surface with an `OverlayEdgeBrush` outline, never glass: menus and flyouts have
radius 10 and a 4 px inset, 28 px items with radius 6 and hairline separators; tooltips have radius 7.
Avalonia draws a pop-up in a window of its own that ends at the menu's edge, so pop-ups carry no
shadow. NoZip's in-window password and replace cards have the same one edge and no shadow either; they
lie on `ScrimBrush` while they cover an open archive or a new one, and on their own while the window
shows nothing else. Disabled
menu items are shown at 40 %. NoPlayer marks the current choice with an `AccentBrush` checkmark and
shows dimmed section titles.

## Settings

Every general preference sits in one Settings flyout behind `Button.icon` `SettingsButton` with
`IconSettings`. The flyout uses the `settings` presenter class and holds rows 260 px wide; groups are
12 px apart, without titles. Every row's content starts and ends 8 px inside the row, 13 px inside the
flyout's edge: the label, and at the end the segments, the reading, the last swatch's edge, a key or a
state. Opening it moves focus to the first row that can take it; Esc, a click
outside or the button again closes it. A row that a system setting disables keeps its place at 40 %,
and one line of `CaptionFontSize` `TextSecondaryBrush` text under it says why.

| | NoPlayer | NoZip |
| --- | --- | --- |
| Place | Start of the control row, so it fits every window width; the flyout opens upward | End of the toolbar; the flyout opens downward |
| Rows | Glass, Strength; then Keyboard shortcuts (F1), Updates, Advanced | Glass, Strength; then Updates, Advanced |
| Hidden | In the mini player and in full screen (G and F1 still work); Updates without an update service | Updates without an update service; Settings itself stays |

Glass is a `Grid.settingRow` with a `Border.segments` of two `NoSegment` radio buttons, Frosted and Liquid:
a click or Space chooses, the arrow keys move and choose, and Tab enters at the chosen one, which also
takes focus when Settings opens. Strength is a `Grid.settingRow` with a `Slider.setting` from 0 to 100
and its `TextBlock.reading`, the number or Off at 0; the whole row dims to 40 % while the glass is ruled
out, and the reason line under it says why. Both are described under "Window backdrop". Updates is a
`Button.row` with its state at the end in `CaptionFontSize` `TextSecondaryBrush` and an `Ellipse.badge`
while an update waits; the gear then carries the same dot at its top right. A click or Enter closes
Settings and opens the update window, which the update view owns.

Advanced is the last row: a `NoDisclosureRow` toggle with a chevron at its end, collapsed each time
Settings opens. Expanded, it shows one row, as tall as its swatches with 4 px above and below: the
label Icon and three `NoIconChoice` swatches, Simple, Dot and Pixel, 4 px apart. A swatch is 40 × 40
with radius 12 and the 32 px icon; the chosen one has a 2 px `AccentBrush` ring inside its edge, and
the pointer adds `FillHoverBrush`. Each swatch's name is its tooltip and accessible name; nothing is
written under them. Tab enters the swatches at the chosen one, arrow keys move and choose, wrapping
at the ends, and Space or Enter choose; a click chooses. Keyboard focus shows the 2 px ring 1 px
outside the swatch, radius 15. A choice applies at once and is saved; when the save fails, the
previous icon stays and one `CaptionFontSize` `DangerBrush` line under the row says so until a save
succeeds. Keys typed in Settings go to its rows, never to the player's shortcuts.

## Window backdrop

An optional glass shows the blurred windows and desktop behind a main window. It uses the system
compositor through Avalonia's window transparency: acrylic on Windows 11 (build 22000 and later) and
the behind-window effect view on macOS. There is no blur inside the app, no refraction, no screen
capture and no animation; dialogs stay opaque.

- On Windows 11 Avalonia 11.3.23 draws its acrylic as a Gaussian blur, standard deviation 30, of what
  lies behind the window, with no tint or luminosity layer of its own; NoDesk and NoGames show the
  system's acrylic (`DWMSBT_TRANSIENTWINDOW`), which has them. The desktop right under the window can
  be anything from black to white, so the app's own layer keeps the text readable. The structure is
  NoDesk's and NoGames' one, with a value of its own (the table below).
- One layer: while the glass shows, the window's background is one even `GlassBaseBrush` layer, and
  nothing else changes. The regions stay transparent, and fills, the selection and lines sit on the
  layer as on the solid surface. A video keeps its black; menus, flyouts, tooltips, cards, the drop
  layer and dialogs stay opaque.
- Frosted and liquid share this layer, the structure and the lines; the liquid style differs in its
  shapes only (see "Spacing, shape and size"). It does not bend light the way macOS 26's Liquid Glass
  does.
- Strength runs from 0, no glass, to 100, the default. The layer goes from the opaque surface at 0 to its
  value at 100, mixed premultiplied, so the share of the desktop grows evenly with the strength: at 100
  it lets 32 % of the desktop through in light and 30 % in dark.
- Readability: over a black or a white desktop right under it, at every strength, the layer keeps
  ordinary text, primary or secondary, at 4.5:1 or more, also on a field's fill, and accent text too;
  icons, status glyphs, and accent glyphs on the selection such as a toggled button's, at 3:1 or more.
  While the glass shows, the window holds its own `ChromeSecondaryBrush`, `TextSecondaryBrush`,
  `GlassAccentBrush`, `DangerBrush` and `SuccessBrush`, moved toward `TextPrimaryBrush` just enough for
  that, and a secondary tone at most 60 % of the way, so captions and placeholders still read as
  secondary; without the glass they are removed and the theme's brushes apply. The layer's 68 % in light
  is the least that keeps secondary text readable, and its 70 % in dark the least that keeps a field's
  placeholder.
- `WindowBackdrop.Attach(window, opaqueBackgroundKey, settings, policy)` in the window constructor
  requests the blur and adds the `glass` class to the window only when the strength is above 0 and the
  platform reports a blur level; the `liquid` class follows the style alone, and `ShareStyle(window)`
  gives it to a window the main one opens, such as Updates or NoPlayer's shortcuts. Styles under
  `:is(Window).glass` switch accent text and glyphs to `GlassAccentBrush`, and those under
  `:is(Window).liquid` the controls to capsules; a property they replace must be set by a style, not
  locally.
- Without glass the window is exactly the opaque design, in either style. That covers strength 0, full
  screen, high contrast, Windows transparency effects turned off or macOS Reduce transparency turned
  on, energy saver or Low Power Mode, a remote session, Windows 10, and any platform that does not
  report a blur. On Windows it also covers a window shown by a software adapter. The adapter that
  drives the window's monitor decides, so a hardware GPU without outputs does not count, and the
  Microsoft Basic Render Driver (`0x1414:0x8C`) counts as software whatever its flags; there
  Avalonia still reports acrylic, but nothing behind the window shows. When the adapters cannot be
  read, or none drives the monitor, the capability is unknown and the glass stays off as well. The
  adapters and their monitors are read once per process: moving the window to a monitor of another
  adapter applies at the next activation, and a newly connected monitor or adapter after a restart.
  A hardware adapter only allows the request; it does not guarantee that the glass is visible or how
  much it costs. Turning it off removes the native effect (`Transparent` on Windows, `None` on macOS),
  and the fallback background is the theme surface, never white.
- The controls are the Glass and Strength rows in Settings (`GlassFrostedChoice`, `GlassLiquidChoice`,
  `GlassStrengthSlider`, `GlassStrengthReading`), with `FrostedGlassReason` and `GlassSaveError` under
  them; `BindControls(frosted, liquid, strength, reading, reason, saveError)` gives them their names,
  state and text. The slider shows a strength at once while it moves and keeps it when a drag ends,
  0.6 s after the last key or click on the track, when Settings closes, or when the window closes.
  While a system setting or the platform rules the glass out, the strength is disabled and the reason
  line, and the slider's help text for assistive technology, say why; the style stays available,
  since the liquid shapes need no blur. Unlike the NoTools spec, which follows the system setting only,
  the apps keep both choices so a saved one is never lost. NoPlayer's G turns the glass off and back on
  at the last strength kept (`Preferred`). The older switch (`BindSwitch`) keeps its behaviour.
- Saving. Each app saves in `%LOCALAPPDATA%\<App>\settings.json`, only when a choice changes:
  `glassIntensity` (a whole number from 0 to 100) together with `frostedGlass` (whether it is above 0,
  which earlier versions read), and `glassStyle` (`frosted` or `liquid`). On load nothing is written:
  a saved `glassIntensity` wins; without it an earlier `frostedGlass` of false reads as 0, and anything
  else, including a new user, as 100; a missing or unknown `glassStyle` reads as frosted. Values that
  cannot be used are left as they are. When a save fails, the saved strength or style shows again and
  one `CaptionFontSize` `DangerBrush` line, "Couldn't save the glass setting", stays until a save
  succeeds. The icon choice is the `iconStyle` key of the same file (`simple`, `dot` or `pixel`;
  anything else reads as `simple` and is left as it is). Saving one key keeps the others. While that
  file does not exist, the app reads the file of its earlier names, `LarryPlayer` then `ClearPlayer`
  (NoZip: `LarryZip` then `ClearArchive`): the first that exists counts, even when it cannot be read,
  and none of them is ever changed or deleted. The first save starts from that file's keys, so a
  choice saved under an earlier name is kept.
- System settings are read at start, on activation, on theme or contrast changes and, on Windows, on
  settings, power-saving and session messages; macOS picks up changes at the next activation. The
  native effect is requested only while the window is shown and not full screen; showing it again
  requests the effect with the saved choice, a minimized window keeps its request, and a closed window
  reads no more settings. The controls update only when the state changes.

| Key, at strength 100 | Light | Dark |
| --- | --- | --- |
| `GlassBaseBrush` | `#ADF9F9FB` (68 %) | `#B3000000` (70 %) |
| `GlassAccentBrush` | `AccentBrush`, deepened on the layer and its plate when needed | the same |

The worst cases, with a black or a white desktop right under the window and alpha compositing in sRGB;
at 0 the window is opaque:

| Worst case | Light 0 | 50 | 100 | Dark 0 | 50 | 100 |
| --- | --- | --- | --- | --- | --- | --- |
| Primary text on the surface | 15.20 | 10.81 | 7.25 | 14.94 | 10.99 | 7.70 |
| Primary text on a field, or on a control under the pointer or pressed | 12.41 | 8.96 | 6.13 | 11.16 | 8.19 | 5.90 |
| Secondary text and resting icons | 4.67 | 4.80 | 4.68 | 6.48 | 4.77 | 4.59 |
| Placeholders on a field | 6.43 | 4.60 | 4.61 | 5.63 | 4.62 | 4.59 |
| Accent text and folder glyphs | 5.99 | 5.26 | 5.22 | 7.32 | 6.08 | 5.90 |
| Accent glyphs on the selection: selected folders, the current item, toggled buttons | 3.69 | 3.51 | 3.77 | 3.63 | 3.24 | 3.58 |
| Primary text on the selection | 9.44 | 7.16 | 5.22 | 7.48 | 5.87 | 4.73 |
| Error and success glyphs | 4.53 | 3.22 | 3.15 | 6.30 | 4.63 | 3.24 |

At 100 the chrome secondary tone becomes `#313134` in light and `#D7D7DC` in dark, `TextSecondaryBrush`
`#3C3C3F` and `#BDBDC2`, and in light `DangerBrush` `#86413E` and `SuccessBrush` `#345E48`; the dark
status colours keep theirs.

## Small windows

Small windows reduce spacing and hide secondary controls before anything else; every function stays
reachable through a visible control or a shortcut, and Settings stays visible at every normal window
size. NoPlayer below 600 px uses 12 px edges and 28 px option buttons and hides the volume slider;
the mini player hides the brand row, Settings, speed, audio and subtitles, and playlist (their keys
still work), and full screen hides the brand row as well. NoZip below 640 px hides the packed and
modified columns, shortens the path, and shortens the overwrite option to Overwrite, with the rest in
its tooltip. It also shows only the icons of New archive, Add files and Add folder, hides Test (Ctrl+T
and the list menu still test), and folds the labels of a new archive's Format and Compression into
their tooltips; the footer keeps its two rows at every width.
