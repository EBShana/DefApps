using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DefApps.Models;
using DefApps.Services;
using Wpf.Ui.Controls;

namespace DefApps.ViewModels;

public enum ActivePage
{
    Associations,
    Logs,
    Settings
}

public sealed partial class CategoryNavItem : ObservableObject
{
    public AssociationCategory Category { get; init; }
    public string Title => Category.GetDisplayName();
    public SymbolRegular Icon => Category.GetIcon();

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _lockedCount;

    [ObservableProperty]
    private bool _isSelected;

    public string BadgeText => LockedCount > 0 ? $"{LockedCount}/{TotalCount}" : TotalCount.ToString();

    partial void OnTotalCountChanged(int value) => OnPropertyChanged(nameof(BadgeText));
    partial void OnLockedCountChanged(int value) => OnPropertyChanged(nameof(BadgeText));
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly AssociationLockService _lockService;
    private readonly AssociationScanner _scanner;
    private readonly AssociationSetter _setter;
    private readonly AppSettingsService _settingsService;
    private readonly RegistryGuardService _guardService;
    private readonly List<FileAssociationItem> _allItems = new();
    private readonly AppSettings _settings;

    public ObservableCollection<CategoryNavItem> Categories { get; } = new();
    public ObservableCollection<FileAssociationItem> FilteredItems { get; } = new();
    public ObservableCollection<AppCandidate> BatchCandidates { get; } = new();
    public ObservableCollection<TamperLogEntry> TamperLogs { get; } = new();

    public event Action<string, string, bool>? NotificationRequested;
    public event Action<bool>? GuardStateChanged;

    [ObservableProperty]
    private ActivePage _activePage = ActivePage.Associations;

    [ObservableProperty]
    private CategoryNavItem? _selectedCategory;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isInfoBarOpen;

    [ObservableProperty]
    private string _infoBarTitle = string.Empty;

    [ObservableProperty]
    private string _infoBarMessage = string.Empty;

    [ObservableProperty]
    private InfoBarSeverity _infoBarSeverity = InfoBarSeverity.Informational;

    [ObservableProperty]
    private int _totalItemCount;

    [ObservableProperty]
    private int _totalLockedCount;

    [ObservableProperty]
    private int _tamperLogCount;

    // Add custom extension dialog
    [ObservableProperty]
    private bool _isAddDialogOpen;

    [ObservableProperty]
    private string _newExtensionInput = string.Empty;

    [ObservableProperty]
    private string _newDescriptionInput = string.Empty;

    [ObservableProperty]
    private bool _newEntryIsProtocol;

    [ObservableProperty]
    private string _addDialogError = string.Empty;

    // Batch assign dialog
    [ObservableProperty]
    private bool _isBatchAssignDialogOpen;

    [ObservableProperty]
    private AppCandidate? _selectedBatchCandidate;

    [ObservableProperty]
    private bool _batchAutoLock = true;

    [ObservableProperty]
    private int _batchTargetCount;

    [ObservableProperty]
    private string _batchAssignError = string.Empty;

    // Settings
    [ObservableProperty]
    private bool _guardEnabled;

    [ObservableProperty]
    private bool _minimizeToTrayOnClose;

    [ObservableProperty]
    private bool _runAtStartup;

    private bool _suppressSettingsSave = true;

    public bool IsAssociationsViewActive => ActivePage == ActivePage.Associations;
    public bool IsLogsViewActive => ActivePage == ActivePage.Logs;
    public bool IsSettingsViewActive => ActivePage == ActivePage.Settings;

    public string SummaryText => $"已锁定 {TotalLockedCount} / {TotalItemCount} 项";
    public string GuardStatusBadgeText => GuardEnabled ? "实时守护运行中" : "守护已暂停";
    public string BatchDialogSubtitle => $"将为当前列表中的 {BatchTargetCount} 项（{SelectedCategory?.Title ?? "全部"}）统一设置默认应用";

