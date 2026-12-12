using System.Text.Json;
using System.Text.Json.Serialization;
using RiffRind.Analysis.Detection;
using RiffRind.Audio.Engine;
using RiffRind.Music;

namespace RiffRind.AppCore;

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(MachineSettings))]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(Tone))]
internal sealed partial class AppCoreJson : JsonSerializerContext;
