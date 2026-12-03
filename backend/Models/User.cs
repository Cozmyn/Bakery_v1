using System.ComponentModel.DataAnnotations;

namespace Bakery.Api.Models;

public class User : AuditableEntity
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string PasswordHash { get; set; } = string.Empty;

    [Required]
    public UserRole Role { get; set; }

    public bool IsActive { get; set; } = true;

    [MaxLength(80)]
    public string? ExternalProvider { get; set; }

    [MaxLength(300)]
    public string? ExternalSubject { get; set; }

    public bool MfaEnabled { get; set; } = false;

    [MaxLength(128)]
    public string? MfaSecret { get; set; }

    public DateTime? LastLoginAtUtc { get; set; }

    public DateTime? PasswordChangedAtUtc { get; set; }
}
