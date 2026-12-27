using Microsoft.EntityFrameworkCore;
using UniFind.Models.Entities;

namespace UniFind.Data;

/// <summary>
/// Seeds the reference data required by report creation in every environment.
/// Production campus coordinates must be supplied from verified campus data;
/// fabricated coordinates are deliberately never generated here.
/// </summary>
public static class ReferenceDataSeeder
{
    public sealed class CampusLocationSeed
    {
        public string NameAr { get; set; } = "";
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public int DisplayOrder { get; set; }
    }

    public static async Task SeedAsync(ApplicationDbContext db, IConfiguration configuration, IHostEnvironment environment)
    {
        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(
                new Category { NameAr = "إلكترونيات", NameEn = "Electronics", DisplayOrder = 1 },
                new Category { NameAr = "بطاقات ووثائق", NameEn = "Cards & Documents", DisplayOrder = 2 },
                new Category { NameAr = "مفاتيح", NameEn = "Keys", DisplayOrder = 3 },
                new Category { NameAr = "أغراض شخصية", NameEn = "Personal Items", DisplayOrder = 4 });
            await db.SaveChangesAsync();
        }

        var configuredLocations = configuration.GetSection("CampusLocations").Get<List<CampusLocationSeed>>() ?? new();
        var existingNames = (await db.CampusLocations.Select(x => x.NameAr).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var item in configuredLocations)
        {
            if (string.IsNullOrWhiteSpace(item.NameAr) ||
                !double.IsFinite(item.Latitude) || !double.IsFinite(item.Longitude) ||
                item.Latitude is < -90 or > 90 || item.Longitude is < -180 or > 180)
                throw new InvalidOperationException("CampusLocations contains an invalid name or coordinate.");

            var name = item.NameAr.Trim();
            if (existingNames.Add(name))
            {
                db.CampusLocations.Add(new CampusLocation
                {
                    NameAr = name,
                    Latitude = item.Latitude,
                    Longitude = item.Longitude,
                    DisplayOrder = item.DisplayOrder
                });
            }
        }

        await db.SaveChangesAsync();

        if (!environment.IsDevelopment() && !await db.CampusLocations.AnyAsync())
            throw new InvalidOperationException(
                "No campus locations are configured. Add verified coordinates to the CampusLocations configuration section before production startup.");
    }
}
