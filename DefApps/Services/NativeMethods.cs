using System.Runtime.InteropServices;
using System.Text;

namespace DefApps.Services;

internal static class NativeMethods
{
    public const int SHCNE_ASSOCCHANGED = 0x08000000;
    public const uint SHCNF_IDLIST = 0x0000;

    public const uint SHGFI_ICON = 0x000000100;
    public const uint SHGFI_SMALLICON = 0x000000001;
    public const uint SHGFI_LARGEICON = 0x000000000;
    public const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

    public static readonly UIntPtr HKEY_CURRENT_USER = new(0x80000001);
    public const int KEY_READ = 0x20019;
    public const int KEY_QUERY_VALUE = 0x0001;
    public const int KEY_NOTIFY = 0x0010;
    public const int ERROR_SUCCESS = 0;

    public const uint REG_NOTIFY_CHANGE_NAME = 0x00000001;
    public const uint REG_NOTIFY_CHANGE_LAST_SET = 0x00000004;
    public const uint REG_NOTIFY_CHANGE_SECURITY = 0x00000008;

    [Flags]
    public enum ASSOCF : uint
    {
        None = 0,
        Init_NoRemapCLSID = 0x1,
        Init_ByExeName = 0x2,
        Open_ByExeName = 0x2,
        Init_DefaultToStar = 0x4,
        Init_DefaultToFolder = 0x8,
        NoUserSettings = 0x10,
        NoTruncate = 0x20,
        Verify = 0x40,
        RemapRunDll = 0x80,
        NoFixUps = 0x100,
        IgnoreBaseClass = 0x200,
        Init_IgnoreUnknown = 0x400,
        Init_Fixed_ProgId = 0x800,
        Is_Protocol = 0x1000,
        Init_For_File = 0x2000
    }

    public enum ASSOCSTR
    {
        Command = 1,
        Executable = 2,
        FriendlyDocName = 3,
        FriendlyAppName = 4,
        NoOpen = 5,
        ShellNewValue = 6,
        DDECommand = 7,
        DDEIfExec = 8,
        DDEApplication = 9,
        DDETopic = 10,
        InfoTip = 11,
        QuickTip = 12,
        TileInfo = 13,
        ContentType = 14,
        DefaultIcon = 15,
        ShellExtension = 16,
        DropTarget = 17,
        DelegateExecute = 18,
        Supported_URI_Protocols = 19,
        ProgID = 20,
        AppID = 21,
        AppPublisher = 22,
        AppIconReference = 23,
        Max = 24
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;

        public long ToInt64() => ((long)dwHighDateTime << 32) | dwLowDateTime;
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint AssocQueryStringW(
        ASSOCF flags,
        ASSOCSTR str,
        string pszAssoc,
        string? pszExtra,
        [Out] StringBuilder? pszOut,
        ref uint pcchOut);

    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern uint ExtractIconExW(
        string lpszFile,
        int nIconIndex,
        IntPtr[]? phiconLarge,
        IntPtr[]? phiconSmall,
        uint nIcons);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SHGetFileInfoW(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    public static extern int RegOpenKeyExW(
        UIntPtr hKey,
        string lpSubKey,
        uint ulOptions,
        int samDesired,
        out IntPtr phkResult);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    public static extern int RegQueryInfoKeyW(
        IntPtr hKey,
        StringBuilder? lpClass,
        ref uint lpcchClass,
        IntPtr lpReserved,
        out uint lpcSubKeys,
        out uint lpcbMaxSubKeyLen,
        out uint lpcbMaxClassLen,
        out uint lpcValues,
        out uint lpcbMaxValueNameLen,
        out uint lpcbMaxValueLen,
        out uint lpcbSecurityDescriptor,
        out FILETIME lpftLastWriteTime);

    [DllImport("advapi32.dll")]
    public static extern int RegCloseKey(IntPtr hKey);

    [DllImport("advapi32.dll")]
    public static extern int RegNotifyChangeKeyValue(
        IntPtr hKey,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        IntPtr hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);

    public static string? QueryAssocString(ASSOCF flags, ASSOCSTR assocStr, string assoc, string? extra = null)
    {
        try
        {
            uint length = 0;
            uint hr = AssocQueryStringW(flags, assocStr, assoc, extra, null, ref length);
            if (length == 0 || length > 32768)
                return null;

            var sb = new StringBuilder((int)length);
            hr = AssocQueryStringW(flags, assocStr, assoc, extra, sb, ref length);
            if (hr != 0)
                return null;

            string result = sb.ToString().Trim();
            return string.IsNullOrEmpty(result) ? null : result;
        }
        catch
        {
            return null;
        }
    }

    public static long? GetHkcuKeyLastWriteTime(string subKeyPath)
    {
        int status = RegOpenKeyExW(HKEY_CURRENT_USER, subKeyPath, 0, KEY_READ, out IntPtr hKey);
        if (status != ERROR_SUCCESS || hKey == IntPtr.Zero)
            return null;

        try
        {
            uint classLen = 0;
            status = RegQueryInfoKeyW(
                hKey,
                null,
                ref classLen,
                IntPtr.Zero,
                out _,
                out _,
                out _,
                out _,
                out _,
                out _,
                out _,
                out FILETIME lastWrite);

            return status == ERROR_SUCCESS ? lastWrite.ToInt64() : null;
        }
        finally
        {
            RegCloseKey(hKey);
        }
    }
}
