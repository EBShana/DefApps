using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Security;
using DefApps.Models;
using Microsoft.Win32;

namespace DefApps.Services;

public sealed class AssociationScanner
{
    private readonly AssociationLockService _lockService;
    private ScanIndex? _lastIndex;

    private sealed class ScanIndex
    {
        public Dictionary<string, HashSet<string>> RegisteredFileApps { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HashSet<string>> RegisteredUrlApps { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HashSet<string>> AppSupportedTypes { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HashSet<string>> SystemAssocByPerceivedType { get; } = new(StringComparer.OrdinalIgnoreCase);
        public ConcurrentDictionary<string, AppCandidate?> ProgIdCache { get; } = new(StringComparer.OrdinalIgnoreCase);

        public static ScanIndex Build()
        {
            var index = new ScanIndex();
            index.IndexRegisteredApplications(Registry.LocalMachine);
            index.IndexRegisteredApplications(Registry.CurrentUser);
            index.IndexApplicationSupportedTypes();
            index.IndexSystemFileAssociations();
            return index;
        }

        private void IndexRegisteredApplications(RegistryKey root)
        {
            try
            {
                using var regApps = root.OpenSubKey(@"SOFTWARE\RegisteredApplications", writable: false);
                if (regApps is null) return;

                foreach (string appName in regApps.GetValueNames())
                {
                    string? capPath = regApps.GetValue(appName) as string;
                    if (string.IsNullOrWhiteSpace(capPath))
                        continue;

                    IndexCapabilitiesMap(root, $@"{capPath}\FileAssociations", RegisteredFileApps);
                    IndexCapabilitiesMap(root, $@"{capPath}\URLAssociations", RegisteredUrlApps);
                }
            }
            catch
            {
                // Ignore
            }
        }

        private static void IndexCapabilitiesMap(RegistryKey root, string subKeyPath, Dictionary<string, HashSet<string>> target)
        {
            try
            {
                using var assocKey = root.OpenSubKey(subKeyPath, writable: false);
                if (assocKey is null) return;

                foreach (string valueName in assocKey.GetValueNames())
                {
                    if (string.IsNullOrWhiteSpace(valueName)) continue;
                    string? progId = assocKey.GetValue(valueName) as string;
                    if (string.IsNullOrWhiteSpace(progId)) continue;

                    AddToMap(target, valueName.Trim(), progId.Trim());
                }
            }
            catch
            {
                // Ignore
            }
        }

        private void IndexApplicationSupportedTypes()
        {
            try
            {
                using var appsKey = Registry.ClassesRoot.OpenSubKey("Applications", writable: false);
                if (appsKey is null) return;

                foreach (string exeName in appsKey.GetSubKeyNames())
                {
                    if (string.IsNullOrWhiteSpace(exeName)) continue;
                    string progId = $@"Applications\{exeName}";

                    try
                    {
                        using var supportedKey = appsKey.OpenSubKey($@"{exeName}\SupportedTypes", writable: false);
                        if (supportedKey is null) continue;

                        foreach (string ext in supportedKey.GetValueNames())
                        {
                            if (!string.IsNullOrWhiteSpace(ext) && ext.StartsWith('.'))
                                AddToMap(AppSupportedTypes, ext.Trim(), progId);
                        }
                    }
                    catch
                    {
                        // Ignore
                    }
                }
            }
            catch
            {
                // Ignore
            }
        }

        private void IndexSystemFileAssociations()
        {
            string[] perceivedTypes = { "image", "video", "audio", "text", "document", "compressed" };
            foreach (string type in perceivedTypes)
            {
                try
                {
                    using var baseKey = Registry.ClassesRoot.OpenSubKey($@"SystemFileAssociations\{type}", writable: false);
                    if (baseKey is null) continue;

                    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    ReadOpenWithProgids(baseKey, "OpenWithProgids", set);
                    ReadOpenWithList(baseKey, "OpenWithList", set);

                    if (set.Count > 0)
                        SystemAssocByPerceivedType[type] = set;
                }
                catch
                {
                    // Ignore
                }
            }
        }

        private static void AddToMap(Dictionary<string, HashSet<string>> map, string key, string value)
        {
            if (!map.TryGetValue(key, out var set))
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                map[key] = set;
            }
            set.Add(value);
        }
    }

    public AssociationScanner(AssociationLockService lockService)
    {
        _lockService = lockService;
    }

    public List<FileAssociationItem> ScanAll(IEnumerable<CatalogEntry> entries)
    {
        var index = ScanIndex.Build();
        _lastIndex = index;

        var entryList = entries.ToList();
        var results = new List<FileAssociationItem>(entryList.Count);

        foreach (var entry in entryList)
        {
            results.Add(ScanSingleCore(entry, index));
        }

        // Same-category sharing for Applications\<exe> handlers (fixes e.g. mpv.exe missing on .avi)
        ShareCategoryApplications(results);

        return results;
    }

    public FileAssociationItem ScanSingle(CatalogEntry entry)
    {
        var index = _lastIndex ?? ScanIndex.Build();
        _lastIndex = index;
        return ScanSingleCore(entry, index);
    }

    private FileAssociationItem ScanSingleCore(CatalogEntry entry, ScanIndex index)
    {
        var (currentProgId, isSystemProtected) = ReadCurrentProgId(entry.Key, entry.IsProtocol);
        var candidates = EnumerateCandidates(entry, currentProgId, index);
        bool isLocked = _lockService.IsLocked(entry.Key, entry.IsProtocol);

        var activeCandidate = !string.IsNullOrWhiteSpace(currentProgId)
            ? candidates.FirstOrDefault(c => string.Equals(c.ProgId, currentProgId, StringComparison.OrdinalIgnoreCase))
            : null;

        var item = new FileAssociationItem
        {
            Key = entry.Key,
            IsProtocol = entry.IsProtocol,
            Category = entry.Category,
            Description = entry.Description,
            IsCustom = entry.IsCustom,
            CurrentProgId = currentProgId,
            CurrentAppName = activeCandidate?.DisplayName
                             ?? (!string.IsNullOrWhiteSpace(currentProgId) ? currentProgId : "未设置"),
            CurrentAppIcon = activeCandidate?.IconSource,
            IsLocked = isLocked,
            IsProtectedBySystem = isSystemProtected
        };

        item.SuppressSelectionChanged = true;
        foreach (var c in candidates)
            item.Candidates.Add(c);
        item.SelectedCandidate = activeCandidate;
        item.SuppressSelectionChanged = false;

        return item;
    }

    private static void ShareCategoryApplications(List<FileAssociationItem> items)
    {
        var shareableCategories = new[]
        {
            AssociationCategory.Browser,
            AssociationCategory.Image,
            AssociationCategory.Video,
            AssociationCategory.Audio,
            AssociationCategory.Document,
            AssociationCategory.Archive,
            AssociationCategory.TextCode
        };

        foreach (var category in shareableCategories)
        {
            var group = items.Where(i => i.Category == category && !i.IsProtocol).ToList();
            if (group.Count <= 1) continue;

            // Collect all Applications\*.exe candidates observed anywhere in this category
            var sharedByExe = new Dictionary<string, AppCandidate>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in group)
            {
                foreach (var c in item.Candidates)
                {
                    if (!c.ProgId.StartsWith(@"Applications\", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string dedupeKey = GetCandidateExeKey(c);
                    if (!sharedByExe.ContainsKey(dedupeKey))
                        sharedByExe[dedupeKey] = c;
                }
            }

            if (sharedByExe.Count == 0) continue;

            foreach (var item in group)
            {
                var existingKeys = new HashSet<string>(
                    item.Candidates.Select(GetCandidateExeKey),
                    StringComparer.OrdinalIgnoreCase);
                var existingProgIds = new HashSet<string>(
                    item.Candidates.Select(c => c.ProgId),
                    StringComparer.OrdinalIgnoreCase);

                var added = new List<AppCandidate>();
                foreach (var shared in sharedByExe.Values)
                {
                    string key = GetCandidateExeKey(shared);
                    if (existingProgIds.Contains(shared.ProgId) || existingKeys.Contains(key))
                        continue;

                    added.Add(shared);
                    existingKeys.Add(key);
                    existingProgIds.Add(shared.ProgId);
                }

                if (added.Count == 0) continue;

                item.SuppressSelectionChanged = true;
                try
                {
                    var active = item.SelectedCandidate;
                    var merged = item.Candidates.Concat(added)
                        .OrderByDescending(c => string.Equals(c.ProgId, item.CurrentProgId, StringComparison.OrdinalIgnoreCase))
                        .ThenBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                        .ToList();

                    item.Candidates.Clear();
                    foreach (var c in merged)
                        item.Candidates.Add(c);
                    item.SelectedCandidate = active;
                }
                finally
                {
                    item.SuppressSelectionChanged = false;
                }
            }
        }
    }

    public (string? ProgId, bool IsSystemProtected) ReadCurrentProgId(string key, bool isProtocol)
    {
        bool protectedHit = false;
        string basePath = AssociationLockService.GetBaseKeyPath(key, isProtocol);

        // 1. Win11 24H2 / 25H2: UserChoiceLatest\ProgId
        try
        {
            using var latestKey = Registry.CurrentUser.OpenSubKey($@"{basePath}\UserChoiceLatest\ProgId", writable: false);
            var progId = latestKey?.GetValue("ProgId") as string;
            if (!string.IsNullOrWhiteSpace(progId))
                return (progId.Trim(), false);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            protectedHit = true;
        }

        // 2. Classic UserChoice
        try
        {
            using var ucKey = Registry.CurrentUser.OpenSubKey($@"{basePath}\UserChoice", writable: false);
            var progId = ucKey?.GetValue("ProgId") as string;
            if (!string.IsNullOrWhiteSpace(progId))
                return (progId.Trim(), protectedHit);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            protectedHit = true;
        }

        // 3. Fallback: AssocQueryStringW
        var flags = isProtocol ? NativeMethods.ASSOCF.Is_Protocol : NativeMethods.ASSOCF.None;
        var fallbackProgId = NativeMethods.QueryAssocString(flags, NativeMethods.ASSOCSTR.ProgID, key);
        if (!string.IsNullOrWhiteSpace(fallbackProgId))
            return (fallbackProgId, protectedHit);

        // 4. HKCR\<key> default value fallback
        if (!isProtocol)
        {
            try
            {
                using var hkcrKey = Registry.ClassesRoot.OpenSubKey(key, writable: false);
                var defProgId = hkcrKey?.GetValue(null) as string;
                if (!string.IsNullOrWhiteSpace(defProgId))
                    return (defProgId.Trim(), protectedHit);
            }
            catch
            {
                // Ignore
            }
        }

        return (null, protectedHit);
    }

    private List<AppCandidate> EnumerateCandidates(CatalogEntry entry, string? currentProgId, ScanIndex index)
    {
        var progIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(currentProgId))
            progIds.Add(currentProgId.Trim());

        if (!entry.IsProtocol)
        {
            string basePath = AssociationLockService.GetBaseKeyPath(entry.Key, false);

            // HKCU FileExts OpenWithProgids & OpenWithList
            try
            {
                using var hkcuExt = Registry.CurrentUser.OpenSubKey(basePath, writable: false);
                if (hkcuExt is not null)
                {
                    ReadOpenWithProgids(hkcuExt, "OpenWithProgids", progIds);
                    ReadOpenWithList(hkcuExt, "OpenWithList", progIds);
                }
            }
            catch
            {
                // Ignore
            }

            // HKCR <ext> default, OpenWithProgids & OpenWithList
            string? perceivedType = null;
            try
            {
                using var hkcrExt = Registry.ClassesRoot.OpenSubKey(entry.Key, writable: false);
                if (hkcrExt is not null)
                {
                    var defVal = hkcrExt.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(defVal))
                        progIds.Add(defVal.Trim());

                    perceivedType = (hkcrExt.GetValue("PerceivedType") as string)?.Trim().ToLowerInvariant();
                    ReadOpenWithProgids(hkcrExt, "OpenWithProgids", progIds);
                    ReadOpenWithList(hkcrExt, "OpenWithList", progIds);
                }
            }
            catch
            {
                // Ignore
            }

            // RegisteredApplications
            if (index.RegisteredFileApps.TryGetValue(entry.Key, out var regApps))
            {
                foreach (var p in regApps) progIds.Add(p);
            }

            // HKCR\Applications\<exe>\SupportedTypes
            if (index.AppSupportedTypes.TryGetValue(entry.Key, out var supported))
            {
                foreach (var p in supported) progIds.Add(p);
            }

            // HKCR\SystemFileAssociations\<perceivedType>
            if (string.IsNullOrEmpty(perceivedType))
                perceivedType = entry.Category.ToPerceivedType();

            if (!string.IsNullOrEmpty(perceivedType) &&
                index.SystemAssocByPerceivedType.TryGetValue(perceivedType, out var sysApps))
            {
                foreach (var p in sysApps) progIds.Add(p);
            }
        }
        else
        {
            if (index.RegisteredUrlApps.TryGetValue(entry.Key, out var regUrls))
            {
                foreach (var p in regUrls) progIds.Add(p);
            }
        }

        // Resolve each ProgId using the shared cache
        var rawCandidates = new List<AppCandidate>();
        foreach (string progId in progIds)
        {
            bool isCurrent = string.Equals(progId, currentProgId, StringComparison.OrdinalIgnoreCase);
            AppCandidate? candidate;

            if (isCurrent)
            {
                candidate = ResolveCandidate(progId, entry.Key, entry.IsProtocol, isCurrent: true);
                if (candidate is not null && !index.ProgIdCache.ContainsKey(progId))
                    index.ProgIdCache.TryAdd(progId, candidate);
            }
            else
            {
                candidate = index.ProgIdCache.GetOrAdd(
                    progId,
                    id => ResolveCandidate(id, entry.Key, entry.IsProtocol, isCurrent: false));
            }

            if (candidate is not null)
                rawCandidates.Add(candidate);
        }

        // Deduplicate by DisplayName + ExecutablePath while keeping active ProgId first
        var ordered = rawCandidates
            .OrderByDescending(c => string.Equals(c.ProgId, currentProgId, StringComparison.OrdinalIgnoreCase))
            .ThenBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase);

