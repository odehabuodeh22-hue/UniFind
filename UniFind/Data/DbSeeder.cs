using Microsoft.EntityFrameworkCore;
using UniFind.Services;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.Models;

namespace UniFind.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(ApplicationDbContext db, ISecretHasher hasher, MatchSuggestionService matcher)
    {
        if (await db.Users.AnyAsync()) return;

        var cats = new[]
        {
            new Category { NameAr = "إلكترونيات", NameEn = "Electronics", DisplayOrder = 1 },
            new Category { NameAr = "بطاقات ووثائق", NameEn = "Cards & Documents", DisplayOrder = 2 },
            new Category { NameAr = "مفاتيح", NameEn = "Keys", DisplayOrder = 3 },
            new Category { NameAr = "أغراض شخصية", NameEn = "Personal Items", DisplayOrder = 4 },
        };
        var names = UniFind.Models.Colleges.Names.Concat(UniFind.Models.Colleges.CommonPlaces).ToList();
        var locs = names.Select((n, i) => new CampusLocation
        {
            NameAr = n,
            Latitude = 32.0985 + (i / 5) * 0.0004,
            Longitude = 36.1885 + (i % 5) * 0.0007,
            DisplayOrder = i + 1
        }).ToArray();
        CampusLocation Loc(string name) => locs.First(l => l.NameAr == name);
        db.Categories.AddRange(cats);
        db.CampusLocations.AddRange(locs);

        var admin = new User { UniversityEmail = "admin@zu.edu.jo", FullName = "د. أحمد الزعبي", CollegeName = "عمادة شؤون الطلبة", Role = AppRoles.Admin, PasswordHash = hasher.Hash("Admin@12345") };
        var sara = new User { UniversityEmail = "202210450@zu.edu.jo", FullName = "سارة الحسن", CollegeName = "كلية تكنولوجيا المعلومات", PasswordHash = hasher.Hash("Student@123") };
        var mohammad = new User { UniversityEmail = "202210777@zu.edu.jo", FullName = "محمد العلي", CollegeName = "كلية الهندسة التكنولوجية", PasswordHash = hasher.Hash("Student@123") };
        db.Users.AddRange(admin, sara, mohammad);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        async Task<ItemReport> Add(ReportType type, string title, Category cat, CampusLocation loc, User by, TimeSpan ago,
                                   string? question = null, string? answer = null, string? flag = null)
        {
            var r = new ItemReport
            {
                ReferenceCode = await ReferenceCodes.NextAsync(db),
                Type = type, Title = title, CategoryId = cat.Id, CampusLocationId = loc.Id,
                ReporterId = by.Id, CreatedAt = now - ago, FlagReason = flag
            };
            if (question is not null && answer is not null)
                r.VerificationChallenge = new VerificationChallenge
                {
                    QuestionText = question,
                    AnswerHash = hasher.Hash(AnswerNormalizer.Normalize(answer))
                };
            db.ItemReports.Add(r);
            await db.SaveChangesAsync();
            return r;
        }

        var foundHeadphones = await Add(ReportType.Found, "سماعات Sony WH-1000XM4", cats[0], Loc("المكتبة المركزية"), mohammad,
            TimeSpan.FromMinutes(35), "ما لون الملصق الصغير الموجود داخل الحافظة؟", "أزرق");
        var lostHeadphones = await Add(ReportType.Lost, "سماعات Sony لاسلكية سوداء", cats[0], Loc("المكتبة المركزية"), sara, TimeSpan.FromHours(4));
        await Add(ReportType.Lost, "حاسبة علمية Casio fx-991EX", cats[3], Loc("كلية تكنولوجيا المعلومات"), mohammad, TimeSpan.FromHours(2));
        await Add(ReportType.Found, "مفاتيح مع تعليقة قماشية زرقاء", cats[2], Loc("كلية الهندسة التكنولوجية"), sara, TimeSpan.FromDays(1),
            "كم عدد المفاتيح في الميدالية؟", "3");
        await Add(ReportType.Found, "إعلان بيع كتب مستعملة", cats[3], Loc("الكافتيريا"), mohammad, TimeSpan.FromHours(6), flag: "محتوى غير متعلق");
        await Add(ReportType.Found, "بطاقة صراف آلي (صورة واضحة)", cats[1], Loc("الساحة الرئيسية"), sara, TimeSpan.FromHours(8), flag: "بيانات حساسة");

        await matcher.GenerateAsync(lostHeadphones.Id);
    }
}
