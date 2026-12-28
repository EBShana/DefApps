using System.Security.AccessControl;
using System.Security.Principal;
using System.Security;
using Microsoft.Win32;

namespace DefApps.Services;

public sealed record LockOperationResult(
    bool Success,
    string Message,
    bool IsSystemProtected = false);

public sealed class AssociationLockService
{
    private const RegistryRights DenyRights =
        RegistryRights.SetValue | RegistryRights.CreateSubKey | RegistryRights.Delete;

    private readonly SecurityIdentifier _currentUserSid;

    public AssociationLockService()
    {
        using var identity = WindowsIdentity.GetCurrent();
        _currentUserSid = identity.User ?? throw new InvalidOperationException("无法获取当前用户 SID。");
    }

    public static string GetBaseKeyPath(string key, bool isProtocol)
    {
        return isProtocol
            ? $@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{key}"
            : $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{key}";
    }

    public static IReadOnlyList<string> GetTargetSubKeyPaths(string baseKeyPath)
    {
        return new[]
        {
            $@"{baseKeyPath}\UserChoice",
            $@"{baseKeyPath}\UserChoiceLatest",
            $@"{baseKeyPath}\UserChoiceLatest\ProgId"
        };
    }

    public bool IsLocked(string key, bool isProtocol)
    {
        return IsBasePathLocked(GetBaseKeyPath(key, isProtocol));
    }

    public bool IsBasePathLocked(string baseKeyPath)
    {
        foreach (string subPath in GetTargetSubKeyPaths(baseKeyPath))
        {
            if (IsSubKeyLocked(subPath))
                return true;
        }
        return false;
    }

    public bool IsSubKeyLocked(string subKeyPath)
    {
        try
        {
            using var rk = Registry.CurrentUser.OpenSubKey(
                subKeyPath,
                RegistryKeyPermissionCheck.ReadSubTree,
                RegistryRights.ReadPermissions);

            if (rk is null)
                return false;

            var security = rk.GetAccessControl(AccessControlSections.Access);
            var rules = security.GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier));

            foreach (RegistryAccessRule rule in rules)
            {
                if (rule.AccessControlType == AccessControlType.Deny &&
                    rule.IdentityReference.Equals(_currentUserSid) &&
                    (rule.RegistryRights & RegistryRights.SetValue) == RegistryRights.SetValue)
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            // Cannot read permissions — treat as not user-locked (system protected)
            return false;
        }
    }

    public LockOperationResult Lock(string key, bool isProtocol)
    {
        return LockBasePath(GetBaseKeyPath(key, isProtocol), key);
    }

    public LockOperationResult LockBasePath(string baseKeyPath, string displayKey)
    {
        int lockedCount = 0;
        bool systemProtected = false;
        string? lastError = null;

        foreach (string subPath in GetTargetSubKeyPaths(baseKeyPath))
        {
            var result = LockSingleSubKey(subPath);
            if (result == SubKeyResult.Applied)
                lockedCount++;
            else if (result == SubKeyResult.SystemProtected)
                systemProtected = true;
            else if (result == SubKeyResult.Error)
                lastError ??= $"无法锁定 {subPath}";
        }

        if (lockedCount > 0)
        {
            return new LockOperationResult(
                true,
                $"已锁定 {displayKey} 的默认应用设置。",
                IsSystemProtected: systemProtected);
        }

        if (systemProtected)
        {
            return new LockOperationResult(
                false,
                $"{displayKey} 受 Windows 系统内核保护，当前无法直接添加权限锁。",
                IsSystemProtected: true);
        }

        return new LockOperationResult(
            false,
            lastError ?? $"{displayKey} 尚未设置系统默认记录，请先在下拉框中选择应用或到系统设置中指定一次。");
    }

    public LockOperationResult Unlock(string key, bool isProtocol)
    {
        return UnlockBasePath(GetBaseKeyPath(key, isProtocol), key);
    }

    public LockOperationResult UnlockBasePath(string baseKeyPath, string displayKey)
    {
        int touchedCount = 0;
        bool systemProtected = false;

        foreach (string subPath in GetTargetSubKeyPaths(baseKeyPath))
        {
            var result = UnlockSingleSubKey(subPath);
            if (result == SubKeyResult.Applied)
                touchedCount++;
            else if (result == SubKeyResult.SystemProtected)
                systemProtected = true;
        }

        if (touchedCount > 0 || !systemProtected)
            return new LockOperationResult(true, $"已解锁 {displayKey}。", IsSystemProtected: systemProtected);

        return new LockOperationResult(
            false,
            $"{displayKey} 受 Windows 系统保护，无法修改权限。",
            IsSystemProtected: true);
    }

    private enum SubKeyResult
    {
        NotFound,
        Applied,
        SystemProtected,
        Error
    }

    private SubKeyResult LockSingleSubKey(string subKeyPath)
    {
        try
        {
            using var rk = Registry.CurrentUser.OpenSubKey(
                subKeyPath,
                RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ReadPermissions | RegistryRights.ChangePermissions);

            if (rk is null)
                return SubKeyResult.NotFound;

            var security = rk.GetAccessControl(AccessControlSections.Access);

            // Remove existing deny rules for current user first so rules don't duplicate
            RemoveUserDenyRules(security);

            var denyRule = new RegistryAccessRule(
                _currentUserSid,
                DenyRights,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Deny);

            security.AddAccessRule(denyRule);
            rk.SetAccessControl(security);
            return SubKeyResult.Applied;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            return SubKeyResult.SystemProtected;
        }
        catch
        {
            return SubKeyResult.Error;
        }
    }

    private SubKeyResult UnlockSingleSubKey(string subKeyPath)
    {
        try
        {
            using var rk = Registry.CurrentUser.OpenSubKey(
                subKeyPath,
                RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ReadPermissions | RegistryRights.ChangePermissions);

            if (rk is null)
                return SubKeyResult.NotFound;

            var security = rk.GetAccessControl(AccessControlSections.Access);
            if (RemoveUserDenyRules(security))
            {
                rk.SetAccessControl(security);
                return SubKeyResult.Applied;
            }

            return SubKeyResult.NotFound;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            return SubKeyResult.SystemProtected;
        }
        catch
        {
            return SubKeyResult.Error;
        }
    }

    private bool RemoveUserDenyRules(RegistrySecurity security)
    {
        bool changed = false;
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier));
        var toRemove = new List<RegistryAccessRule>();

        foreach (RegistryAccessRule rule in rules)
        {
            if (rule.AccessControlType == AccessControlType.Deny &&
                rule.IdentityReference.Equals(_currentUserSid))
            {
                toRemove.Add(rule);
            }
        }

        foreach (var rule in toRemove)
        {
            security.RemoveAccessRuleSpecific(rule);
            changed = true;
        }

        return changed;
    }
}
