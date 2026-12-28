using System.IO;
using System.Text.Json;
using DefApps.Models;

namespace DefApps.Services;

public sealed record GuardedEntry(
    string Key,
    bool IsProtocol,
    string ExpectedProgId,
    string ExpectedAppName,
    DateTime LockedAt);

public sealed record TamperLogEntry(
    DateTime Timestamp,
    string Key,
    string HijackedToProgId,
    string RestoredToAppName,
    bool RestoredSuccessfully,
    string Message)
{
    public string TimestampText => Timestamp.ToString("yyyy-MM-dd HH:mm:ss");
    public string StatusText => RestoredSuccessfully ? "已自动恢复" : "需手动处理";
}

public sealed class RegistryGuardService : IDisposable
{
    private const int MaxLogEntries = 200;

    private static readonly string DefaultConfigDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DefApps");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly AssociationScanner _scanner;
    private readonly AssociationSetter _setter;
    private readonly AssociationLockService _lockService;
    private readonly string _guardPath;
    private readonly string _logPath;

    private readonly object _sync = new();
    private readonly Dictionary<string, GuardedEntry> _guarded = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TamperLogEntry> _logs = new();

    private int _suppressCount;
    private CancellationTokenSource? _cts;
    private Task? _watchTask;

    public bool IsRunning => _watchTask is { IsCompleted: false };

    public event Action<TamperLogEntry>? TamperDetected;

    public RegistryGuardService(
        AssociationScanner scanner,
        AssociationSetter setter,
        AssociationLockService lockService,
        string? storageDir = null)
    {
        _scanner = scanner;
        _setter = setter;
        _lockService = lockService;

        string dir = storageDir ?? DefaultConfigDir;
        _guardPath = Path.Combine(dir, "guard.json");
        _logPath = Path.Combine(dir, "tamper_log.json");

        LoadState();
    }

