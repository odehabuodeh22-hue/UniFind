using Microsoft.EntityFrameworkCore;
using UniFind.Data;
using UniFind.Models;
using UniFind.Models.Entities;
using UniFind.Models.Enums;
using UniFind.ViewModels;

namespace UniFind.Services;

public sealed class HomeFeedService
{
    private const int PageSize = 6;
    private readonly ApplicationDbContext _db;

    public HomeFeedService(ApplicationDbContext db) => _db = db;

    public async Task<WelcomeViewModel> WelcomeAsync()
    {
            return new WelcomeViewModel
            {
                TotalReports = await _db.ItemReports.NotHidden().CountAsync(),
                ReturnedCount = await _db.ItemReports.CountAsync(r => r.Status == ReportStatus.Returned),
                UsersCount = await _db.Users.CountAsync()
            };
    }

    public async Task<HomeIndexViewModel> FeedAsync(int uid, string? q, ReportType? tab, int? buildingId, int page)
    {
        page = Math.Max(1, page);

        var baseQuery = _db.ItemReports.AsNoTracking().Active();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            baseQuery = baseQuery.Where(r => r.Title.Contains(term) || r.CampusLocation.NameAr.Contains(term) || r.Category.NameAr.Contains(term));
        }
        if (buildingId is > 0) baseQuery = baseQuery.Where(r => r.CampusLocationId == buildingId);

        var countLost = await baseQuery.CountAsync(r => r.Type == ReportType.Lost);
        var countFound = await baseQuery.CountAsync(r => r.Type == ReportType.Found);

        var filtered = tab is null ? baseQuery : baseQuery.Where(r => r.Type == tab);
        var total = tab switch { ReportType.Lost => countLost, ReportType.Found => countFound, _ => countLost + countFound };

        var items = await filtered
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(r => new ItemCardVm
            {
                Id = r.Id,
                ReferenceCode = r.ReferenceCode,
                Title = r.Title,
                Type = r.Type,
                IsProtected = r.Type == ReportType.Found && r.VerificationChallenge != null,
                ImagePath = r.Type == ReportType.Found && r.ReporterId != uid ? null : r.ImagePath,
                LocationName = r.CampusLocation.NameAr,
                CreatedAt = r.CreatedAt,
                IsMine = r.ReporterId == uid
            }).ToListAsync();

        var top = await _db.MatchSuggestions.AsNoTracking()
            .Where(m => !m.IsDismissed
                        && m.LostReport.ReporterId == uid
                        && m.LostReport.Status != ReportStatus.Returned && m.LostReport.Status != ReportStatus.Hidden
                        && m.FoundReport.Status != ReportStatus.Returned && m.FoundReport.Status != ReportStatus.Hidden)
            .OrderByDescending(m => m.Score).ThenByDescending(m => m.CreatedAt)
            .Select(m => new SmartMatchBannerVm
            {
                MatchId = m.Id,
                Score = m.Score,
                Title = m.FoundReport.Title,
                LocationName = m.FoundReport.CampusLocation.NameAr,
                CreatedAt = m.CreatedAt
            }).FirstOrDefaultAsync();

        return new HomeIndexViewModel
        {
            SearchQuery = q,
            ActiveTab = tab,
            SelectedBuildingId = buildingId,
            TopMatchAlert = top,
            Items = new PagedList<ItemCardVm>(items, page, PageSize, total),
            Buildings = await _db.CampusLocations.AsNoTracking().OrderBy(l => l.DisplayOrder)
                .Select(l => new OptionVm { Id = l.Id, Name = l.NameAr }).ToListAsync(),
            CountAll = countLost + countFound,
            CountLost = countLost,
            CountFound = countFound
        };
    }
}