        var deduped = new List<AppCandidate>();
        var seenApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenProgIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var c in ordered)
        {
            bool isCurrent = string.Equals(c.ProgId, currentProgId, StringComparison.OrdinalIgnoreCase);
            if (!seenProgIds.Add(c.ProgId))
                continue;

            string appSig = !string.IsNullOrWhiteSpace(c.ExecutablePath)
                ? $"{c.DisplayName}|{c.ExecutablePath}"
                : c.ProgId;

            if (isCurrent || seenApps.Add(appSig))
                deduped.Add(c);
        }

        return deduped;
    }

    private static void ReadOpenWithProgids(RegistryKey parent, string subKeyName, HashSet<string> target)
    {
        try
        {
            using var rk = parent.OpenSubKey(subKeyName, writable: false);
            if (rk is null) return;

            foreach (string name in rk.GetValueNames())
            {
                if (!string.IsNullOrWhiteSpace(name))
                    target.Add(name.Trim());
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static void ReadOpenWithList(RegistryKey parent, string subKeyName, HashSet<string> target)
    {
        try
        {
            using var rk = parent.OpenSubKey(subKeyName, writable: false);
            if (rk is null) return;

            // Single-value subkey format (HKCU\...\OpenWithList)
            foreach (string name in rk.GetValueNames())
            {
                if (string.Equals(name, "MRUList", StringComparison.OrdinalIgnoreCase))
                    continue;

                string? val = rk.GetValue(name) as string;
                if (string.IsNullOrWhiteSpace(val)) continue;
                val = val.Trim();

                if (val.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    target.Add($@"Applications\{val}");
                else
                    target.Add(val);
            }

            // Subkey-name format (HKCR\.ext\OpenWithList\app.exe)
            foreach (string subName in rk.GetSubKeyNames())
            {
                if (string.IsNullOrWhiteSpace(subName)) continue;
                string val = subName.Trim();
                if (val.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    target.Add($@"Applications\{val}");
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static AppCandidate? ResolveCandidate(string progId, string assocKey, bool isProtocol, bool isCurrent)
    {
        string? exePath = null;
        string? iconSpec = null;
        string? displayName = null;

        try
        {
            using var progKey = Registry.ClassesRoot.OpenSubKey(progId, writable: false);
            if (progKey is not null)
            {
                using var appSub = progKey.OpenSubKey("Application", writable: false);
                if (appSub is not null)
                {
                    displayName = CleanDisplayName(appSub.GetValue("ApplicationName") as string);
                    iconSpec = appSub.GetValue("ApplicationIcon") as string;
                }

                if (string.IsNullOrWhiteSpace(iconSpec))
                {
                    using var iconSub = progKey.OpenSubKey("DefaultIcon", writable: false);
                    iconSpec = iconSub?.GetValue(null) as string;
                }

                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = CleanDisplayName(progKey.GetValue("FriendlyAppName") as string)
                                  ?? CleanDisplayName(progKey.GetValue("FriendlyTypeName") as string);
                }

                using var cmdSub = progKey.OpenSubKey(@"shell\open\command", writable: false);
                string? cmd = cmdSub?.GetValue(null) as string;
                if (!string.IsNullOrWhiteSpace(cmd))
                    exePath = ExtractExecutableFromCommand(cmd);
            }
        }
        catch
        {
            // Ignore
        }

        // Supplement via AssocQueryStringW if missing
        bool isAppExeProgId = progId.StartsWith(@"Applications\", StringComparison.OrdinalIgnoreCase);
        var flags = isAppExeProgId
            ? NativeMethods.ASSOCF.Init_ByExeName
            : NativeMethods.ASSOCF.IgnoreBaseClass;
        string queryTarget = isAppExeProgId ? progId[@"Applications\".Length..] : progId;

        if (string.IsNullOrWhiteSpace(exePath))
            exePath = NativeMethods.QueryAssocString(flags, NativeMethods.ASSOCSTR.Executable, queryTarget);

        if (string.IsNullOrWhiteSpace(iconSpec))
            iconSpec = NativeMethods.QueryAssocString(flags, NativeMethods.ASSOCSTR.DefaultIcon, queryTarget);

        if (string.IsNullOrWhiteSpace(displayName))
            displayName = CleanDisplayName(NativeMethods.QueryAssocString(flags, NativeMethods.ASSOCSTR.FriendlyAppName, queryTarget));

        // Guard against Windows returning the generic "选取应用" / "Pick an app" fallback for Applications\*.exe
        if (isAppExeProgId && IsGenericPlaceholderName(displayName))
            displayName = null;

        if (isCurrent)
        {
            var activeFlags = isProtocol ? NativeMethods.ASSOCF.Is_Protocol : NativeMethods.ASSOCF.None;
            if (string.IsNullOrWhiteSpace(exePath))
                exePath = NativeMethods.QueryAssocString(activeFlags, NativeMethods.ASSOCSTR.Executable, assocKey);
            if (string.IsNullOrWhiteSpace(iconSpec))
                iconSpec = NativeMethods.QueryAssocString(activeFlags, NativeMethods.ASSOCSTR.DefaultIcon, assocKey);
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = CleanDisplayName(NativeMethods.QueryAssocString(activeFlags, NativeMethods.ASSOCSTR.FriendlyAppName, assocKey));
        }

        if (IsGenericPlaceholderName(displayName) && !string.IsNullOrWhiteSpace(exePath))
            displayName = GetExeFriendlyName(exePath);

        // Filter out broken/non-existent entries unless currently active
        if (!isCurrent)
        {
            if (string.IsNullOrWhiteSpace(exePath) && string.IsNullOrWhiteSpace(displayName))
                return null;

            if (isAppExeProgId && (string.IsNullOrWhiteSpace(exePath) || !File.Exists(Environment.ExpandEnvironmentVariables(exePath.Trim().Trim('"')))))
                return null;
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = progId.StartsWith("AppX", StringComparison.OrdinalIgnoreCase)
                ? $"Windows 应用 ({progId[..Math.Min(10, progId.Length)]}...)"
                : isAppExeProgId
                    ? Path.GetFileNameWithoutExtension(queryTarget)
                    : progId;
        }

        var icon = IconExtractor.GetIcon(iconSpec, exePath);

        return new AppCandidate
        {
            ProgId = progId,
            DisplayName = displayName,
            ExecutablePath = exePath,
            IconSource = icon
        };
    }

    private static string GetCandidateExeKey(AppCandidate c)
    {
        if (!string.IsNullOrWhiteSpace(c.ExecutablePath))
            return Path.GetFileName(c.ExecutablePath.Trim().Trim('"')).ToLowerInvariant();
        if (c.ProgId.StartsWith(@"Applications\", StringComparison.OrdinalIgnoreCase))
            return c.ProgId[@"Applications\".Length..].ToLowerInvariant();
        return c.ProgId.ToLowerInvariant();
    }

    private static string? CleanDisplayName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        string s = raw.Trim();
        if (s.StartsWith("@", StringComparison.Ordinal))
            return null;

        return s;
    }

    private static bool IsGenericPlaceholderName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return true;

        return name.Trim() is "选取应用" or "选择应用" or "Pick an app" or "Open with" or "未知应用";
    }

    private static string? ExtractExecutableFromCommand(string command)
    {
        string cmd = Environment.ExpandEnvironmentVariables(command.Trim());
        if (string.IsNullOrEmpty(cmd))
            return null;

        if (cmd.StartsWith('"'))
        {
            int endQuote = cmd.IndexOf('"', 1);
            if (endQuote > 1)
                return cmd[1..endQuote];
        }

        int exeIdx = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0)
            return cmd[..(exeIdx + 4)].Trim();

        int spaceIdx = cmd.IndexOf(' ');
        return spaceIdx > 0 ? cmd[..spaceIdx] : cmd;
    }

    private static string? GetExeFriendlyName(string exePath)
    {
        try
        {
            string expanded = Environment.ExpandEnvironmentVariables(exePath.Trim().Trim('"'));
            if (!File.Exists(expanded))
                return null;

            var info = FileVersionInfo.GetVersionInfo(expanded);
            if (!string.IsNullOrWhiteSpace(info.FileDescription))
                return info.FileDescription.Trim();
            if (!string.IsNullOrWhiteSpace(info.ProductName))
                return info.ProductName.Trim();
            return Path.GetFileNameWithoutExtension(expanded);
        }
        catch
        {
            return null;
        }
    }
}
