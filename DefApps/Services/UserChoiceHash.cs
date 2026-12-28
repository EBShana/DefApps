using System.Security.Cryptography;
using System.Text;

namespace DefApps.Services;

/// <summary>
/// Computes the Windows UserChoice verification hash (verified against Windows 11 Build 26300 vectors).
/// </summary>
public static class UserChoiceHash
{
    private const string ExperienceString =
        "User Choice set via Windows User Experience {D18B6DD5-6124-4341-9318-804003BAFA0B}";

    public static string Compute(string extensionOrProtocol, string userSid, string progId, long lastWriteFileTime)
    {
        var dtUtc = DateTime.FromFileTimeUtc(lastWriteFileTime);
        var roundedUtc = new DateTime(dtUtc.Year, dtUtc.Month, dtUtc.Day, dtUtc.Hour, dtUtc.Minute, 0, DateTimeKind.Utc);
        string hexDate = roundedUtc.ToFileTimeUtc().ToString("x16");

        return ComputeWithHexDate(extensionOrProtocol, userSid, progId, hexDate);
    }

    public static string ComputeWithHexDate(string extensionOrProtocol, string userSid, string progId, string hexDate)
    {
        string s = $"{extensionOrProtocol}{userSid}{progId}{hexDate}{ExperienceString}".ToLowerInvariant();
        byte[] bytes = Encoding.Unicode.GetBytes(s + "\0");
        byte[] md5 = MD5.HashData(bytes);

        int byteLen = bytes.Length;
        int dwordLen = (byteLen & ~3) >> 2;
        int pairs = (dwordLen - (dwordLen & 1)) / 2;

        uint[] w = new uint[(bytes.Length + 7) / 4];
        Buffer.BlockCopy(bytes, 0, w, 0, bytes.Length);

        uint m0 = BitConverter.ToUInt32(md5, 0);
        uint m1 = BitConverter.ToUInt32(md5, 4);

        // Pass 1
        uint k0 = unchecked((m0 | 1u) + 0x69FB0000u);
        uint k1 = unchecked((m1 | 1u) + 0x13DB0000u);
        uint out1 = 0;
        uint cache1 = 0;

        for (int i = 0; i < pairs; i++)
        {
            uint d0 = w[i * 2];
            uint d1 = w[i * 2 + 1];

            uint r0 = unchecked(d0 + out1);
            uint r1 = unchecked(r0 * k0 - 0x10FA9605u * (r0 >> 16));
            uint r2 = unchecked(0x79F8A395u * r1 + 0x689B6B9Fu * (r1 >> 16));
            uint r3 = unchecked(0xEA970001u * r2 - 0x3C101569u * (r2 >> 16));
            uint r4 = unchecked(d1 + r3);
            uint r5 = unchecked(r4 * k1 - 0x3CE8EC25u * (r4 >> 16));
            uint r6 = unchecked(0x59C3AF2Du * r5 - 0x2232E0F1u * (r5 >> 16));
            out1 = unchecked(0x1EC90001u * r6 + 0x35BD1EC9u * (r6 >> 16));
            cache1 = unchecked(cache1 + r3 + out1);
        }

        // Pass 2
        uint p0 = unchecked(m0 | 1u);
        uint p1 = unchecked(m1 | 1u);
        uint out2 = 0;
        uint cache2 = 0;

        for (int i = 0; i < pairs; i++)
        {
            uint d0 = w[i * 2];
            uint d1 = w[i * 2 + 1];

            uint r0 = unchecked(d0 + out2);
            uint r1 = unchecked(r0 * p0);
            uint r2 = unchecked(0xB1110000u * r1 - 0x30674EEFu * (r1 >> 16));
            uint r3 = unchecked(0x5B9F0000u * r2 - 0x78F7A461u * (r2 >> 16));
            uint r4 = unchecked(0x12CEB96Du * (r3 >> 16) - 0x46930000u * r3);
            uint r5 = unchecked(0x1D830000u * r4 + 0x257E1D83u * (r4 >> 16));
            uint r6 = unchecked((d1 + r5) * p1);
            uint r7 = unchecked(0x16F50000u * r6 - 0x5D8BE90Bu * (r6 >> 16));
            uint r8 = unchecked(0x96FF0000u * r7 - 0x2C7C6901u * (r7 >> 16));
            uint r9 = unchecked(0x2B890000u * r8 + 0x7C932B89u * (r8 >> 16));
            out2 = unchecked(0x9F690000u * r9 - 0x405B6097u * (r9 >> 16));
            cache2 = unchecked(cache2 + r5 + out2);
        }

        byte[] res = new byte[8];
        Buffer.BlockCopy(BitConverter.GetBytes(out1 ^ out2), 0, res, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(cache1 ^ cache2), 0, res, 4, 4);
        return Convert.ToBase64String(res);
    }
}
