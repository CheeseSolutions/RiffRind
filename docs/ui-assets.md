# UI assets: what ships, and the backlog for a look with imagery

Rules (CLAUDE.md): code dependencies are permissive only; fonts may be SIL OFL; art and icons may be CC0 or CC-BY
with credits (user's decision, 2026-12-08). No real brand logos or trade dress. A candidate is **verified** only
when its licence page was read and its link is recorded here; nothing unverified is downloaded into the repository.

## Shipped

| Asset | Used for | Source | Licence | Where |
| --- | --- | --- | --- | --- |
| Lucide icons, 66 of them | every icon of the menus | lucide.dev, npm `lucide-static` 1.89.0 | ISC (parts MIT, from Feather) | `third_party/lucide`, drawn into `assets/ui/icons.png` |
| Noto Sans, Noto Sans Math | all text, symbols | see `third_party/README.md` | SIL OFL | `third_party/fonts` |
| Oswald SemiBold | titles and headings of the menus | github.com/googlefonts/OswaldFont | SIL OFL | `third_party/fonts` |
| The cheese-pick logo | the main menu's banner, the window's icon, the installers' icons | `packaging/icon/icon.svg` (the suite's artist) | ours | `assets/ui/logo.png`, drawn by `scripts/logo.sh` |
| Bravura (Steinberg) | the keyboard's staff: clefs, noteheads, rests, accidentals (SMuFL) | github.com/steinbergmedia/bravura | SIL OFL (Reserved Font Name "Bravura") | `third_party/fonts` |

## Backlog (nothing here is downloaded; candidates are unverified until marked)

| Asset | Where it would show | Candidate source | Licence expected | Status |
| --- | --- | --- | --- | --- |
| Backdrop materials: tolex, grill cloth, wood, brushed metal, leather | page backgrounds, amp and cab panels, the pedalboard's floor | ambientCG, Poly Haven textures | CC0 | to verify per texture |
| A studio or stage backdrop (the user, 2026-12-08: the black page "would be easy to replace with a studio") | behind the main menu, then every page | Poly Haven HDRIs or a render of our own | CC0 | to verify |
| Amp heads, combos, cabinets (generic, unbranded) | Studio, tone choosers, song tones | Sketchfab or Poly Haven models; otherwise drawn in code as now | CC0 or CC-BY | to search; many models copy real trade dress and are out |
| Pedal enclosures (generic) | the pedalboard | models as above, or code with textures | CC0 or CC-BY | to search |
| Guitars, a bass, a keyboard (generic shapes) | Gear, profiles, setup | models as above | CC0 or CC-BY | to search; body shapes of real makers are a trade-dress risk |
| Knobs, switches, jacks | pedals and amps | drawn in code (lines and arcs exist now) | ours | no asset needed |
| Album art | Songs, song details, pause | the song files themselves (the user's own) | not ours to ship | to build (decoder) |
| Sounds for the menus (move, select) | navigation | Kenney UI audio | CC0 | to verify; the user has not asked for sounds |

## What the renderer needs for that look (not built)

- glTF mesh loading and textured materials for menu-side 3D (the in-game view has its own meshes).
- A lit 3D preview of gear through a render target, as the Look screen previews the highway.
- Pictures larger than the icon atlas streamed in off the main thread (`Picture.Decode` is thread-free already).
