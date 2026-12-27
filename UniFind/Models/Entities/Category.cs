namespace UniFind.Models.Entities;

public class Category
{
    public int Id { get; set; }
    public string NameAr { get; set; } = "";
    public string? NameEn { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
}
