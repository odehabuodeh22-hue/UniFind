using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models.Entities;

namespace UniFind.Services;

/// <summary>رموز لمرة واحدة: 5 محاولات للرمز، و5 رموز لكل بريد في الساعة.</summary>
public sealed class CodeTickets
{
    public const int MaxAttempts = 5;
    public const int MaxPerHour = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private readonly ApplicationDbContext _db;

    public CodeTickets(ApplicationDbContext db) => _db = db;

    /// <returns>null إذا استُنفد حدّ الساعة.</returns>
    public async Task<(Guid Id, string Code)?> IssueAsync(string purpose, string email, string payload, DateTime now)
    {
        var old = now.AddDays(-1);
        await _db.PendingCodes.Where(x => x.ExpiresAt < old).ExecuteDeleteAsync();

        var bucket = (int)(now.Ticks / TimeSpan.TicksPerHour);
        var used = await _db.PendingCodes
            .Where(x => x.Email == email && x.Purpose == purpose && x.HourBucket == bucket)
            .Select(x => x.Slot).ToListAsync();

        for (var slot = 0; slot < MaxPerHour; slot++)
        {
            if (used.Contains(slot)) continue;
            var id = Guid.NewGuid();
            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var row = new PendingCode
            {
                Id = id, Purpose = purpose, Email = email, Payload = payload, CodeHash = Hash(id, code),
                HourBucket = bucket, Slot = slot, ExpiresAt = now + Lifetime
            };
            _db.PendingCodes.Add(row);
            try
            {
                await _db.SaveChangesAsync();
                return (id, code);
            }
            catch (DbUpdateException)
            {
                // طلب متزامن أخذ الخانة نفسها؛ الفهرس الفريد يمنع تجاوز الحد
                _db.Entry(row).State = EntityState.Detached;
            }
        }
        return null;
    }

    public async Task<PendingCode?> RedeemAsync(Guid id, string purpose, string? code, DateTime now)
    {
        // زيادة العدّاد أولاً وبعملية ذرّية، فلا تتجاوز الطلبات المتزامنة الحد
        var allowed = await _db.PendingCodes
            .Where(x => x.Id == id && x.Purpose == purpose && x.ConsumedAt == null
                        && x.ExpiresAt > now && x.Attempts < MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Attempts, x => x.Attempts + 1));
        if (allowed == 0) return null;

        var row = await _db.PendingCodes.AsNoTracking().FirstAsync(x => x.Id == id);
        var given = Encoding.UTF8.GetBytes(Hash(id, (code ?? "").Trim()));
        if (!CryptographicOperations.FixedTimeEquals(given, Encoding.UTF8.GetBytes(row.CodeHash))) return null;

        var consumed = await _db.PendingCodes.Where(x => x.Id == id && x.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ConsumedAt, now));
        return consumed == 1 ? row : null;
    }

    private static string Hash(Guid id, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{id:N}:{code}")));
}
