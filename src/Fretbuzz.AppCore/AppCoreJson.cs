using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(MachineSettings))]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(Tone))]
internal sealed partial class AppCoreJson : JsonSerializerContext;
