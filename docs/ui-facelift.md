# UI face-lift (branch `ui-facelift`)

Everything outside the in-game view (`PlayScreen`): looks, ergonomics, organization. Started 2026-12-08.
The asset backlog for a later, Rocksmith-like look with imagery is `docs/ui-assets.md`.

## 1. Decided by the user (2026-12-08)

- The look now is "dark with depth": layered dark surfaces, gradients, soft shadows, one warm or cool accent, a
  display face for titles, an icon set, album art. Gear (pedals, amps, the guitar) stays drawn in code.
- "Rocksmith-like with imagery" is kept in mind through the asset backlog.
- The theme can be changed live, even with one theme shipped.
- HTML mockups first, then the app.
- Allowed assets: a permissive icon set, CC0 art, CC-BY art with credits, another OFL font.

**Picked: C "Tolex"** (2026-12-08): "by far the best and has the most potential. Background would be easy to
replace with a studio, good colour contrast". Its tokens are §4.

## 2. What is built

| Part | Where | Proof |
| --- | --- | --- |
| A contact sheet of every menu screen, before and after | `scripts/screens.sh <name>`, `scripts/screens.sh sheet <before> <after>` | sheets in `~/.cache/fretbuzz/screens` |
| Scripted keys with modifiers and text | `ScriptedKey` (`FRETBUZZ_KEYS=ctrl+shift+left,text:abc,hold:q`) | the `tunings-search` still |
| Text fields edit as a system's own | `TextBuffer` (the one model), `Gui.TextField`, `IClipboard` | `TextEditingTests` |
| One scrolling rule | `Gui.Scroll.cs` (wheel step, eased view, scrollbar grabbed where it was) | `ScrollTests` |
| Draw list: gradients, shadows, a radius per corner, lines, arcs, parts of pictures, masks | `DrawList`, `DrawListRenderer` | `--gallery --screen drawing` |
| Pictures: PNG and JPEG into textures | `Picture`, `Renderer.CreateTexture` (StbImageSharp) | the icon atlas loads through it |
| Icons | `Icon` (the list), `IconAtlas`, `Gui.Icon`; `scripts/icons.sh` draws `assets/ui/icons.png` from `third_party/lucide` | the gallery's icon page |
| Glyphs for Latin Extended-A and curly quotes | `Font.Ranges` | `Names_beyond_western_europe_and_curly_quotes_have_glyphs` |
| The theme as live data | `Theme` (tokens), `ThemeFile` (JSON), `ThemeLibrary` (folder, reload on save), `MachineSettings.Theme`, Settings → Display | `ThemeTests`, `--gallery --screen loud` |
| Hint bars shared by screens | `NavHints` | |

### Text editing

Click places the caret, a drag selects, a double click takes a word, a triple click everything. Shift with the
arrows, Home and End selects; Ctrl (Alt on a Mac) moves and erases by words; Ctrl+A, C, X, V, Z, Y and Shift+Ctrl+Z
(Cmd on a Mac). Typing replaces the selection. Enter keeps, Escape puts back what was there. Ctrl+F goes to a
screen's search field. A composition (IME) is drawn underlined at the caret.

A deviation from the plan: letters typed on a list do **not** start a search, because letter keys are hotkeys
(G wakes the guitar controls). Ctrl+F does.

### Themes

A theme is one JSON object in `<config>/themes/<name>.json`. It names only the tokens it changes, under `Theme`'s
property names: colours as `"#RRGGBB"` or `"#RRGGBBAA"`, sizes as numbers in layout units (720 = the window's
height), `Seats` a list of colours, `Effects` and `EffectFamilies` objects of colours by effect type and family.
Settings → Display chooses one; "Make a theme file to edit" writes the current theme with every token. The chosen
file is read again when it is saved: what can't be read is left as it was and counted on the Settings screen.
String colours are not a theme's (they follow the colour-blind setting).

A colour literal in `Fretbuzz.Ui`, `App/Screens` or `App/Panels` fails `ThemeTests.Colours_are_the_themes_alone`.

### Proof against `before-ui` (`scripts/prove.sh compare ui-facelift before-ui`)

The dump, the fingering and keyboard listings, the hand checks, the effect hashes and the synth are the same. All
562 stills differ, by 3 to 324 pixels each (median 97): the edges of bold text, because the font atlas was packed
again with the new glyphs. Enlarged side by side the text reads the same. Menu sheets: the same, plus the new Theme
rows in Settings and, in Studio, the speaker's inner cone and the pedals' shadows a shade lighter (two near-equal
literals became one token each).

## 3. Still to do

