using System.Security.Cryptography;
using System.Text;

namespace UniFind.Services;

/// <summary>بصمة تتغيّر بتغيّر كلمة المرور، فتسقط الجلسات القديمة.</summary>
public static class SessionStamp
{
    public const string ClaimType = "pwd";
    public static string Of(string passwordHash) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..32];
}
