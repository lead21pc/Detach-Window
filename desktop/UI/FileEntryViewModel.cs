using System.ComponentModel;
using Avalonia.Media;
using FoldCall.Core;

namespace FoldCall.UI;

/// <summary>One row or tile of a pane.</summary>
public sealed class FileEntryViewModel(FileEntry entry) : INotifyPropertyChanged
{
    private IImage _icon = entry.IsDirectory ? Icons.Folder : Icons.File;

    public event PropertyChangedEventHandler? PropertyChanged;

    public FileEntry Entry { get; private set; } = entry;
    public string FullPath => Entry.FullPath;
    public string Name => Entry.Name;
    public bool IsDirectory => Entry.IsDirectory;
    public string TypeLabel => Entry.TypeLabel;

    /// <summary>Found by a search: the folder it is in, from the one searched.</summary>
    public string Within => Entry.Within ?? string.Empty;

    public bool IsFound => Entry.Within is not null;
    public bool HasWithin => !string.IsNullOrEmpty(Entry.Within);
    public double Opacity => Entry.IsHidden ? 0.55 : 1;
    public string FormattedSize => FileOperationService.FormatSize(Entry);
    /// <summary>The date, or for a drive the space left on it.</summary>
    public string FormattedDate => Entry.Note ?? (Entry.ModifiedUtc == DateTime.MinValue
        ? string.Empty
        : Entry.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));

    public IImage Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value))
                return;
            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    public override string ToString() => Name;

    /// <summary>Takes over newer metadata for the same path, so the row and its selection survive a refresh.</summary>
    public void Update(FileEntry entry)
    {
        if (Entry == entry)
            return;

        Entry = entry;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
