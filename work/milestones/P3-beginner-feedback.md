# P3: a beginner's second round

Branch `p3-beginner-feedback`, 2026-11-26. The same beginner as in P2 (`work/milestones/P2-first-user.md`) played Rock You Like
a Hurricane: the lead in practice with "Wait for the right note" (about 80 %), then the rhythm part. Her DI
recording: `2026-11-26 20-30-47 DI.wav` (not in the repository).

| She said | Cause | Now |
|---|---|---|
| The game refused her fret-9 plucks no matter what; she couldn't get past | Replayed (`tools/RiffRind.Takes --wait <wav> <song> Lead --speed 0.8 --list`): the single E4s (G string, fret 9) are taken; the song then waits at **E4+B4**, G9 together with B12, 19 times over. Every one of her ~60 plucks there sounds the G string alone (B4's salience ~0.15 against ~1.4 for E4; the transcriber hears E4 only). The game was right, but it said nothing about *what* was missing: the whole note flashed amber | A wrong attack flashes the notes of the group that weren't heard (`NoteResults.Wrong(heard)`, `HeardInWrong`): on the dyad, the B string flashes and its whole length lights amber, the G-string note stays calm. Not reproduced live: the replay starts from the song's top, so where she really was is inferred |
| The note to play isn't vivid enough, hard to see which string (screenshot: a pale, swollen, translucent block) | `ExpectedNote` grew the gem, mixed white into its colour while pulsing and put a translucent box around it; `glow` adds white too, so pale orange, pale yellow and pale pink looked alike | The note keeps its colour and size; a solid outline in the string's colour, a ring leaving it every 1.1 s while the song waits, and its **whole string lit** at the line. Little glow (it whitens). Wrong attacks: an amber outline and string on the notes not heard |
| Practising the rhythm part showed one block, "No guitar 0:00 – 4:24" | **Not reproduced**: on this machine the rhythm part shows 17 sections. Found on the way: Rocksmith arrangements each have their own sections, and the song took those of whichever arrangement the archive lists first. Hurricane lists the bass first, so the rhythm part showed "No guitar" where it plays a verse | `Track.Sections` (a part's own, where they differ), `Song.SectionsOf(track)`; the song's sections are the lead's. Practice, progress, chart theory and the tones screen use the part's. If the single block comes back: which song file, which part, and where the practice was opened from |
| She loved the neck camera | | Unchanged |
| The song tones' Listen: she expected a guitar to play the part with that tone, not her own playing over the song | | **Listen plays the part on a synthesized guitar through the chosen tone, without the song** (below) |
| Recalibrating the guitar showed the old text-only "string 4 (D) fret 5 → G" | The calibration's pick step was text | The tuner's neck (`ui.Fretboard`) under it: the string to pick breathes, a dot on the fret (a ring off the nut for the open string), ticks on the strings done |

## Listen: a synthesized guitar through the tone

- **Engine ABI 10: input feeds** (`IEngine.CreateFeed(input, frames)` / `DestroyFeed`, `rr_feed_create` /
  `rr_feed_destroy`). A feed is a mono `NativeFloatRing` the audio thread reads into the input after its gain and
  meters and before its chain, so whatever the input plays (NAM, IRs, CLAP/VST3, C# plugins) shapes it. The taps don't
  hear it: no detection, no tuner, no button presses, not in recordings. Published by pointer like the song stream;
  destroy waits for the callback boundary. The native engine is republished (`scripts/publish-engine.sh`).
- `PartSynth` (Game/Playback): a part's notes as a dry pickup signal. One plucked string (digital waveguide) per note
  with a fractional delay, so the pitch follows bends, slides and vibrato. A new note on a string stops the one ringing
  there. Hammer-ons, pull-offs and taps sound softer, without a pick. Dead notes thud, palm mutes die quickly.
  Normalized to a 0.53 peak (a real take's level). Rendered offline: a 20 s stretch at once. Tuned against a real take, below.
- **Sounding like a guitar** (user: "extremely synthetic"). Measured against an E4 from her DI take (harmonics in a
  60 ms window after the attack, dB against the fundamental; the 1 ms envelope around each pick):

  | | h2 | h3 | h4 | h5 | h6 | h7 | h8 | h9-h12 |
  |---|---|---|---|---|---|---|---|---|
  | Her DI | -2 | -13 | -35 | -20 | -21 | -36 | -53 | -56 to -82 |
  | First synth (white-noise burst) | -3 to -6 | -2 to -9 | -4 to -9 | -4 to -9 | 0 to -16 | 4 to -12 | -3 to -15 | 1 to -16 |
  | Now | -4 | -11 | -44 | -25 | -32 | -36 | -62 | -45 to -78 |

  What changed: the pluck is the string's shape when the pick lets go (a triangle with its apex where it is struck,
  rounded by the pick, 3 % noise) instead of noise; a one-pole loop filter and cubic interpolation (brightness no
  longer depends on the pitch); a second, detuned and longer loop (the string's other plane); the pickup as a comb at a
  quarter of the string (a neck pickup: her take has no 4th and 8th harmonic) and a 2 kHz low-pass; the pick's scrape
  added after the pickup filter. Between quick picks a short note is let go and dies over 50 ms (her take falls 20-35 dB
  before each pick; the first synth rang on, then dropped to silence like a gate), a ringing note dips under the pick.
  Timing ±4 ms, force ±10 %, chords strummed down or up over 5 ms a string, bends eased. The transcriber now hears every
  pick of the E4 run and the dyads (it missed most of them on the first version).
- **Second round** (user: "very clean and plasticky"; compare with any of my dry inputs). `tools/RiffRind.Takes
  --compare <take.json>` renders the chart of an aligned take and measures both, note by note, on single notes that
  ring alone: harmonics at 20, 250 and 600 ms (how they decay), partials off exact multiples, the attack, the
  harmonics-to-noise ratio, pitch wobble, the floor before each note, the level. On the 2026-11-17 technique tour
  take (14 notes):

  | | real | before | now |
  |---|---|---|---|
  | timbre distance (mean dB over h2..h12 and the three times) | | 6.9 at its best fit | 4.9 |
  | 12th partial against exact, cents | +33 | 0 | +21 |
  | attack 10-90 % | 5 ms | 1 ms | 6 ms |
  | pitch wobble | 0.3 cents | 0 | 0.3 |
  | floor before a note | -52 dBFS | -178 (digital silence) | -56 |

  The "clean" was mostly that last row: a real guitar is never silent. Strings ring on after their charted sustain
  (T60 8 s; the next note on the string, or a short note's let-go, still stops them), so every note sits on what came
  before. Under it, mains hum (50 Hz and odd harmonics) and hiss at about -90 dBFS, as on the DI takes. "Plasticky":
  the 1 ms attack with a click (now the pick lets go over 2-4.5 ms, no click: real attacks have no burst of highs),
  exact harmonics (now 8 allpass stages in the loop make the string stiff), a fundamental that decayed too fast (T60
  12 s on the low E, the real fundamental loses 3 dB in 0.6 s), a deep pickup comb (now half the reflection) and a
  2 kHz low-pass (now 1.6 kHz, Q 0.8). Every note's pitch drifts by 0.3 cents. The wait replay of the synthesized
  lead now reaches note 84 (was 43).
- **Third round** (user: "still feels very synth-like, push it and my dry sound through the built-in fuzz or a lead";
  and Listen locked the UI for seconds). `--compare <take.json> --through fuzz|lead|crunch [--out <folder>]` runs both
  through built-in chains offline (`Through.cs`: fuzz into the first IR; overdrive into the JCM2000 NAM capture and
  the IR; the capture alone) and writes `real-*.wav` / `synth-*.wav` to A/B. Isolated notes already measured close
  through both (timbre 3.0 / 5.9 dB), so it now also measures what sounds **before each attack** and **how a note
  dies**. Technique tour, played notes only:

  | | real | before | now |
  |---|---|---|---|
  | a note left alone, dB at 0.6 / 1.0 / 1.5 s | -4 / -11 / -29 | -4 / -8 / -13 (rang on 2.5 s, then 8 s) | -3 / -6 / -16 |
  | before each attack, dB under the note, dry / fuzz | -26 / -14 | -63 / -52 (gated: silent between notes) | -46 / -28 |

  Notes without a charted length ring 1.2 s, then the hand damps them (T60 1 s; a sustain ends the same way); slower
  repeats on a string ring up to the pick, quick ones (under 0.5 s) are let go as before; palm mutes hum on (T60 1.5
  s); the open strings ring along through the bridge (`Sympathetic`, muted while their own string plays): without
  them the synth was 65 dB under the note before an attack (53 through the fuzz). The rest of the difference is
  partly the player between lessons (hands, playing along with the demo). Known: an open string in unison with a
  note just played rings on under the next one (pulls the pitch ~10 cents; a player's hand would mute it).
  **Lockup**: with the long ring every voice ran to the end of the buffer, on the UI thread. Voices now stop once
  silent, and `PartAudition.Play` renders on a background task (the feed is handed to the engine when it's ready, as
  `Playing` is polled).
- `PartAudition` (AppCore, `AppHost.Audition`): renders the stretch in the background, hands it to a feed on the
  part's seat and says when it has drained; the engine stopping ends it.
- `SongTonesScreen`: Listen auditions the chosen tone (for "my own tone", the seat's gear tone) and plays the part from
  just before the tone's first note, up to 20 s or the tone's end. Changing the dropdown while it plays is heard at
  once. From the pause menu the song stays paused where it was. No song audio is needed any more.
- `tools/RiffRind.Takes --synth <song> [track] <out.wav> --from s --to s` writes the synthesized part as a DI WAV.
  Hurricane's lead 21-46 s, transcribed: the chart's pitches (E4s, E4+B4, the 11-12-11-9 run, bends to E5/E6, the
  solo). Replayed with `--wait`, it plays through the single notes and the dyads and stops at the first hammer-on
  (G4, #46): wait mode's rules want an attack of their own, and the synth's legato is soft.

## To check with the guitar

- Wait mode on Hurricane's lead at the dyads: pick only the G string, and the B string should flash amber; pick both
  and it goes on.
- The note to play: is the string obvious now? (Screens were taken with scripted keys, not with a guitar.)
- Song tones → Listen, from the song list and from the pause menu, with a few tones: does it sound like a guitar
  through the tone? Is the level right against a real guitar? (`PartSynth.Peak`)
- Gear → Calibrate a guitar: the neck in the pick step.
- The rhythm part's practice strip on Hurricane (sections are now the rhythm part's own).
