using System.Diagnostics;
using System.IO;
using System.Security;
using DefApps.Models;
using DefApps.Services;
using Microsoft.Win32;
using Xunit.Abstractions;

namespace DefApps.Tests;

public sealed class DefAppsTests
{
    private readonly ITestOutputHelper _output;

    public DefAppsTests(ITestOutputHelper output)
    {
        _output = output;
    }
    [Theory]
    [InlineData(".zip", "Bandizip.zip", "01dd796010ffbe00", "edsZtp+W6gM=")]
    [InlineData(".txt", "txtfile", "01dd796ceb2ce600", "tMmA+q2SFgQ=")]
    [InlineData(".pdf", "KWPS.PDF.9", "01dd7fed908b2e00", "ISkoZiHAN/Y=")]
    [InlineData(".jpg", "WPS.PIC.jpg", "01dd909f7f3eba00", "iKXiltIPWAs=")]
    [InlineData(".mp4", "QuarkCloudDriveHTM.mp4", "01dd8304d0f7ee00", "36/eI0W5Y8A=")]
    public void UserChoiceHash_MatchesKnownWindowsVectors(
        string ext,
        string progId,
        string hexDate,
        string expectedHash)
    {
        const string sid = "S-1-5-21-3477691461-1722000451-3116665213-1001";
        string actual = UserChoiceHash.ComputeWithHexDate(ext, sid, progId, hexDate);
        Assert.Equal(expectedHash, actual);
    }