1. (Done: the pick, its tokens, the display face.)
2. Chrome and widgets. Done: the page header, sections. Open: the list + detail split is still computed in each
   of Gear, Profiles, Studio, Songs, Learn, Reference, Look (`Gui.Split` exists, only Settings uses it); a modal dialog with a red
   destructive action, tooltips, icon buttons, cards, a labelled fact, progress. Motion: one easing helper, screen
   transitions, a "reduce motion" setting, off while stills are taken.
3. The screens, batch by batch, each with a before/after sheet: main menu and seats; songs, picker, details,
   tones; settings (tabs), profiles, gear, details; studio and the pedalboard relit; tuner, tunings, intonation;
   learn, reference, lesson chrome, setup, the pause overlay. `docs/P2-ui-pass.md`'s proposals go in here.
4. (Done, see "Closer to the mockup" below: album art.) Open there: covers for archives of several songs
   (songs.psarc gives none: which picture is whose is in the manifests), covers of other formats (a `cover.jpg`
   beside a Guitar Pro file), covers on the details and pause screens.
5. Leftovers: the two glyph layout copies
   (`DrawListRenderer`, `TextBatch`), the `WidgetState` table's fixed 128 slots, hard-coded English in
   `ProfilesScreen` and `Gui.KeyName`, a `THIRD-PARTY-NOTICES` file and a Credits page.
6. An ADR amending 0012 once the look is picked.

## 4. The look: "Tolex"

Black with cream type, one red accent, square corners, and an amp's cream control panel where the app's name
stands. The built-in theme (`Theme.Dark`) holds it; a theme file can change every value.

| Token | Value | For |
| --- | --- | --- |
| `Background`, `Surface`, `Control`, `Inset` | `#0B0B0B`, `#151515`, `#1C1C1C`, `#060606` | the page, panels, buttons and rows, tracks and text boxes |
| `Border`, `Hairline`, `Bar` | `#454545`, `#2A2A2A`, `#000000` | edges, lines between rows and key caps, the hint bar |
| `Text`, `TextDim`, `TextDisabled` | `#F4EFE3`, `#B0AA9C`, `#5E5A52` | cream type |
| `Accent`, `Selected`, `OnAccent` | `#E0382D`, `#3A1512`, `#FFFFFF` | focus, values, the primary button; behind the chosen row; text on red |
| `Panel`, `PanelShade`, `PanelText` | `#F4EFE3`, `#DDD6C6`, `#141414` | the main menu's strip and the rule under every header |
| `Good`, `Warn`, `Bad` | `#5CD17A`, `#F2A33A`, `#FF6B5E` | states |
| `Radius` | 3 | corners |
| `BodySize`, `SmallSize`, `HeadingSize`, `TitleSize` | 17, 14, 21, 36 | type |
| `DisplayFace`, `DisplayCapitals`, `DisplayTracking` | true, true, 0.04 | titles and headings in Oswald SemiBold, capitals, set wide |
| `HeaderHeight`, `BannerHeight`, `PageMargin`, `ColumnGap` | 60, 76, 28, 24 | the page frame |

Body text stays Noto Sans (the mockup had IBM Plex Sans): the in-game views share the font and their stills.