    public MainViewModel()
    {
        _lockService = new AssociationLockService();
        _scanner = new AssociationScanner(_lockService);
        _setter = new AssociationSetter(_lockService, _scanner);
        _settingsService = new AppSettingsService();
        _settings = _settingsService.Load();

        _guardService = new RegistryGuardService(_scanner, _setter, _lockService);
        _guardService.TamperDetected += OnTamperDetected;

        GuardEnabled = _settings.GuardEnabled;
        MinimizeToTrayOnClose = _settings.MinimizeToTrayOnClose;
        RunAtStartup = _settings.RunAtStartup;
        _suppressSettingsSave = false;

        foreach (var log in _guardService.GetLogs())
            TamperLogs.Add(log);
        TamperLogCount = TamperLogs.Count;

        var orderedCategories = new[]
        {
            AssociationCategory.All,
            AssociationCategory.Browser,
            AssociationCategory.Image,
            AssociationCategory.Video,
            AssociationCategory.Audio,
            AssociationCategory.Document,
            AssociationCategory.Archive,
            AssociationCategory.TextCode,
            AssociationCategory.Other,
            AssociationCategory.Custom
        };

        foreach (var cat in orderedCategories)
            Categories.Add(new CategoryNavItem { Category = cat });

        SelectedCategory = Categories[0];
        Categories[0].IsSelected = true;
    }

    public void StartGuardIfEnabled()
    {
        if (GuardEnabled)
            _guardService.Start();
        GuardStateChanged?.Invoke(GuardEnabled);
    }

    partial void OnActivePageChanged(ActivePage value)
    {
        OnPropertyChanged(nameof(IsAssociationsViewActive));
        OnPropertyChanged(nameof(IsLogsViewActive));
        OnPropertyChanged(nameof(IsSettingsViewActive));
    }

