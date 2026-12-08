namespace Fretbuzz.Ui;

/// <summary>The system clipboard's text, as a text field copies to it and pastes from it.</summary>
public interface IClipboard
{
    /// <summary>The text on the clipboard (empty if there is none).</summary>
    string Text { get; set; }
}
