# Parked: piano-working (MIDI keyboards)

Two commits from the branch `piano-working` (2026-12-07), parked by the user on 2026-12-12 before the rename:
MIDI ports as note devices (ALSA sequencer, WinMM, hot-plug) and spike S9 (the CH345 cable drops the second of two
close MIDI messages). The patches were cut from Fretbuzz main before the rename and then run through the rename
mapping, so their paths and names say RiffRind. They are 65 commits behind that main: expect conflicts.

Re-apply: `git switch -c midi-keyboards && git am -3 work/parked/piano-working/*.patch`, then delete this folder.
