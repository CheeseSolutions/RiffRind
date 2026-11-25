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
- A **seat** is a gear that is plugged in, with the profile playing it. Up to four. Seats are worked out from the
  device list every couple of seconds; while a song is played they are frozen.
- Profiles are exclusive: a seat has one profile, a profile sits on one seat. A gear remembers its profile. A
  second gear gets "Player 2" created for it. Choosing a taken profile on a seat swaps the two.
- A **guest** is a profile added to the session by hand ("Add player" on the main menu) without an input
  (user's decision, 2026-11-25: seats stay automatic, but players can also be added explicitly, which a
  microphone-based input will need later). A guest gets a part and a view; nothing is heard or judged. An
  instrument plugged in goes to the first guest before a new profile is created. Guests last for the run of the
  app. The **players** are the seats' profiles, then the guests, four at most; Songs and Play have one part and
  one view per player.
- Tones are a library of named chains (Studio), independent of profiles. A gear's tone outside songs is the
  machine's default (clean) unless the gear names another one.
- Latency is measured per output. The strum calibration measures the whole loop (cable in → speaker out); the
  part of it that is the cable is the same few milliseconds for every output, so it is not kept per gear.

## Main menu

Left: **Play · Studio · Tuner · Profiles · Gear · Settings · Quit**. (A "Continue" with the last song was removed
at the user's request, 2026-11-25: picking a song or a practice stretch should be quick from Play itself.)

Right, always: the seats, seen from the player: who plays (the profile; it swaps when taken), the instrument (the
gears on that input; picking another puts the current one on standby), its tone and a level meter. The choices
are dropdowns. Under them the guests (player dropdown, no instrument, Remove) and "Add player" (the profiles not
playing). Strum to see which seat is yours. With no gear plugged in it says how to get one.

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

Pause: resume, restart, position, song volume, tones, record, tuner, about the song, leave.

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
