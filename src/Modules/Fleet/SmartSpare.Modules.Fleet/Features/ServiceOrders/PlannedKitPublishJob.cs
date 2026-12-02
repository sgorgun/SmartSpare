using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Infrastructure.Queries;

namespace SmartSpare.Modules.Fleet.Features.ServiceOrders;

/// <summary>
/// States the planned-kit share of every completed service order line to Inventory (ADR 0034 amendment, STAGE_8_PLAN 12.1
/// and 14.3): the backfill of orders completed before PR 8c1, whose <c>ServiceOrderCompleted</c> carried no share, so their
/// planned kits leave Forecasting's statistical series, and a repair tool. The migration <c>PlannedKitBackfill</c> set
/// <c>qty_planned</c> on those lines with the live rule. Chunks of at most <see cref="PlannedKitSharesStated.MaxLines"/>;
/// acts as the system user. A manual job, like the other first-fill jobs: <c>--job fleet.planned-kit-publish</c> once after
/// the deployment (#85).
/// </summary>
internal sealed class PlannedKitPublishJob(FleetDbContext db, IUnitOfWork<FleetDbContext> unitOfWork) : IJob
{
    public const string JobName = "fleet.planned-kit-publish";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var lines = await PlannedKitShareRows.AllAsync(db, cancellationToken).ConfigureAwait(false);
        foreach (var chunk in lines.Chunk(PlannedKitSharesStated.MaxLines))
        {
            unitOfWork.AddIntegrationEvent(new PlannedKitSharesStated(chunk, SystemUser.Id));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
