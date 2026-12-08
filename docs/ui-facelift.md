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

**Waiting for the user:** which mockup direction (A Backline, B Console, C Tolex). Its tokens go into §4.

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

1. The pick, then its tokens as the built-in theme, and the display face (an OFL font) in the atlas.
2. Chrome and widgets: one page frame (header with icon and title, body, hint bar), one list + detail skeleton
   (the split is copied in Gear, Profiles, Studio, Songs, Learn, Reference, Look), tabs, a modal dialog with a red
   destructive action, tooltips, icon buttons, cards, a labelled fact, progress. Motion: one easing helper, screen
   transitions, a "reduce motion" setting, off while stills are taken.
3. The screens, batch by batch, each with a before/after sheet: main menu and seats; songs, picker, details,
   tones; settings (tabs), profiles, gear, details; studio and the pedalboard relit; tuner, tunings, intonation;
   learn, reference, lesson chrome, setup, the pause overlay. `docs/P2-ui-pass.md`'s proposals go in here.
4. Album art from `.psarc` (a DXT1/DXT5 decoder, thumbnails cached, decoded off the main thread).
5. Leftovers: the knob's pointer and scale as `Line` and `Arc` (still rows of dots), the two glyph layout copies
   (`DrawListRenderer`, `TextBatch`), the `WidgetState` table's fixed 128 slots, hard-coded English in
   `ProfilesScreen` and `Gui.KeyName`, a `THIRD-PARTY-NOTICES` file and a Credits page.
6. An ADR amending 0012 once the look is picked.

## 4. The picked direction's tokens

(Empty until the user picks.)

## 5. Not checked

By stills only, on Claude's side: every screen. Not checkable there and not yet tried by the user: how the mouse
feels in text fields and scrollbars, IME composition, the clipboard on Windows and macOS, the Mac's modifier keys,
high-DPI. The mockups cover the main menu, Songs and Settings in three directions; Studio is not mocked.
