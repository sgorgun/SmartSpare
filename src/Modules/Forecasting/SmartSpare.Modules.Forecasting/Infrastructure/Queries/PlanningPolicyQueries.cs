using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>The planning policy with its version for If-Match.</summary>
internal sealed record GetPlanningPolicyQuery : IQuery<PlanningPolicyDto>;

/// <summary>Reads the planning policy (STAGE_8_PLAN 5.1, PR 8g2a); z comes from <see cref="PlanningPolicy.ZOf"/>.</summary>
internal sealed class PlanningPolicyQueryHandler(ForecastingDbContext db) : IQueryHandler<GetPlanningPolicyQuery, PlanningPolicyDto>
{
    public async Task<Result<PlanningPolicyDto>> Handle(GetPlanningPolicyQuery query, CancellationToken cancellationToken) =>
        await ReadAsync(db, cancellationToken).ConfigureAwait(false) is { } policy ? policy : PlanningPolicy.Missing;

    /// <summary>The policy as the API shows it, or null when the row is missing.</summary>
    public static async Task<PlanningPolicyDto?> ReadAsync(ForecastingDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var row = await db.Set<PlanningPolicy>().AsNoTracking()
            .Select(p => new { p.ServiceLevel, p.ReviewWeeks, p.HorizonWeeks, p.UpdatedAt, Version = EF.Property<uint>(p, "xmin") })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null
            ? null
            : new PlanningPolicyDto(row.ServiceLevel, PlanningPolicy.ZOf(row.ServiceLevel), row.ReviewWeeks, row.HorizonWeeks, row.UpdatedAt, Versions.Format(row.Version));
    }
}
