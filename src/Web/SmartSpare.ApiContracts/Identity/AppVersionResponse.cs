using System.ComponentModel;

namespace SmartSpare.ApiContracts.Identity;

/// <summary>The version production runs (ADR 0009 amendment 6): the release tag after a release deploy, otherwise the commit.</summary>
[Description("The version this deployment runs.")]
public sealed record AppVersionResponse(
    [property: Description("The release tag (for example v0.9.0) after a release deploy, otherwise the deployed commit; \"development\" locally.")] string Version,
    [property: Description("The deployed commit; null locally.")] string? Commit)
{
    /// <summary>The version a build without deployment variables reports.</summary>
    public const string Development = "development";
}
