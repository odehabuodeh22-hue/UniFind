using UniFind.Models.Entities;
using UniFind.Models.Enums;

namespace UniFind.Services;

public static class ReportQueryExtensions
{
    public static IQueryable<ItemReport> NotHidden(this IQueryable<ItemReport> q) =>
        q.Where(r => r.Status != ReportStatus.Hidden);

    public static IQueryable<ItemReport> Active(this IQueryable<ItemReport> q) =>
        q.Where(r => r.Status != ReportStatus.Hidden && r.Status != ReportStatus.Returned);
}
