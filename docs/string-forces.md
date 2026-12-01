# String forces: what the strings ask of the hands

Asked for by the user (2026-12-01): the ghost hands were pure geometry. Nothing knew a force: a bend turned the hand
the same on every string, the thumb hooked over the neck for every bend and vibrato, a pick never moved its string.
This is the research and the model that puts forces, in newtons, under both hands. Decisions: [ADR 0022](adr/0022-string-forces.md).
Decided with the user: the force decides the plan too (helpers, the thumb's grip, which finger frets), a gear has a
string set, and the force rules replace the old ones (no switch).

Sources are marked as in [fingering.md](fingering.md): **[R]** read in the original, **[F]** read through a
summarising fetch, **[S]** a search snippet only, **[INF]** worked out here from sourced figures, **[EST]** no
source, an estimate to tune by eye. Nothing marked [S] or [EST] is a fact.

## 1. What was found

| Source | What it gives |
|---|---|
| D'Addario, "A complete technical reference for fretted instrument string tensions" [R] (the PDF, through the Internet Archive) | Tension = unit weight × (2 × scale length × frequency)² / 386.4 (pounds, inches, hertz; × 4.45 for newtons). Unit weights in pounds per inch for every string they sell: plain steel PL007-PL026, nickel wound NW017-NW080, phosphor bronze PB020-PB070, bass XLB032-XLB145, classical Pro-Arté J4501-J4506. A 10-46 set at 25.5 inches: 16.2, 15.4, 16.6, 18.4, 19.5, 17.5 pounds from the top string down. |
| Grimes 2014, "String theory: the physics of string-bending and other electric guitar techniques", PLOS ONE [F] (the equations are images and did not come through; the tables did) | Young's modulus fitted per string of an Ernie Ball 10-46 set from pitch against bend angle: plain 10, 13, 17: 178.7, 188.4, 177.6 GPa; wound 26, 36, 46: 62, 42.2, 32.6 GPa ("considerably lower and decreased with pitch"). The bending force is "approximately linear with angle". "Shortening the vibrating string length increases the fretting force required"; "fret-board action has the greatest influence on fretting force". Nothing on finger strength, nothing on which strings are harder to bend, no force in newtons in the text. |
| Li et al. 2002, J Hand Surg 27(5) [F] (abstract) | Nine subjects' maximal grip: 114.9 (±12.8) N in all, shared 32.2, 32.6, 23.5 and 11.7 % among index, middle, ring and little finger. **[INF]** 37.0, 37.5, 27.0, 13.4 N a finger. |
| Methot et al. 2010; MacDermid et al. 2004 [F] | The same order by another method: about 25, 35, 26, 15 % of a grip. |
| A thesis on a plucked classical guitar string [S] | Plucks of 0 to 4 mm gave 0 to 3 N at the bridge. |
| Perez-Carrillo 2019 [F] (from fingering.md) | A pluck has three phases: preparation, pressure, release. No durations. |

**Could not be read:** Grimes' equations (derived here instead, section 2); the Journal of Hand Surgery tables of Li
2002; the plucking-force paper at jhss.scholasticahq.com (403); Hofmann and Goebl 2016's remark that guitar fingers
press with far more than a clarinet's 1 to 3 N (the guitar study it cites was not found: the "30 to 50 N" of a search
snippet is **not used**); Ren et al. 2023's force-sensing fretboard reports its range (0 to 25 N "is sufficient") but
no played forces; Hori 2013 and Costalonga 2019 on fretting forces were not found. **No measurement was found of a
guitarist's fretting force, of the thumb's force on the neck, or of a fingertip's sideways strength.** Those are the
estimates below.

## 2. The model (`Fretbuzz.Music.Guitar.StringSet`, `StringForces`)

**A string.** A gauge in thousandths of an inch and a material (`StringWire`). Its weight per length is the chart's
unit weight for that gauge (between listed gauges: a line; beyond the chart: with the square of the gauge). Its
stiffness EA, the newtons per unit of strain:

- plain steel: 180 GPa × its area (Grimes: 177.6 to 188.4);
- wound: a line through Grimes' three strings, taking his modulus over the whole gauge's area: 21.2, 27.7, 34.9 kN
  for 26, 36, 46 (so `21.2 kN + 685 N per thousandth over 26`). A wound string stretches with its core only, which is
  why a wound 26 is less stiff than a plain 17 (26.0 kN). Bronze-wound and bass strings ride the same line **[INF]**;
- nylon: 4 GPa × area, wound nylon 3 kN. **[EST]**

**A set** (`StringSet`): what a pack is called and holds, lowest string first: 10-46 (the usual guitar set), 9-42,
10-52, 11-49, 12-53 acoustic, nylon, seven- and eight-string sets, bass 45-105 (usual), 40-100, 50-110, 45-130,
32-130. A string count nobody sells a set for takes the nearest set carried on.

**Tension** is the chart's formula in SI: `T = μ (2 L f)²`, from the set, the tuning's pitches and the gear's scale
length (`StringForces.Tension`). The tests hold the six tensions above to 0.1 pound.

