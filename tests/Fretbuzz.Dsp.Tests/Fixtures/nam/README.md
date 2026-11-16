# NAM test fixtures

From [NeuralAmpModelerCore](https://github.com/sdatkinson/NeuralAmpModelerCore) (MIT License, Copyright (c) 2023 Steven Atkinson):

- `wavenet_a1_standard.nam`, `wavenet.nam`, `A2.nam` (a SlimmableContainer of A2 WaveNets): `example_models/`.
- `input.f32`: 2 s of synthetic plucked strings (soft to near full scale) and a noise burst, raw little-endian float32 at 48 kHz (generated for these tests).
- `*.ref.f32`: `tools/render <model> input.wav` output for that signal (as 24-bit WAV) (NAM's reference implementation, Release, exact `std::tanh`, 64-frame blocks), raw float32.
