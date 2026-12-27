namespace UniFind.Models.Entities;

public class CampusLocation
{
    public int Id { get; set; }
    public string NameAr { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int DisplayOrder { get; set; }
}
