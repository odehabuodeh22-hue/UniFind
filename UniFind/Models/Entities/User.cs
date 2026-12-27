namespace UniFind.Models.Entities;

public class User
{
    public int Id { get; set; }
    public string UniversityEmail { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public string CollegeName { get; set; } = "";
    public string Role { get; set; } = AppRoles.User;
    public string? ImagePath { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEnd { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
