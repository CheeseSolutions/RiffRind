using RiffRind.Songs.Library;

/// <summary>
/// One thing the tool does. <see cref="Flag"/> chooses it (null: what runs without any), <see cref="Options"/> are
/// all it takes (the flag itself among them), <see cref="Usage"/> describes them.
/// </summary>
internal sealed record Mode(string? Flag, string Usage, Option[] Options, Action<CommandLine, ISongFormat[]> Run);
