using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DefApps.Models;

public partial class FileAssociationItem : ObservableObject
{
    public string Key { get; init; } = string.Empty;
    public bool IsProtocol { get; init; }
    public AssociationCategory Category { get; init; }
    public string Description { get; init; } = string.Empty;
    public bool IsCustom { get; init; }

    [ObservableProperty]
    private string? _currentProgId;

    [ObservableProperty]
    private string _currentAppName = "未设置";

    [ObservableProperty]
    private ImageSource? _currentAppIcon;

    [ObservableProperty]
    private AppCandidate? _selectedCandidate;

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private bool _isProtectedBySystem;

    [ObservableProperty]
    private bool _isBusy;

    public ObservableCollection<AppCandidate> Candidates { get; } = new();

    public bool SuppressSelectionChanged { get; set; }

    public string LockStatusText => IsLocked ? "已锁定" : "未锁定";

    partial void OnIsLockedChanged(bool value)
    {
        OnPropertyChanged(nameof(LockStatusText));
    }
}