**A bend** (derived here; the same physics as Grimes'). A fingertip at a fret pushes the string a distance `d`
sideways. The string becomes two sides of a triangle, `a` from the nut and `b` to the bridge, and is longer by
`ΔL = √(a² + d²) − a + √(b² + d²) − b`. The string slides over the fret under the finger, so both sides share one
tension `T' = T + EA · ΔL / L`. The pitch rises with the root of the tension (the sounding side's lengthening is
neglected), so `n` semitones need `T' = T · 2^(n/6)`. That gives the travel `d` (`BendTravel`, solved by halving),
and the force on the fingertip is the raised tension pulling back along both sides:
`F = T' · (d / √(a² + d²) + d / √(b² + d²))` (`BendForce`).

What it says, for a 10-46 set at 648 mm, at the twelfth fret unless noted:

| String | Tension | Half step | Whole step | Minor third | Whole step at fret 3 |
|---|---|---|---|---|---|
| e' .010 | 72 N | 14.3 mm, 7.1 N | 20.8 mm, 11.6 N | 16.5 N | 15.8 N |
| b .013 | 69 N | 10.7 mm, 5.1 N | 15.6 mm, 8.3 N | 11.7 N | 11.3 N |
| g .017 | 74 N | 8.5 mm, 4.3 N | 12.4 mm, 7.1 N | 10.0 N | 9.7 N |
| d .026w | 82 N | 10.0 mm, 5.7 N | 14.5 mm, 9.2 N | 13.1 N | 12.6 N |
| A .036w | 87 N | 8.9 mm, 5.4 N | 13.0 mm, 8.8 N | 12.5 N | 12.0 N |
| E .046w | 78 N | 7.6 mm, 4.1 N | 11.0 mm, 6.7 N | 9.5 N | 9.1 N |

- The top string is the hardest to bend and travels furthest; the plain G is the easiest and travels least (stiff
  for its tension: a little stretch raises its pull a lot). Players know both.
- A bend is harder toward the nut (the short side pulls back steeply) and travel is not linear in pitch: the first
  half step takes 14 mm, the second 6.5 more.
- 9-42 takes a fifth less (9.4 N for the top string's whole step), 11-49 a fifth more (14.1 N). A Les Paul's shorter
  scale and a dropped tuning take less.
- Nylon would travel 49 mm for a whole step on its top string (25.7 N): nobody bends that. A bass's G takes 15.8 N
  for a half step.
- fingering.md's "about 10 mm a half step at fret 12" for a .010 was a first guess: 14 mm here.

**The drawn bend is not changed by this.** The highway lifts a bent string by a fixed amount per semitone
(`BendLift`), the same on every string, exaggerated and checked by the user. Drawing the model's travel (different per
string, not linear) is a later decision of theirs.

**Pressing** (`PressForce`). A string lying `h` over a fret is laid on it by `T · (h/a + h/b)`; a finger presses
`Firmly` = 2.5 times that so the note neither buzzes nor slips **[EST]**. The action `h` is 0.5 mm at the nut rising
to 1.8 mm at the twelfth fret (factory setups are 1.6 to 2 mm there) **[EST]**. That is 3.4 N at the first fret and
about 2 N from the fifth up on the top string; a full barre at the first fret is 22 N, most of what an index finger
has, which is the F chord every beginner knows.

**Plucking** (`PluckForce`). A string pulled `δ` aside at `p` from the bridge pushes back with
`T · δ · (1/p + 1/(ℓ − p))`. With `p` a fifth of the scale **[EST]** and an ordinary stroke's `δ` = 2 mm **[EST]**:
1.4 to 1.8 N on a guitar's strings, about 3 N on a bass's, inside the one measurement's 0 to 3 N [S]. A fretted
string is shorter and pushes back harder.

## 3. What a hand has (`HandStrength`)

- A fingertip presses with at most 37.0, 37.5, 27.0, 13.4 N (index to little finger) [INF from Li 2002], 0.85 and
  1.15 times that for a small and a large hand **[EST]**.
- Sideways, locked on a string, half of that **[EST]**. A finger standing behind the bending one adds 0.7 of its own
  **[EST]**. A thumb hooked over the neck makes it 1.6 times: the push then comes from the wrist turning about the
  neck's edge **[EST]**.
- An **effort** is a force against what the hand has for it. Up to 0.25 it is easy (what a muscle holds for long is
  15 to 30 % of its most) **[EST]**; at 1 the hand gives everything.
- **Helpers**: a bending finger asked for more than an easy effort takes as many free lower fingers behind it as it
  needs. A quarter tone on the G under the ring finger (2.9 N, effort 0.21) takes none; its half step one; a whole
  step two.
- **The thumb's hook** follows the force itself: behind the neck up to 3 N, right over it from 8 N **[EST]**. A
  quarter tone leaves it behind; the G's whole step brings it four fifths over; the top string's whole step and any
  two strings bent together bring it all the way.
- The same whole step on the top string: ring finger alone 0.86, with two helpers 0.29, hooked as well 0.18; the
  little finger alone 1.74 (it cannot), the index alone 0.63.

## 4. Sources

- D'Addario tension chart: web.archive.org/web/2020/https://www.daddario.com/globalassets/pdfs/accessories/tension_chart_13934.pdf
- Grimes 2014: pmc.ncbi.nlm.nih.gov/articles/PMC4108333 · doi 10.1371/journal.pone.0102088
- Li et al. 2002: sites.pitt.edu/~msrc/publications/2002/li_27.html
- Methot et al. 2010: pmc.ncbi.nlm.nih.gov/articles/PMC2851460
- Ren et al. 2023: arxiv.org/abs/2304.06521 · Hofmann and Goebl 2016: doi 10.3389/fpsyg.2016.01140
