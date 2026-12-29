using Microsoft.AspNetCore.Identity;

namespace KKChat_API.Authentication;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public string UsernameHandle { get; set; } = string.Empty;
    public string? About { get; set; }
    public string? AvatarUrl { get; set; }
    public string? AvatarThumbUrl { get; set; }
    public bool IsOnline { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
