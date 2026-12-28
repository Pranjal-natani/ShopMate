namespace ShopMate.Data.Identity;

/// <summary>
/// "AdminBootstrap" configuration section. Used once, at startup, to create the Admin account when no
/// Admin exists yet. Email and Password must come from User Secrets or environment variables
/// (AdminBootstrap__Email, AdminBootstrap__Password), never from appsettings files in source control.
/// </summary>
public sealed class AdminBootstrapOptions
{
    public const string SectionName = "AdminBootstrap";

    public string? Email { get; set; }

    public string? Password { get; set; }

    public string FullName { get; set; } = "Administrator";
}
