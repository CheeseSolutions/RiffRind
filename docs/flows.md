# User flows

What the application is structured around. Agreed with the user on 2026-11-19; branch `f1-flows`. Flow comes
first, looks afterwards. Until the first stable release nothing is kept backwards compatible: settings files of
older builds are simply not read.

## The three things a setup is made of

| Thing | What it is | Holds |
|---|---|---|
| **Gear** | An instrument on an audio input | name, input device + channel, gain, guitar or bass, tuning, its tone outside songs, the detection calibration |
| **Profile** | A human | name, handedness and view, strictness, guitar navigation, colour-blind palette, last part per song; progress later |
| **Machine** | This computer | output device, buffer, latency per output, volumes, folders, the tone library, which tone plays for a song's tones |

- Several gears may share an input (a guitar and a bass on one cable); one of them is in use per input.
- A gear is created by itself for a device that is obviously meant for this (a Real Tone Cable). Anything else
  (an audio interface, later a microphone) is added by hand in Gear.
- **Players are added and removed by hand** (user's decision, 2026-12-01, replacing "seats are automatic": a
  gear that appeared by itself, a keyboard on the computer's keys, added a player nobody could remove). "Add
  player" picks a profile not playing (or makes a new one); "Remove player" takes one out; the last one stays.
- **Each player chooses an instrument** from every gear that is there now, or none. One that another player has
  is swapped for the player's own. Without an instrument a player watches along: a part and a view, nothing heard
  or judged (the code calls them guests).
- A gear that appears is played without being chosen only when nobody plays an instrument yet (the first cable)
  or a player waits without one. Otherwise it is there to be chosen and adds nobody. A player who joins takes the
  first free one.
- A **seat** is a player with a gear that is there: seat k is engine input k. Up to four. The players are the
  seats in the order they joined, then those without an instrument. While a song is played all of this is frozen.
- Profiles are exclusive. Choosing a taken profile on a player's row swaps the two. A gear remembers who plays it
  (`Gear.Profile`) and whether anyone does (`Gear.Standby`): that is what a restart brings back; players without
  an instrument last for the run of the app. A gear pulled out takes its player out of the session until it is
  back.
- Code: `SettingsStore.AddPlayer` / `RemovePlayer` / `SetGear(profile, gear or null)` / `SetPlayer(gear, profile
  or null)` / `Available(gear)`.
- Tones are a library of named chains (Studio), independent of profiles. A gear's tone outside songs is the
  machine's default (clean) unless the gear names another one.
- Latency is measured per output. The strum calibration measures the whole loop (cable in → speaker out); the
  part of it that is the cable is the same few milliseconds for every output, so it is not kept per gear.

## Main menu

Left: **Play · Studio · Tuner · Profiles · Gear · Settings · Quit**. (A "Continue" with the last song was removed
at the user's request, 2026-11-25: picking a song or a practice stretch should be quick from Play itself.)

Right, always: who plays. Per player: the profile (it swaps when taken), the instrument (every gear that is there,
or "No instrument"; one that someone else plays says who, and choosing it swaps), with an instrument its tone and
a level meter, and "Remove player". Under them "Add player". The choices are dropdowns. Strum to see which row is
yours. Gear → a gear's page has the same choice from the other side ("Played by").

Every seat's gear plays its tone, so a plugged-in guitar is heard at once.

### Guitar controls

Open strings press buttons (ADR 0013). So that a guitar in the lap doesn't steer the menus by accident, the
controls fall asleep after 20 seconds without a guitar press; the hint bar says so. They wake from the guitar:
lowest string, highest, lowest, within two seconds. G switches them by hand.

## Play

One screen: the songs on the left (title, artist; search; sort; filter "tuning my gear is in"), the details of the
focused song on the right (tuning, parts, tempo, length, sections; "no music yet", "tones not chosen").

- Resting on a song for half a second plays a preview: about 15 seconds from the middle, faded in and out.
- Confirm moves into the panel: one **part** row per seat (the last part that profile played, else lead; bass for
  a bass gear), then **Play** and **Practice**. "Add music" and "Choose tones" are rows there when they apply.
- **Import** (in the list): song folders, Rocksmith keys, rescan, import errors.
- With no seat the song can still be watched (one view, no detection).

Before the song starts the **tuner** shows for every seat whose gear last passed another tuning than its part
needs (tuning, cent offset, capo). It passes by itself when every string was heard in tune; it can be skipped
(then it stays quiet for that tuning until the app is restarted) and turned off in Settings.

### Play mode

Split screen: a view per seat, side by side (two) or in a grid (three, four). One strip at the top for all:
title, progress, and under it the lyrics when the song has them (Rocksmith vocals): the line being sung, with what
was sung of it already in the brighter colour. Per view: part, tone, score.

**A run goes from the top to the end** (user's decision, 2026-12-16): while anybody's playing is judged there is no
seeking, by key, on the progress line or in the pause menu (`PlayRun.CanSeek`), so the score is about the whole song.
To repeat a place there is practice: the pause menu's "Practice from here" opens it on the section the song is in.
Someone watching without an instrument may seek. Every note is judged once (`PlayDetection.JudgeOnce`): after a pause
the song goes on 1.5 s before where it stood, so the notes whose verdicts the pause cut off come again.

At the end: the share of notes hit, the facts, the sections coloured by how they went, and "Practice the weakest".

Choosing another window pauses the song (Settings → Display, on by default).

Pause: resume, restart, practice from here, song volume, tones, record, tuner, the song page, leave; the position only
where seeking is allowed.

### Practice mode

The play screen, opened on its menu: **the stretch to repeat**, chosen on a strip of the chart's sections (the
song as one bar with two handles that snap to the sections' edges; Left/Right move one, Select switches to the
other, a pointer drags the nearer), **speed** 50–100 % (pitch kept), seek. Seeking
stays inside the stretch; only choosing another stretch moves the song.

- **Faster after a good round**: when a round of the repeating stretch was played 90 % right, the next one is 5 %
  faster, up to full speed.
- **Wait for the right note**: a missed note stops the song there until it is played. A miss is known a moment
  after the note, so the song steps back to it; notes played in time pass without a stop. The note that starts the
  song again has to be played on purpose: its own attack, clearly louder than the noise, the normal strictness's
  pitch rules at least. A chord is judged as a whole, for stopping and for going on: both strings of two, all but
  one of three or four, three quarters of a bigger one. A brushed string doesn't count.
- A chart that marks its first section after notes that are played (a Guitar Pro intro without a marker) gets an
  "Intro" section in front, so practice can start from the top.
- **Progress**: what each profile played is kept per song part and per section (best, last, how often;
  `progress/<profile>.json`). The song's panel shows the part's best and last; the section list in practice shows
  each section's best, which is where the weak spots are. Techniques are not kept yet.

### The song page

A song from the inside, one part at a time ("Sections, chords, techniques" in the song's panel, and in the pause menu).
The panel is for choosing and starting a song, the page for looking into one (user's decision, 2026-12-16).

- **Left**: "The whole song", then its sections, each with what it is about and the player's best. From the pause menu
  the page opens on the section the song is in.
- **Right**, for the chosen one: the chords in the shapes the song plays, the progression, and **what it asks of you**:
  its chord kinds, progressions, scales and techniques, each with the first lesson about it that isn't done yet (a tick
  when all are). For the whole song, what isn't learned comes first.
- A chord's box opens the Reference on that chord; a scale without a lesson opens it on that scale.
- **Practice this** opens practice on the section, **Listen** plays it. In a run, both practice and a lesson leave the
  song; a lesson asks first.
- Lessons are the first player's, and only for a part of their own kind of instrument.

## Studio

The tone library: built-in and own tones, each named, the chosen one heard at once on every seat.
Left: the tone as a dropdown, then new, clone, rename, delete; "use as <gear>'s tone"; the DSP load; record (DI,
processed or both). Right: the tone itself as a pedalboard, edited in place (user's layout, 2026-11-25; the separate
tone editor screen is gone). A guitar, the pedals in signal order and a speaker, joined by cables, wrapping into rows; an effect
is a pedal with knobs (Confirm grabs one, the arrows turn it; dragging up and down, the wheel), selectors for its
choices and a footswitch with an LED for bypass. Amp and cabinet are heads with their model / IR as a dropdown (the
searchable picker), Rename and Folder. A CLAP/VST3 plugin is a box that opens its own window and its parameter
list (`PluginParamsScreen`). Over every pedal: move left, move right, reset, remove. "Add an effect" appends.
Edits are saved as they are made; an edited built-in tone becomes an own tone of the same name ("Reset to built-in"
brings the built-in one back).

Amp models, cabinet IRs and plugins are shown by name (the model's own metadata, else a cleaned file name; the
folder as group), not as file paths, and can be given another name.

## Tuner

Every seat side by side, each with its gear's tuning. The tuning can be chosen or entered.

- **Chord**: strum, and the tuner names its best guess (major, minor, 5, 7, m7, maj7, sus2, sus4, dim, aug, with
  the bass note when it isn't the root). It names what sounds, not what was meant. Under the name: how the chord
  is fingered in the gear's tuning, as chord boxes (the easiest shape first, then others further up the neck;
  mirrored for a left-handed profile). The last chord stays, dimmed, after it has rung out.
- **Set-up check**: string by string, the open string and the 12th fret, which should be an octave apart. It says
  how many cents the 12th fret is off and which way the saddle has to move.

## Profiles

List, add, rename, delete (one always stays). Per profile: view, left-handed, strictness, guitar navigation,
colour-blind strings.

## Gear

List, add by hand (any input + channel), rename, delete. Per gear: input, gain with meter, guitar or bass,
tuning, tone, calibration (detection), "in use" when it shares its input.

## Settings

Output device, buffer, volume; latency; display (scale, fullscreen); tuner before songs; song volume; record
folder and mode; plugins; details.

## Order of work

1. **Model**: gears, profiles, seats, hot-plug; the tone library; tones for songs global. Screens adapted, no new flows yet.
2. **Main menu** with the seats.
3. **Multi-player session**: a part, detection, song tones and a view per seat; split screen.
4. **Play**: list + details + preview + parts + import; the tuner before songs.
5. **Practice**: section loop and speed (time-stretch).
6. **Studio**, **Tuner** side by side, **Profiles**, **Gear**, **Settings**.
7. Done after the flows: chord guess, set-up check, wait mode, speed-up, progress, lyrics. Later: the visual pass,
   techniques in the progress, lyrics from other formats than Rocksmith.