    partial void OnTotalItemCountChanged(int value) => OnPropertyChanged(nameof(SummaryText));
    partial void OnTotalLockedCountChanged(int value) => OnPropertyChanged(nameof(SummaryText));
    partial void OnBatchTargetCountChanged(int value) => OnPropertyChanged(nameof(BatchDialogSubtitle));
    partial void OnSelectedCategoryChanged(CategoryNavItem? value) => OnPropertyChanged(nameof(BatchDialogSubtitle));
    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnGuardEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(GuardStatusBadgeText));
        if (_suppressSettingsSave) return;

        _settings.GuardEnabled = value;
        _settingsService.Save(_settings);

        if (value)
            _guardService.Start();
        else
            _guardService.Stop();

        GuardStateChanged?.Invoke(value);
    }

    partial void OnMinimizeToTrayOnCloseChanged(bool value)
    {
        if (_suppressSettingsSave) return;
        _settings.MinimizeToTrayOnClose = value;
        _settingsService.Save(_settings);
    }

    partial void OnRunAtStartupChanged(bool value)
    {
        if (_suppressSettingsSave) return;
        bool ok = AppSettingsService.ApplyStartupRegistry(value);
        if (!ok)
        {
            _suppressSettingsSave = true;
            RunAtStartup = !value;
            _suppressSettingsSave = false;
            ShowBanner("设置失败", "未能更新开机自启动注册表项。", InfoBarSeverity.Error);
            return;
        }
        _settings.RunAtStartup = value;
        _settingsService.Save(_settings);
    }

    [RelayCommand]
    private void ShowLogsPage()
    {
        foreach (var c in Categories)
            c.IsSelected = false;
        ActivePage = ActivePage.Logs;
    }

    [RelayCommand]
    private void ShowSettingsPage()
    {
        foreach (var c in Categories)
            c.IsSelected = false;
        ActivePage = ActivePage.Settings;
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsLoading) return;
        IsLoading = true;

        try
        {
            var entries = DefaultCatalog.DiscoverAllEntries();
            var scanned = await Task.Run(() => _scanner.ScanAll(entries));

            _allItems.Clear();
            _allItems.AddRange(scanned);

            _guardService.SyncFromScannedItems(_allItems);
            UpdateCounts();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            ShowBanner("读取失败", $"扫描系统默认应用时出错：{ex.Message}", InfoBarSeverity.Error);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void SelectCategory(CategoryNavItem? navItem)
    {
        if (navItem is null) return;
        foreach (var c in Categories)
            c.IsSelected = ReferenceEquals(c, navItem);
        SelectedCategory = navItem;
        ActivePage = ActivePage.Associations;
        ApplyFilter();
    }

    [RelayCommand]
    private async Task ApplyCandidateAsync(FileAssociationItem? item)
    {
        if (item is null || item.SuppressSelectionChanged || item.IsBusy)
            return;

        var target = item.SelectedCandidate;
        if (target is null)
            return;

        if (string.Equals(target.ProgId, item.CurrentProgId, StringComparison.OrdinalIgnoreCase))
            return;

        item.IsBusy = true;
        try
        {
            using var suppress = _guardService.BeginSuppress();
            var result = await Task.Run(() =>
                _setter.SetDefaultApp(item.Key, item.IsProtocol, target.ProgId, target.DisplayName));

            if (result.Success)
            {
                item.CurrentProgId = target.ProgId;
                item.CurrentAppName = target.DisplayName;
                item.CurrentAppIcon = target.IconSource;
                if (_lockService.IsLocked(item.Key, item.IsProtocol))
                    _guardService.TrackLocked(item.Key, item.IsProtocol, target.ProgId, target.DisplayName);
                ShowBanner("修改成功", result.Message, InfoBarSeverity.Success);
            }
            else if (result.RequiresSystemSettings)
            {
                RestoreSelectedCandidate(item);
                ShowBanner("需要在系统设置中确认", result.Message, InfoBarSeverity.Warning);
            }
            else
            {
                RestoreSelectedCandidate(item);
                ShowBanner("修改失败", result.Message, InfoBarSeverity.Error);
            }

            item.IsLocked = _lockService.IsLocked(item.Key, item.IsProtocol);
            UpdateCounts();
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BrowseLocalAppAsync(FileAssociationItem? item)
    {
        if (item is null || item.IsBusy) return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"为 {item.Key} 选择打开程序",
            Filter = "应用程序 (*.exe)|*.exe",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        item.IsBusy = true;
        try
        {
            using var suppress = _guardService.BeginSuppress();
            string exePath = dialog.FileName;
            var result = await Task.Run(() =>
                _setter.RegisterAndSetLocalExecutable(item.Key, item.IsProtocol, exePath));

            var refreshed = await Task.Run(() =>
                _scanner.ScanSingle(new CatalogEntry(item.Key, item.IsProtocol, item.Category, item.Description, item.IsCustom)));

            ApplyRefreshedItem(item, refreshed);

            if (result.Success && item.IsLocked && !string.IsNullOrWhiteSpace(item.CurrentProgId))
                _guardService.TrackLocked(item.Key, item.IsProtocol, item.CurrentProgId, item.CurrentAppName);

            if (result.Success)
                ShowBanner("设置成功", result.Message, InfoBarSeverity.Success);
            else if (result.RequiresSystemSettings)
                ShowBanner("需要在系统设置中确认", result.Message, InfoBarSeverity.Warning);
            else
                ShowBanner("设置失败", result.Message, InfoBarSeverity.Error);

            UpdateCounts();
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleLockAsync(FileAssociationItem? item)
    {
        if (item is null || item.IsBusy) return;

        bool targetLock = item.IsLocked;
        item.IsBusy = true;

        try
        {
            using var suppress = _guardService.BeginSuppress();
            var result = await Task.Run(() =>
                targetLock
                    ? _lockService.Lock(item.Key, item.IsProtocol)
                    : _lockService.Unlock(item.Key, item.IsProtocol));

            bool actualLocked = _lockService.IsLocked(item.Key, item.IsProtocol);
            item.IsLocked = actualLocked;
            if (result.IsSystemProtected)
                item.IsProtectedBySystem = true;

            if (actualLocked && !string.IsNullOrWhiteSpace(item.CurrentProgId))
                _guardService.TrackLocked(item.Key, item.IsProtocol, item.CurrentProgId, item.CurrentAppName);
            else if (!actualLocked)
                _guardService.Untrack(item.Key);

            if (result.Success)
            {
                ShowBanner(actualLocked ? "已加锁" : "已解锁", result.Message, InfoBarSeverity.Success);
            }
            else
            {
                ShowBanner(
                    result.IsSystemProtected ? "受系统保护" : "操作提示",
                    result.Message,
                    result.IsSystemProtected ? InfoBarSeverity.Warning : InfoBarSeverity.Error);
            }

            UpdateCounts();
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    // ---------- Batch Assign Category ----------

    [RelayCommand]
    private void OpenBatchAssignDialog()
    {
        var targets = FilteredItems.ToList();
        if (targets.Count == 0)
        {
            ShowBanner("无需操作", "当前列表中没有可批量设置的格式。", InfoBarSeverity.Informational);
            return;
        }

        BatchCandidates.Clear();
        BatchAssignError = string.Empty;
        BatchTargetCount = targets.Count;
        BatchAutoLock = true;

        // Gather unique candidates across the filtered items, ordered by frequency then name
        var freq = new Dictionary<string, (AppCandidate Candidate, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in targets)
        {
            foreach (var c in item.Candidates)
            {
                string sig = GetAppSignature(c);
                if (freq.TryGetValue(sig, out var existing))
                    freq[sig] = (PreferBetterCandidate(existing.Candidate, c), existing.Count + 1);
                else
                    freq[sig] = (c, 1);
            }
        }

        foreach (var entry in freq.Values
                     .OrderByDescending(x => x.Count)
                     .ThenBy(x => x.Candidate.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            BatchCandidates.Add(entry.Candidate);
        }

        SelectedBatchCandidate = BatchCandidates.FirstOrDefault();
        IsBatchAssignDialogOpen = true;
    }

    [RelayCommand]
    private void BrowseBatchLocalApp()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择要批量应用的本地程序",
            Filter = "应用程序 (*.exe)|*.exe",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        var reg = _setter.EnsureLocalExecutableRegistered(dialog.FileName);
        if (!reg.Success)
        {
            BatchAssignError = reg.Error ?? "无法注册所选程序。";
            return;
        }

        var existing = BatchCandidates.FirstOrDefault(c =>
            string.Equals(c.ProgId, reg.ProgId, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(c.ExecutablePath) &&
             string.Equals(Path.GetFullPath(c.ExecutablePath.Trim('"')), Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase)));

        if (existing is not null)
        {
            SelectedBatchCandidate = existing;
        }
        else
        {
            var newCand = new AppCandidate
            {
                ProgId = reg.ProgId,
                DisplayName = reg.FriendlyName,
                ExecutablePath = dialog.FileName,
                IconSource = IconExtractor.GetIcon(null, dialog.FileName)
            };
            BatchCandidates.Insert(0, newCand);
            SelectedBatchCandidate = newCand;
        }

        BatchAssignError = string.Empty;
    }

    [RelayCommand]
    private void CancelBatchAssignDialog()
    {
        IsBatchAssignDialogOpen = false;
        BatchAssignError = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmBatchAssignAsync()
    {
        if (SelectedBatchCandidate is null)
        {
            BatchAssignError = "请先选择一个目标应用，或点击右侧浏览本地程序 (.exe)。";
            return;
        }

        var chosen = SelectedBatchCandidate;
        bool autoLock = BatchAutoLock;
        var targets = FilteredItems.ToList();
        IsBatchAssignDialogOpen = false;
        IsLoading = true;

        int successCount = 0;
        int protectedCount = 0;
        int failedCount = 0;
        int lockedCount = 0;

        try
        {
            using var suppress = _guardService.BeginSuppress();
            string chosenExeFile = GetExeFileName(chosen);

            await Task.Run(() =>
            {
                foreach (var item in targets)
                {
                    // Prefer an item's native ProgId if it points to the exact same executable or display name
                    var matchedLocal = item.Candidates.FirstOrDefault(c =>
                        (!string.IsNullOrEmpty(chosenExeFile) && string.Equals(GetExeFileName(c), chosenExeFile, StringComparison.OrdinalIgnoreCase)) ||
                        string.Equals(c.ProgId, chosen.ProgId, StringComparison.OrdinalIgnoreCase));

                    string targetProgId = matchedLocal?.ProgId ?? chosen.ProgId;
                    string targetName = matchedLocal?.DisplayName ?? chosen.DisplayName;

                    bool alreadySet = string.Equals(item.CurrentProgId, targetProgId, StringComparison.OrdinalIgnoreCase);
                    bool appliedOk = alreadySet;

                    if (!alreadySet)
                    {
                        var res = _setter.SetDefaultApp(
                            item.Key,
                            item.IsProtocol,
                            targetProgId,
                            targetName,
                            openSystemSettingsOnFailure: false);

                        if (res.Success)
                        {
                            appliedOk = true;
                            successCount++;
                        }
                        else if (res.RequiresSystemSettings)
                        {
                            protectedCount++;
                        }
                        else
                        {
                            failedCount++;
                        }
                    }
                    else
                    {
                        successCount++;
                    }

                    bool isLocked = _lockService.IsLocked(item.Key, item.IsProtocol);
                    if (autoLock && appliedOk)
                    {
                        var lockRes = _lockService.Lock(item.Key, item.IsProtocol);
                        isLocked = _lockService.IsLocked(item.Key, item.IsProtocol);
                        if (isLocked)
                        {
                            lockedCount++;
                            _guardService.TrackLocked(item.Key, item.IsProtocol, targetProgId, targetName);
                        }
                        else if (lockRes.IsSystemProtected)
                        {
                            protectedCount++;
                        }
                    }

                    var refreshed = _scanner.ScanSingle(new CatalogEntry(item.Key, item.IsProtocol, item.Category, item.Description, item.IsCustom));
                    Application.Current.Dispatcher.Invoke(() => ApplyRefreshedItem(item, refreshed));
                }
            });

            UpdateCounts();

            string summary = autoLock
                ? $"已将 {successCount} 项设为「{chosen.DisplayName}」，并锁定 {lockedCount} 项。"
                : $"已将 {successCount} 项设为「{chosen.DisplayName}」。";

            if (protectedCount > 0)
                summary += $" 另有 {protectedCount} 项受 Windows 11 系统保护，需在系统设置中手动更改。";
            if (failedCount > 0)
                summary += $" {failedCount} 项设置失败。";

            ShowBanner(
                protectedCount == 0 && failedCount == 0 ? "批量设置完成" : "批量设置部分完成",
                summary,
                protectedCount == 0 && failedCount == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ---------- Batch Lock / Unlock ----------

    [RelayCommand]
    private async Task LockCurrentCategoryAsync()
    {
        var targets = FilteredItems.Where(i => !i.IsLocked).ToList();
        if (targets.Count == 0)
        {
            ShowBanner("无需操作", "当前列表中的所有项都已处于锁定状态。", InfoBarSeverity.Informational);
            return;
        }

        IsLoading = true;
        int ok = 0, skipped = 0;
        try
        {
            using var suppress = _guardService.BeginSuppress();
            await Task.Run(() =>
            {
                foreach (var item in targets)
                {
                    var res = _lockService.Lock(item.Key, item.IsProtocol);
                    bool actual = _lockService.IsLocked(item.Key, item.IsProtocol);
                    if (actual && !string.IsNullOrWhiteSpace(item.CurrentProgId))
                        _guardService.TrackLocked(item.Key, item.IsProtocol, item.CurrentProgId, item.CurrentAppName);

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        item.IsLocked = actual;
                        if (res.IsSystemProtected)
                            item.IsProtectedBySystem = true;
                    });
                    if (res.Success) ok++;
                    else skipped++;
                }
            });

            UpdateCounts();
            if (skipped == 0)
                ShowBanner("批量锁定完成", $"已成功锁定 {ok} 项默认应用。", InfoBarSeverity.Success);
            else
                ShowBanner("批量锁定完成", $"已锁定 {ok} 项；另有 {skipped} 项受系统保护或暂无默认记录，已跳过。", InfoBarSeverity.Warning);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task UnlockCurrentCategoryAsync()
    {
        var targets = FilteredItems.Where(i => i.IsLocked).ToList();
        if (targets.Count == 0)
        {
            ShowBanner("无需操作", "当前列表中没有已锁定的项目。", InfoBarSeverity.Informational);
            return;
        }

        IsLoading = true;
        int ok = 0;
        try
        {
            using var suppress = _guardService.BeginSuppress();
            await Task.Run(() =>
            {
                foreach (var item in targets)
                {
                    var res = _lockService.Unlock(item.Key, item.IsProtocol);
                    bool actual = _lockService.IsLocked(item.Key, item.IsProtocol);
                    if (!actual)
                        _guardService.Untrack(item.Key);
                    Application.Current.Dispatcher.Invoke(() => item.IsLocked = actual);
                    if (res.Success && !actual) ok++;
                }
            });

            UpdateCounts();
            ShowBanner("批量解锁完成", $"已解锁 {ok} 项默认应用。", InfoBarSeverity.Success);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ---------- Logs & Backup ----------

    [RelayCommand]
    private void ClearLogs()
    {
        _guardService.ClearLogs();
        TamperLogs.Clear();
        TamperLogCount = 0;
        ShowBanner("已清空", "防篡改拦截日志已清空。", InfoBarSeverity.Informational);
    }

    [RelayCommand]
    private void ExportBackup()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "导出默认应用配置备份",
            Filter = "JSON 备份文件 (*.json)|*.json",
            FileName = $"DefApps-Backup-{DateTime.Now:yyyyMMdd}.json"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            BackupService.ExportToFile(dialog.FileName, _allItems);
            ShowBanner("导出成功", $"已将 {_allItems.Count} 项配置备份至 {Path.GetFileName(dialog.FileName)}。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowBanner("导出失败", ex.Message, InfoBarSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task ImportBackupAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "导入并恢复默认应用配置备份",
            Filter = "JSON 备份文件 (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
            return;

        IsLoading = true;
        try
        {
            var profile = BackupService.LoadFromFile(dialog.FileName);
            var res = await Task.Run(() =>
                BackupService.RestoreProfile(profile, _setter, _lockService, _guardService));

            await RefreshAsync();

            string msg = $"已恢复 {res.RestoredApps} 项默认应用，锁定 {res.LockedCount} 项。";
            if (res.SystemProtectedSkipped > 0)
                msg += $" {res.SystemProtectedSkipped} 项受系统保护已跳过。";
            if (res.FailedCount > 0)
                msg += $" {res.FailedCount} 项失败。";

            ShowBanner("恢复完成", msg, res.FailedCount == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
        }
        catch (Exception ex)
        {
            ShowBanner("导入失败", ex.Message, InfoBarSeverity.Error);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void OpenSystemSettings() => AssociationSetter.OpenSystemDefaultAppsSettings();

    // ---------- Custom Extensions ----------

    [RelayCommand]
    private void OpenAddDialog()
    {
        NewExtensionInput = string.Empty;
        NewDescriptionInput = string.Empty;
        NewEntryIsProtocol = false;
        AddDialogError = string.Empty;
        IsAddDialogOpen = true;
    }

    [RelayCommand]
    private void CancelAddDialog()
    {
        IsAddDialogOpen = false;
        AddDialogError = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmAddEntryAsync()
    {
        string raw = NewExtensionInput.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            AddDialogError = NewEntryIsProtocol ? "请输入协议名，例如 magnet" : "请输入文件后缀，例如 .psd";
            return;
        }

        string normalized = DefaultCatalog.NormalizeKey(raw, NewEntryIsProtocol);
        if (_allItems.Any(i => string.Equals(i.Key, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            AddDialogError = $"列表中已存在 {normalized}";
            return;
        }

        IsAddDialogOpen = false;
        IsLoading = true;
        try
        {
            var entry = DefaultCatalog.AddCustomEntry(normalized, NewEntryIsProtocol, NewDescriptionInput);
            var scanned = await Task.Run(() => _scanner.ScanSingle(entry));
            _allItems.Add(scanned);
            UpdateCounts();

            var customCat = Categories.FirstOrDefault(c => c.Category == AssociationCategory.Custom);
            if (customCat is not null && SelectedCategory?.Category != AssociationCategory.All)
                SelectCategory(customCat);
            else
                ApplyFilter();

            ShowBanner("添加成功", $"已添加 {scanned.Key}（当前默认：{scanned.CurrentAppName}）。", InfoBarSeverity.Success);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void RemoveCustomItem(FileAssociationItem? item)
    {
        if (item is null || !item.IsCustom) return;
        DefaultCatalog.RemoveCustomEntry(item.Key);
        _guardService.Untrack(item.Key);
        _allItems.Remove(item);
        UpdateCounts();
        ApplyFilter();
        ShowBanner("已移除", $"已从自定义列表中移除 {item.Key}。", InfoBarSeverity.Informational);
    }

    // ---------- Helpers ----------

    private void OnTamperDetected(TamperLogEntry entry)
    {
        Application.Current.Dispatcher.Invoke(() =>
        {
            TamperLogs.Insert(0, entry);
            TamperLogCount = TamperLogs.Count;

            var matchedItem = _allItems.FirstOrDefault(i =>
                string.Equals(i.Key, entry.Key, StringComparison.OrdinalIgnoreCase));
            if (matchedItem is not null)
            {
                var refreshed = _scanner.ScanSingle(new CatalogEntry(
                    matchedItem.Key, matchedItem.IsProtocol, matchedItem.Category, matchedItem.Description, matchedItem.IsCustom));
                ApplyRefreshedItem(matchedItem, refreshed);
                UpdateCounts();
            }
        });

        NotificationRequested?.Invoke(
            entry.RestoredSuccessfully ? "DefApps 已拦截篡改" : "DefApps 篡改提醒",
            entry.Message,
            !entry.RestoredSuccessfully);
    }

    private void ApplyFilter()
    {
        FilteredItems.Clear();

        var cat = SelectedCategory?.Category ?? AssociationCategory.All;
        string q = SearchText.Trim();

        IEnumerable<FileAssociationItem> query = _allItems;
        if (cat != AssociationCategory.All)
            query = query.Where(i => i.Category == cat);

        if (!string.IsNullOrEmpty(q))
        {
            query = query.Where(i =>
                i.Key.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                i.CurrentAppName.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var item in query)
            FilteredItems.Add(item);
    }

    private void UpdateCounts()
    {
        TotalItemCount = _allItems.Count;
        TotalLockedCount = _allItems.Count(i => i.IsLocked);

        foreach (var nav in Categories)
        {
            var subset = nav.Category == AssociationCategory.All
                ? _allItems
                : _allItems.Where(i => i.Category == nav.Category);
            nav.TotalCount = subset.Count();
            nav.LockedCount = subset.Count(i => i.IsLocked);
        }
    }

    private static void ApplyRefreshedItem(FileAssociationItem target, FileAssociationItem source)
    {
        target.SuppressSelectionChanged = true;
        try
        {
            target.CurrentProgId = source.CurrentProgId;
            target.CurrentAppName = source.CurrentAppName;
            target.CurrentAppIcon = source.CurrentAppIcon;
            target.IsLocked = source.IsLocked;
            target.IsProtectedBySystem = source.IsProtectedBySystem;

            target.Candidates.Clear();
            foreach (var c in source.Candidates)
                target.Candidates.Add(c);
            target.SelectedCandidate = source.SelectedCandidate;
        }
        finally
        {
            target.SuppressSelectionChanged = false;
        }
    }

    private static void RestoreSelectedCandidate(FileAssociationItem item)
    {
        item.SuppressSelectionChanged = true;
        try
        {
            item.SelectedCandidate = !string.IsNullOrWhiteSpace(item.CurrentProgId)
                ? item.Candidates.FirstOrDefault(c =>
                    string.Equals(c.ProgId, item.CurrentProgId, StringComparison.OrdinalIgnoreCase))
                : null;
        }
        finally
        {
            item.SuppressSelectionChanged = false;
        }
    }

    private static string GetAppSignature(AppCandidate c)
    {
        string exe = GetExeFileName(c);
        return !string.IsNullOrEmpty(exe) ? exe : c.DisplayName.ToLowerInvariant();
    }

    private static string GetExeFileName(AppCandidate c)
    {
        if (!string.IsNullOrWhiteSpace(c.ExecutablePath))
            return Path.GetFileName(c.ExecutablePath.Trim().Trim('"')).ToLowerInvariant();
        if (c.ProgId.StartsWith(@"Applications\", StringComparison.OrdinalIgnoreCase))
            return c.ProgId[@"Applications\".Length..].ToLowerInvariant();
        return string.Empty;
    }

    private static AppCandidate PreferBetterCandidate(AppCandidate a, AppCandidate b)
    {
        bool aIsAppExe = a.ProgId.StartsWith(@"Applications\", StringComparison.OrdinalIgnoreCase);
        bool bIsAppExe = b.ProgId.StartsWith(@"Applications\", StringComparison.OrdinalIgnoreCase);
        if (bIsAppExe && !aIsAppExe) return b;
        return a;
    }

    private void ShowBanner(string title, string message, InfoBarSeverity severity)
    {
        InfoBarTitle = title;
        InfoBarMessage = message;
        InfoBarSeverity = severity;
        IsInfoBarOpen = true;
    }

    public void Dispose()
    {
        _guardService.TamperDetected -= OnTamperDetected;
        _guardService.Dispose();
    }
}
