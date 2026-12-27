using UniFind.Models.Enums;

namespace UniFind.ViewModels;

public class PagedList<T>
{
    public PagedList(IReadOnlyList<T> items, int page, int pageSize, int total)
    { Items = items; Page = page; PageSize = pageSize; TotalCount = total; }
    public IReadOnlyList<T> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
    public bool HasNext => Page * PageSize < TotalCount;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

public class OptionVm { public int Id { get; set; } public string Name { get; set; } = ""; }

public class ItemCardVm
{
    public int Id { get; set; }
    public string ReferenceCode { get; set; } = "";
    public string Title { get; set; } = "";
    public ReportType Type { get; set; }
    public bool IsProtected { get; set; }
    public string? ImagePath { get; set; }
    public string LocationName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsMine { get; set; }
}

public class ItemSummaryVm
{
    public string Title { get; set; } = "";
    public string ReferenceCode { get; set; } = "";
    public string LocationName { get; set; } = "";
    public string? ImagePath { get; set; }
}
