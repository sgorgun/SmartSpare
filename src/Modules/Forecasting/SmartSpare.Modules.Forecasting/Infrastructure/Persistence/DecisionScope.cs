using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using SmartSpare.Infrastructure.Security;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>The brands of a recommendation's part, for the brand scope of the decision (STAGE_3_PLAN 3.3).</summary>
internal sealed record RecommendationBrands(IReadOnlySet<short> BrandIds) : IBrandScoped;

/// <summary>
/// Whether the caller may decide recommendations of a brand: <c>Forecasting.Recommendation.Decide</c> with the brand among
/// their brands, or <c>DecideAnyBrand</c>. One instance per request, which asks once per brand.
/// </summary>
internal sealed class DecisionScope(IAuthorizationService authorization, IHttpContextAccessor http)
{
    private readonly Dictionary<int, bool> _known = [];

    public async Task<bool> AllowsAsync(short? brandId)
    {
        var key = brandId ?? -1;
        if (!_known.TryGetValue(key, out var allowed))
        {
            var brands = new RecommendationBrands(brandId is { } brand ? new HashSet<short> { brand } : []);
            allowed = http.HttpContext?.User is { } principal
                && (await authorization.AuthorizeAsync(principal, brands, BrandScopeRequirements.DecideRecommendationScope).ConfigureAwait(false)).Succeeded;
            _known[key] = allowed;
        }

        return allowed;
    }
}
