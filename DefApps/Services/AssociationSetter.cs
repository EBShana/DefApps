using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace DefApps.Services;

public sealed record SetAssociationResult(
    bool Success,
    bool RequiresSystemSettings,
    string Message);

public sealed record RegisteredExecutableResult(
    bool Success,
    string ProgId,
    string FriendlyName,
    string? Error);

public sealed class AssociationSetter
{
    private readonly AssociationLockService _lockService;
    private readonly AssociationScanner _scanner;

    public AssociationSetter(AssociationLockService lockService, AssociationScanner scanner)
    {
        _lockService = lockService;
        _scanner = scanner;
    }

    public RegisteredExecutableResult EnsureLocalExecutableRegistered(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return new RegisteredExecutableResult(false, string.Empty, string.Empty, "所选程序文件不存在。");

        string fullPath = Path.GetFullPath(exePath);
        string exeName = Path.GetFileName(fullPath);
        string progId = $@"Applications\{exeName}";

        string friendlyName = Path.GetFileNameWithoutExtension(fullPath);
        try
        {
            var info = FileVersionInfo.GetVersionInfo(fullPath);
            if (!string.IsNullOrWhiteSpace(info.FileDescription))
                friendlyName = info.FileDescription.Trim();
            else if (!string.IsNullOrWhiteSpace(info.ProductName))
                friendlyName = info.ProductName.Trim();
        }
        catch
        {
            // Keep filename fallback
        }

        try
        {
            using var appKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{progId}", writable: true);
            appKey?.SetValue("FriendlyAppName", friendlyName, RegistryValueKind.String);
            using var cmdKey = appKey?.CreateSubKey(@"shell\open\command", writable: true);
            cmdKey?.SetValue(null, $"\"{fullPath}\" \"%1\"", RegistryValueKind.String);
            return new RegisteredExecutableResult(true, progId, friendlyName, null);
        }
        catch (Exception ex)
        {
            return new RegisteredExecutableResult(false, string.Empty, string.Empty, $"注册本地程序失败：{ex.Message}");
        }
    }

    public SetAssociationResult RegisterAndSetLocalExecutable(
        string key,
        bool isProtocol,
        string exePath,
        bool openSystemSettingsOnFailure = true)
    {
        var reg = EnsureLocalExecutableRegistered(exePath);
        if (!reg.Success)
            return new SetAssociationResult(false, false, reg.Error ?? "注册本地程序失败。");

        return SetDefaultApp(key, isProtocol, reg.ProgId, reg.FriendlyName, openSystemSettingsOnFailure);
    }

    public SetAssociationResult SetDefaultApp(
        string key,
        bool isProtocol,
        string targetProgId,
        string targetDisplayName,
        bool openSystemSettingsOnFailure = true)
    {
        bool wasLocked = _lockService.IsLocked(key, isProtocol);
        string basePath = AssociationLockService.GetBaseKeyPath(key, isProtocol);

        if (wasLocked)
        {
            var unlockRes = _lockService.Unlock(key, isProtocol);
            if (!unlockRes.Success)
            {
                return FallbackToSystemSettings(key, isProtocol, wasLocked: false, openSystemSettingsOnFailure);
            }
        }

        try
        {
            string? userSid = GetCurrentUserSid();
            if (string.IsNullOrEmpty(userSid))
            {
                if (wasLocked) _lockService.Lock(key, isProtocol);
                return new SetAssociationResult(false, false, "无法获取当前用户 SID，修改失败。");
            }

            using (var parent = Registry.CurrentUser.CreateSubKey(basePath, writable: true))
            {
                if (parent is null)
                {
                    if (wasLocked) _lockService.Lock(key, isProtocol);
                    return FallbackToSystemSettings(key, isProtocol, wasLocked, openSystemSettingsOnFailure);
                }

                try { parent.DeleteSubKeyTree("UserChoiceLatest", throwOnMissingSubKey: false); } catch { /* ignore if blocked */ }
                parent.DeleteSubKeyTree("UserChoice", throwOnMissingSubKey: false);

                using var uc = parent.CreateSubKey("UserChoice", writable: true);
                if (uc is null)
                {
                    if (wasLocked) _lockService.Lock(key, isProtocol);
                    return FallbackToSystemSettings(key, isProtocol, wasLocked, openSystemSettingsOnFailure);
                }

                uc.SetValue("ProgId", targetProgId, RegistryValueKind.String);

                long? lastWrite = NativeMethods.GetHkcuKeyLastWriteTime($@"{basePath}\UserChoice");
                if (lastWrite is null)
                    throw new InvalidOperationException("无法读取 UserChoice 写入时间戳。");

                string hash = UserChoiceHash.Compute(key, userSid, targetProgId, lastWrite.Value);
                uc.SetValue("Hash", hash, RegistryValueKind.String);
            }

            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);

            var (actualProgId, _) = _scanner.ReadCurrentProgId(key, isProtocol);
            if (!string.Equals(actualProgId, targetProgId, StringComparison.OrdinalIgnoreCase))
            {
                return FallbackToSystemSettings(key, isProtocol, wasLocked, openSystemSettingsOnFailure);
            }

            if (wasLocked)
                _lockService.Lock(key, isProtocol);

            return new SetAssociationResult(
                true,
                false,
                wasLocked
                    ? $"已将 {key} 设为「{targetDisplayName}」并重新加锁。"
                    : $"已将 {key} 设为「{targetDisplayName}」。");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            return FallbackToSystemSettings(key, isProtocol, wasLocked, openSystemSettingsOnFailure);
        }
        catch (Exception ex)
        {
            if (wasLocked) _lockService.Lock(key, isProtocol);
            return new SetAssociationResult(false, false, $"修改 {key} 失败：{ex.Message}");
        }
    }

    public static void OpenSystemDefaultAppsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps")
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore settings launch failures
        }
    }

    private SetAssociationResult FallbackToSystemSettings(
        string key,
        bool isProtocol,
        bool wasLocked,
        bool openSystemSettings)
    {
        if (openSystemSettings)
            OpenSystemDefaultAppsSettings();

        if (wasLocked)
            _lockService.Lock(key, isProtocol);

        return new SetAssociationResult(
            false,
            true,
            openSystemSettings
                ? $"Windows 11 系统保护机制限制了直接修改 {key}，已为你打开系统默认应用设置页。在系统设置中更改后，点击本软件右上角「刷新」即可一键锁定。"
                : $"{key} 受 Windows 11 系统保护机制限制，需要在系统设置中手动更改。");
    }

    private static string? GetCurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value;
    }
}
