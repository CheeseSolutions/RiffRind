# ADR 0005: effect chains are immutable and swapped by reference

Status: accepted (M4, 2026-11-16)

## Context

The audio thread may not lock, allocate or free (see CLAUDE.md). Users still edit chains while they play: they add, remove and reorder blocks, load presets and turn knobs. Delay and reverb tails should survive those edits.

## Decision

**Building a chain.** A chain is an immutable array of effect instances. It is built on a control thread from a JSON `ChainSpec`. Instances are reused when the block id and type match, so their state (tails, filter memory) carries over. A new instance is prepared for the current sample rate before it is published.

**Publishing.** One volatile reference write per input publishes the new chain.

**Disposing.** Instances no longer used are disposed after `_callbackGeneration` shows that the callback which might still hold the old chain has finished. This is the same rule taps use (M3). Large buffers (delay lines) live in native memory, so freeing them doesn't depend on the GC.

**Parameters** never rebuild the chain:
- The control thread writes a volatile target.
- The audio thread reads it once per block and ramps per sample.
- Bypass and discrete changes crossfade, or dip to dry and come back.

**Signal path.** Each input runs its own chain. The signal is mono until a stereo block, then L/R. The input chains are summed into a stereo mix.

## Consequences

- Edits never block the audio thread, and the audio thread never sees a half-built chain.
- Disposal waits up to one callback, on the control thread only.
- A rebuild allocates managed objects in the engine runtime. A GC there would stop the audio thread briefly; in practice none happened during 400 rebuilds. If it ever matters, chains can be built from pooled instances.
- Plugins (C# effects, later) fit this model: they implement `Effect` and register a factory.