    [Fact]
    public void AssociationLockService_LocksAndUnlocksTempKey()
    {
        const string tempBase = @"Software\DefApps_UnitTest_Temp";
        const string tempUserChoice = $@"{tempBase}\UserChoice";
        var lockService = new AssociationLockService();

        try
        {
            // Ensure clean state
            try { Registry.CurrentUser.DeleteSubKeyTree(tempBase, throwOnMissingSubKey: false); } catch { }

            using (var rk = Registry.CurrentUser.CreateSubKey(tempUserChoice, writable: true))
            {
                Assert.NotNull(rk);
                rk.SetValue("ProgId", "DefApps.Test");
            }

            // Lock
            var lockResult = lockService.LockBasePath(tempBase, ".test");
            Assert.True(lockResult.Success, lockResult.Message);
            Assert.True(lockService.IsBasePathLocked(tempBase));

            // Verify write is blocked
            Assert.ThrowsAny<Exception>(() =>
            {
                using var writeKey = Registry.CurrentUser.OpenSubKey(tempUserChoice, writable: true);
                writeKey?.SetValue("ProgId", "Hijacked.App");
            });

            // Verify read still works
            using (var readKey = Registry.CurrentUser.OpenSubKey(tempUserChoice, writable: false))
            {
                Assert.Equal("DefApps.Test", readKey?.GetValue("ProgId") as string);
            }

            // Unlock
            var unlockResult = lockService.UnlockBasePath(tempBase, ".test");
            Assert.True(unlockResult.Success, unlockResult.Message);
            Assert.False(lockService.IsBasePathLocked(tempBase));

            // Verify write succeeds again
            using (var writeKey = Registry.CurrentUser.OpenSubKey(tempUserChoice, writable: true))
            {
                Assert.NotNull(writeKey);
                writeKey.SetValue("ProgId", "DefApps.Restored");
                Assert.Equal("DefApps.Restored", writeKey.GetValue("ProgId") as string);
            }
        }
        finally
        {
            // Always unlock before deleting in case an assertion failed mid-test
            lockService.UnlockBasePath(tempBase, ".test");
            Registry.CurrentUser.DeleteSubKeyTree(tempBase, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(".txt", false, AssociationCategory.TextCode)]
    [InlineData(".jpg", false, AssociationCategory.Image)]
    [InlineData(".mp4", false, AssociationCategory.Video)]
    [InlineData(".pdf", false, AssociationCategory.Document)]
    [InlineData(".zip", false, AssociationCategory.Archive)]
    [InlineData("https", true, AssociationCategory.Browser)]
    public void AssociationScanner_ScansCommonItemsWithoutThrowing(
        string key,
        bool isProtocol,
        AssociationCategory category)
    {
        var lockService = new AssociationLockService();
        var scanner = new AssociationScanner(lockService);
        var entry = new CatalogEntry(key, isProtocol, category, key);

        var item = scanner.ScanSingle(entry);

        Assert.NotNull(item);
        Assert.Equal(key, item.Key);
        Assert.False(string.IsNullOrWhiteSpace(item.CurrentAppName));
    }

    [Fact]
    public void DefaultCatalog_DiscoversLargeSystemExtensionSet()
    {
        var all = DefaultCatalog.DiscoverAllEntries();
        Assert.True(all.Count > 100, $"Expected > 100 discovered entries, got {all.Count}");
        Assert.Contains(all, e => e.Category == AssociationCategory.Other);
        Assert.Contains(all, e => e.Key.Equals(".avi", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(all, e => e.Key.Equals(".rmvb", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AssociationScanner_FullScanAndAviHasMpv()
    {
        var sw = Stopwatch.StartNew();
        var entries = DefaultCatalog.DiscoverAllEntries();
        long discoverMs = sw.ElapsedMilliseconds;

        var lockService = new AssociationLockService();
        var scanner = new AssociationScanner(lockService);
        var items = scanner.ScanAll(entries);
        long totalMs = sw.ElapsedMilliseconds;

        _output.WriteLine($"Total entries: {entries.Count} | Discover: {discoverMs}ms | Total ScanAll: {totalMs}ms");
        var byCat = items.GroupBy(i => i.Category)
            .OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key}={g.Count()}");
        _output.WriteLine("By category: " + string.Join(", ", byCat));

        var avi = items.First(i => i.Key.Equals(".avi", StringComparison.OrdinalIgnoreCase));
        _output.WriteLine($"=== .avi candidates ({avi.Candidates.Count}) ===");
        foreach (var c in avi.Candidates)
            _output.WriteLine($"  - {c.DisplayName} [{c.ProgId}]");

        var mp4 = items.First(i => i.Key.Equals(".mp4", StringComparison.OrdinalIgnoreCase));
        _output.WriteLine($"=== .mp4 candidates ({mp4.Candidates.Count}) ===");
        foreach (var c in mp4.Candidates)
            _output.WriteLine($"  - {c.DisplayName} [{c.ProgId}]");

        Assert.True(items.Count > 300, $"Expected > 300 items, got {items.Count}");
        Assert.Contains(avi.Candidates, c =>
            c.ProgId.Contains("mpv", StringComparison.OrdinalIgnoreCase) ||
            c.DisplayName.Contains("mpv", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BackupService_ExportAndLoadRoundTrip()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"DefApps_BackupTest_{Guid.NewGuid():N}.json");
        try
        {
            var items = new[]
            {
                new FileAssociationItem
                {
                    Key = ".mp4",
                    IsProtocol = false,
                    Category = AssociationCategory.Video,
                    Description = "MP4 视频",
                    CurrentProgId = @"Applications\mpv.exe",
                    CurrentAppName = "mpv",
                    IsLocked = true
                },
                new FileAssociationItem
                {
                    Key = ".psd",
                    IsProtocol = false,
                    Category = AssociationCategory.Custom,
                    Description = "Photoshop 工程",
                    IsCustom = true,
                    CurrentProgId = "Photoshop.Image.24",
                    CurrentAppName = "Adobe Photoshop",
                    IsLocked = false
                }
            };

            BackupService.ExportToFile(tempFile, items);
            Assert.True(File.Exists(tempFile));

            var loaded = BackupService.LoadFromFile(tempFile);
            Assert.Equal(2, loaded.Items.Count);
            Assert.Equal(".mp4", loaded.Items[0].Key);
            Assert.Equal(@"Applications\mpv.exe", loaded.Items[0].ProgId);
            Assert.True(loaded.Items[0].IsLocked);
            Assert.True(loaded.Items[1].IsCustom);
            Assert.Equal("Adobe Photoshop", loaded.Items[1].AppName);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Fact]
    public void RegistryGuardService_PersistsTrackedEntriesAcrossInstances()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"DefApps_GuardTest_{Guid.NewGuid():N}");
        try
        {
            var lockService = new AssociationLockService();
            var scanner = new AssociationScanner(lockService);
            var setter = new AssociationSetter(lockService, scanner);

            using (var guard1 = new RegistryGuardService(scanner, setter, lockService, tempDir))
            {
                guard1.TrackLocked(".mp4", false, @"Applications\mpv.exe", "mpv");
                guard1.TrackLocked(".avi", false, @"Applications\mpv.exe", "mpv");
                guard1.Untrack(".avi");
            }

            using (var guard2 = new RegistryGuardService(scanner, setter, lockService, tempDir))
            {
                var tracked = guard2.GetGuardedEntries();
                Assert.Single(tracked);
                Assert.Equal(".mp4", tracked[0].Key);
                Assert.Equal(@"Applications\mpv.exe", tracked[0].ExpectedProgId);
                Assert.Equal("mpv", tracked[0].ExpectedAppName);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