How things are painted has one home, `Gui.Paint.cs`: a control's box (lit from above, an edge), a framed panel
(shadow, edge), the chosen row (the accent's bar at the left, fading right), `PageHeader` (icon, title, the cream
rule; `Page` is the body below it), `Banner` (the main menu's strip), `Split` (list + detail), `MenuItem`,
`LinkButton`, `NavItem` (a page's sections), `BeginCard`/`EndCard`.

Screens so far: every screen has the header; the main menu is the mockup's (large entries, the lesser ones along
the bottom, players as cards under their colour); Settings shows one section at a time, chosen at the left. Sheets:
`scripts/screens.sh sheet before tolex`.

### Alignment (the user, 2026-12-08: "text alignment is awful in general")

The cause was one number: every line was placed at `centre - 0.62 × size`, which suited Noto Sans by eye and put
Oswald's capitals too high. The rules now, each in one place and tested (`TextAlignmentTests`):

- **Vertical:** `Font.Middle` is where a line's middle is, from the face's own cap height and x-height (capitals:
  half the cap height; mixed text: between the capitals' and the small letters' middles). `Gui.TextTop` is the
  only place text is centred; `TextIn`, the banner, menu entries, chord digits and the tuner's note use it.
- **Baselines:** what stands beside larger type stands on its baseline (a menu entry's description, the rule under
  a word-only button).
- **Set wide:** the room after a word's last letter is not part of its width, so centred titles are centred.
- **Columns:** `RowColumns` gives a row's label and value columns; settings and meters share it.
- **Edges:** a scroll area or a list keeps room for a scrollbar only while it has one, so what fits reaches the
  same right edge as the things around it.
- **The page:** a header's icon and title share the middle of the band above the rule. On the main menu the name,
  the entries and the small row start on one line (`Gui.MenuMargin`), and the status ends at the body's right edge.

Checked in enlarged stills at 100 % and 150 % scale. Left as it is: forms in a centred column start to the right
of the header's title, and the tuner's "Mute the output while tuning" label is cut short in its half-width row.

### Crisp text (the user, 2026-12-08: "the text doesn't look as crisp as on your mockups")

It wasn't: every letter was one 56-pixel picture scaled down to the size shown, so its edges were averages of
neighbouring pixels. The 2D UI now draws letters made at the very size they are shown at (`SizedGlyphs`): a glyph is
rasterized when a size first needs it, kept in an atlas whose texels are the screen's pixels, at three positions
within a pixel so letters keep their distances. Layout is unchanged (the same advances). The 3D views keep the baked
atlas. When the atlas fills (many sizes, after scale or window changes) it starts again on the next frame. No
hinting and no gamma correction: light text on black is a little thinner than a browser draws it.

### Closer to the mockup (the user, 2026-12-08: "there's still differences from the mockup. Including album art and pedalboard work")

- **Album art.** `ISongFormat.Art(path, index)` gives a song's cover as its file holds it; Rocksmith archives give
  the largest `album_art/*.dds`. `Render/Dds.cs` decodes DXT1, DXT3 (alpha read as opaque) and DXT5 behind
  `Picture.Decode`. `App/AlbumArt.cs` keeps the files in `art/` of the configuration (by path and file time; a
  `.none` file marks a song without one), decodes off the UI thread, makes at most 3 textures a frame and keeps 160.
  `Gui.Cover` draws it, or a tile with the artist's initials.
- **Songs.** The count, the search (`Gui.SearchField`: magnifier, placeholder) and "Import songs" are in the header;
  rows are two lines with the cover; the chosen song has its cover, its title in display type and four
  `Gui.Fact` tiles (length, tempo, parts, from). Formats are worded (`format.*`, `ShellContext.FormatName`). A list
  now shows a selection the screen chose (the song played last was off screen before).
- **Widgets.** A `Choice` of at most 5 options that fit shows them side by side, the chosen one lit (a click takes
  the one under it; keys as before). `PageHeader` has a way back for the pointer instead of an icon.
  `TextStyle.Emphasis` is body in bold. `BeginGroup`/`EndGroup`: setting rows in one card, parted by hairlines
  (the audio settings' "Device" and "Levels"; the other sections still have boxed rows).
- **Pedalboard.** Knobs: the scale is two arcs, the cap has a shadow and a lit face, the pointer is a line.
  Switches, enclosures (gradient, edge, top light, screws) and cables have shadows.
- **Still different from the mockup:** sort as chips and "Show" as a dropdown, the tuning pill in a row, part
  rows with a player's colour bar, the big PLAY button, descriptions under setting labels, the status as a pill in
  the header, setup and details in the settings' navigation, the seat card (name in display type, instrument and
  tone as tiles, a segmented meter, a dashed "Add a player"). The amp, cab and guitar drawings are not relit.

### After the user's look (2026-12-08)

- "Studio looks pretty good now, with the exception of the instrument and the output, maybe just get rid of them
  for good": the drawn guitar and speaker are gone (their theme tokens and texts too); the cable comes in at the
  board's left edge and leaves at its right.
- "The little subtitles next to the main button could be a bit more faint and only highlight when hovered": a menu
  entry's note rests between the disabled and the dim colour and lights with its entry.
- "The who plays section is a bit too bulky": a seat is one flat card (`BeginCard(flat: true)`): "Seat n" and a
  small Remove on one line, then Player, Instrument, Tone and the level as rows parted by hairlines.
- "An accessibility problem regarding contrast in some places" (the tuner): strings at rest show 75 % of their
  colour (were 35 %), pegs have full-colour rings and cream names, frets and the needle's scale are the dim text
  colour (were the disabled one), inlays and the idle strobe are the border grey, the idle readout is dim, not
  disabled. A switch that is off has an edge, and its label takes the row's width ("Mute the output while tuning"
  was cut). No measured contrast ratios yet: a test over the theme's pairs would be the next step.

## 5. Not checked

By stills only, on Claude's side: every screen. Album art: seen in the Songs still only (Rocksmith archives of one
song); the background loading, the 160-texture limit and scrolling through the library were not run by hand.
The segmented choice's clicks and the header's back button were not clicked. Not checkable there and not yet tried by the user: how the mouse
feels in text fields and scrollbars, IME composition, the clipboard on Windows and macOS, the Mac's modifier keys,
high-DPI. The mockups cover the main menu, Songs and Settings in three directions; Studio is not mocked.
