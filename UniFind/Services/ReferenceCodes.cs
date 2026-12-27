using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;

namespace UniFind.Services;

public static class ReferenceCodes
{
    // 8 random digits give 100 million combinations; collisions are still checked in the database.
    private const int Digits = 8;

    public static async Task<string> NextAsync(ApplicationDbContext db)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = "ZU-" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString(new string('0', Digits));
            if (!await db.ItemReports.AnyAsync(r => r.ReferenceCode == code)) return code;
        }

        // Extremely unlikely: widen with a time suffix instead of looping forever.
        return "ZU-" + DateTime.UtcNow.ToString("yyMMddHHmmss");
    }
}
