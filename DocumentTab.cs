using System.ComponentModel;
using System.IO;
using ICSharpCode.AvalonEdit.Document;

namespace PalingMD;

/// <summary>
/// One open document = one tab. Each tab owns its TextDocument (with its own undo stack).
/// </summary>
public class DocumentTab : INotifyPropertyChanged
{
    public TextDocument Document { get; } = new TextDocument();

    /// <summary>Caret position restored when switching back to this tab.</summary>
    public int CaretOffset { get; set; }

    /// <summary>Vertical scroll position restored when switching back to this tab.</summary>
    public double VerticalOffset { get; set; }

    private string _filePath;
    public string FilePath
    {
        get => _filePath;
        set { _filePath = value; Raise(nameof(FilePath)); Raise(nameof(FileName)); Raise(nameof(DisplayTitle)); }
    }

    private bool _isDirty;
    public bool IsDirty
    {
        get => _isDirty;
        set { _isDirty = value; Raise(nameof(IsDirty)); Raise(nameof(DisplayTitle)); }
    }

    public string FileName => FilePath == null ? "Untitled.md" : Path.GetFileName(FilePath);

    public string DisplayTitle => IsDirty ? FileName + " \u2022" : FileName;

    public event PropertyChangedEventHandler PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