    public void TrackLocked(string key, bool isProtocol, string progId, string appName)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(progId))
            return;

        lock (_sync)
        {
            _guarded[key] = new GuardedEntry(
                key,
                isProtocol,
                progId,
                string.IsNullOrWhiteSpace(appName) ? progId : appName,
                DateTime.Now);
            SaveGuardedNoLock();
        }
    }

    public void Untrack(string key)
    {
        lock (_sync)
        {
            if (_guarded.Remove(key))
                SaveGuardedNoLock();
        }
    }

    public void SyncFromScannedItems(IEnumerable<FileAssociationItem> items)
    {
        bool changed = false;
        lock (_sync)
        {
            foreach (var item in items)
            {
                if (item.IsLocked && !string.IsNullOrWhiteSpace(item.CurrentProgId))
                {
                    if (!_guarded.ContainsKey(item.Key))
                    {
                        _guarded[item.Key] = new GuardedEntry(
                            item.Key,
                            item.IsProtocol,
                            item.CurrentProgId,
                            item.CurrentAppName,
                            DateTime.Now);
                        changed = true;
                    }
                }
            }

            if (changed)
                SaveGuardedNoLock();
        }
    }

    public IReadOnlyList<GuardedEntry> GetGuardedEntries()
    {
        lock (_sync)
            return _guarded.Values.ToList();
    }

    public IReadOnlyList<TamperLogEntry> GetLogs()
    {
        lock (_sync)
            return _logs.ToList();
    }

    public void ClearLogs()
    {
        lock (_sync)
        {
            _logs.Clear();
            SaveLogsNoLock();
        }
    }

    public IDisposable BeginSuppress()
    {
        Interlocked.Increment(ref _suppressCount);
        return new SuppressScope(this);
    }

    private sealed class SuppressScope : IDisposable
    {
        private RegistryGuardService? _owner;

        public SuppressScope(RegistryGuardService owner) => _owner = owner;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            if (owner is not null)
                Interlocked.Decrement(ref owner._suppressCount);
        }
    }

    public void Start()
    {
        lock (_sync)
        {
            if (_watchTask is { IsCompleted: false })
                return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _watchTask = Task.Run(() => WatchLoopAsync(token), token);
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        Task? task;
        lock (_sync)
        {
            cts = _cts;
            task = _watchTask;
            _cts = null;
            _watchTask = null;
        }

        if (cts is null) return;

        try
        {
            cts.Cancel();
            task?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Ignore cancellation exceptions
        }
        finally
        {
            cts.Dispose();
        }
    }

    private async Task WatchLoopAsync(CancellationToken token)
    {
        const string fileExtsPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";
        const string urlAssocPath = @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations";

        var openKeys = new List<IntPtr>();
        var events = new List<AutoResetEvent>();

        try
        {
            TryRegisterWatch(fileExtsPath, openKeys, events);
            TryRegisterWatch(urlAssocPath, openKeys, events);

            if (events.Count == 0)
                return;

            while (!token.IsCancellationRequested)
            {
                var handles = new WaitHandle[events.Count + 1];
                handles[0] = token.WaitHandle;
                for (int i = 0; i < events.Count; i++)
                    handles[i + 1] = events[i];

                int signaled = WaitHandle.WaitAny(handles);
                if (signaled == 0 || token.IsCancellationRequested)
                    break;

                int watchIdx = signaled - 1;
                if (watchIdx >= 0 && watchIdx < openKeys.Count)
                {
                    // Debounce burst registry writes
                    await Task.Delay(400, token).ConfigureAwait(false);

                    if (Volatile.Read(ref _suppressCount) == 0)
                        CheckAndRestoreGuardedEntries();

                    // Re-arm notification for the signaled key
                    ReArmWatch(openKeys[watchIdx], events[watchIdx]);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch
        {
            // Ignore watcher errors silently so background thread never crashes app
        }
        finally
        {
            foreach (var ev in events)
                ev.Dispose();
            foreach (var hKey in openKeys)
            {
                if (hKey != IntPtr.Zero)
                    NativeMethods.RegCloseKey(hKey);
            }
        }
    }

    private static void TryRegisterWatch(string subKeyPath, List<IntPtr> openKeys, List<AutoResetEvent> events)
    {
        int status = NativeMethods.RegOpenKeyExW(
            NativeMethods.HKEY_CURRENT_USER,
            subKeyPath,
            0,
            NativeMethods.KEY_NOTIFY,
            out IntPtr hKey);

        if (status != NativeMethods.ERROR_SUCCESS || hKey == IntPtr.Zero)
            return;

        var ev = new AutoResetEvent(false);
        if (ReArmWatch(hKey, ev))
        {
            openKeys.Add(hKey);
            events.Add(ev);
        }
        else
        {
            ev.Dispose();
            NativeMethods.RegCloseKey(hKey);
        }
    }

    private static bool ReArmWatch(IntPtr hKey, AutoResetEvent ev)
    {
        int status = NativeMethods.RegNotifyChangeKeyValue(
            hKey,
            bWatchSubtree: true,
            NativeMethods.REG_NOTIFY_CHANGE_NAME |
            NativeMethods.REG_NOTIFY_CHANGE_LAST_SET |
            NativeMethods.REG_NOTIFY_CHANGE_SECURITY,
            ev.SafeWaitHandle.DangerousGetHandle(),
            fAsynchronous: true);

        return status == NativeMethods.ERROR_SUCCESS;
    }

    private void CheckAndRestoreGuardedEntries()
    {
        List<GuardedEntry> snapshot;
        lock (_sync)
        {
            snapshot = _guarded.Values.ToList();
        }

        if (snapshot.Count == 0) return;

        using var suppress = BeginSuppress();

        foreach (var entry in snapshot)
        {
            var (actualProgId, _) = _scanner.ReadCurrentProgId(entry.Key, entry.IsProtocol);
            if (string.IsNullOrWhiteSpace(actualProgId))
                continue;

            if (string.Equals(actualProgId, entry.ExpectedProgId, StringComparison.OrdinalIgnoreCase))
            {
                // Still matches — ensure lock wasn't quietly removed
                if (!_lockService.IsLocked(entry.Key, entry.IsProtocol))
                    _lockService.Lock(entry.Key, entry.IsProtocol);
                continue;
            }

            // Tamper detected! Attempt automatic restore + re-lock
            var restoreRes = _setter.SetDefaultApp(
                entry.Key,
                entry.IsProtocol,
                entry.ExpectedProgId,
                entry.ExpectedAppName,
                openSystemSettingsOnFailure: false);

            _lockService.Lock(entry.Key, entry.IsProtocol);

            var logEntry = new TamperLogEntry(
                DateTime.Now,
                entry.Key,
                actualProgId,
                entry.ExpectedAppName,
                restoreRes.Success,
                restoreRes.Success
                    ? $"检测到 {entry.Key} 被篡改为「{actualProgId}」，已自动恢复为「{entry.ExpectedAppName}」并重新加锁。"
                    : $"检测到 {entry.Key} 被篡改为「{actualProgId}」，但受系统保护限制未能自动还原为「{entry.ExpectedAppName}」。");

            lock (_sync)
            {
                _logs.Insert(0, logEntry);
                if (_logs.Count > MaxLogEntries)
                    _logs.RemoveRange(MaxLogEntries, _logs.Count - MaxLogEntries);
                SaveLogsNoLock();
            }

            TamperDetected?.Invoke(logEntry);
        }
    }

    private void LoadState()
    {
        try
        {
            if (File.Exists(_guardPath))
            {
                var items = JsonSerializer.Deserialize<List<GuardedEntry>>(File.ReadAllText(_guardPath), JsonOptions);
                if (items is not null)
                {
                    foreach (var item in items)
                    {
                        if (!string.IsNullOrWhiteSpace(item.Key))
                            _guarded[item.Key] = item;
                    }
                }
            }
        }
        catch
        {
            // Ignore corrupt guard file
        }

        try
        {
            if (File.Exists(_logPath))
            {
                var logs = JsonSerializer.Deserialize<List<TamperLogEntry>>(File.ReadAllText(_logPath), JsonOptions);
                if (logs is not null)
                    _logs.AddRange(logs.Take(MaxLogEntries));
            }
        }
        catch
        {
            // Ignore corrupt log file
        }
    }

    private void SaveGuardedNoLock()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_guardPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(_guardPath, JsonSerializer.Serialize(_guarded.Values.ToList(), JsonOptions));
        }
        catch
        {
            // Ignore
        }
    }

    private void SaveLogsNoLock()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(_logPath, JsonSerializer.Serialize(_logs, JsonOptions));
        }
        catch
        {
            // Ignore
        }
    }

    public void Dispose()
    {
        Stop();
    }
}
