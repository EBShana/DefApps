using System.IO;
using System.Text.Json;
using DefApps.Models;

namespace DefApps.Services;

public sealed class BackupProfile
{
    public DateTime ExportedAt { get; set; } = DateTime.Now;
    public string MachineName { get; set; } = Environment.MachineName;
    public List<BackupItem> Items { get; set; } = new();
}

public sealed class BackupItem
{
    public string Key { get; set; } = string.Empty;
    public bool IsProtocol { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsCustom { get; set; }
    public string? ProgId { get; set; }
    public string AppName { get; set; } = string.Empty;
    public bool IsLocked { get; set; }
}

public sealed record BackupRestoreResult(
    int RestoredApps,
    int LockedCount,
    int SystemProtectedSkipped,
    int FailedCount);

public static class BackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static void ExportToFile(string filePath, IEnumerable<FileAssociationItem> items)
    {
        var profile = new BackupProfile
        {
            ExportedAt = DateTime.Now,
            MachineName = Environment.MachineName,
            Items = items.Select(i => new BackupItem
            {
                Key = i.Key,
                IsProtocol = i.IsProtocol,
                Description = i.Description,
                IsCustom = i.IsCustom,
                ProgId = i.CurrentProgId,
                AppName = i.CurrentAppName,
                IsLocked = i.IsLocked
            }).ToList()
        };

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(filePath, JsonSerializer.Serialize(profile, JsonOptions));
    }

    public static BackupProfile LoadFromFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        var profile = JsonSerializer.Deserialize<BackupProfile>(json, JsonOptions);
        if (profile?.Items is null)
            throw new InvalidDataException("备份文件格式无效。");
        return profile;
    }

    public static BackupRestoreResult RestoreProfile(
        BackupProfile profile,
        AssociationSetter setter,
        AssociationLockService lockService,
        RegistryGuardService guardService)
    {
        int restored = 0;
        int locked = 0;
        int protectedSkipped = 0;
        int failed = 0;

        using var suppress = guardService.BeginSuppress();

        foreach (var item in profile.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Key))
                continue;

            if (item.IsCustom)
                DefaultCatalog.AddCustomEntry(item.Key, item.IsProtocol, item.Description);

            if (!string.IsNullOrWhiteSpace(item.ProgId))
            {
                var setRes = setter.SetDefaultApp(
                    item.Key,
                    item.IsProtocol,
                    item.ProgId,
                    string.IsNullOrWhiteSpace(item.AppName) ? item.ProgId : item.AppName,
                    openSystemSettingsOnFailure: false);

                if (setRes.Success)
                    restored++;
                else if (setRes.RequiresSystemSettings)
                    protectedSkipped++;
                else
                    failed++;
            }

            if (item.IsLocked)
            {
                var lockRes = lockService.Lock(item.Key, item.IsProtocol);
                if (lockRes.Success)
                {
                    locked++;
                    if (!string.IsNullOrWhiteSpace(item.ProgId))
                        guardService.TrackLocked(item.Key, item.IsProtocol, item.ProgId, item.AppName);
                }
                else if (lockRes.IsSystemProtected)
                {
                    protectedSkipped++;
                }
            }
        }

        return new BackupRestoreResult(restored, locked, protectedSkipped, failed);
    }
}
