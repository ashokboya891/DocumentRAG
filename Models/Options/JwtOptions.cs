namespace DocumentRAG.Models.Options;

/// <summary>Login tokens. The Procurement app validates the same Issuer, Audience and SigningKey.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "flowpilot-auth";
    public string Audience { get; set; } = "flowpilot";

    /// <summary>Secret. Development value in appsettings.Development.json; real systems use user-secrets or a vault.</summary>
    public string SigningKey { get; set; } = "";

    /// <summary>Short: a stolen access token stops working soon.</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Long: lets the user stay signed in. Replaced on every use.</summary>
    public int RefreshTokenDays { get; set; } = 7;
}
