using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>The SQL behind pinning a model version (ADR 0034 amendment 4).</summary>
internal sealed class ModelVersionStore(ForecastingDbContext db)
{
    public Task<bool> ExistsAsync(int id, CancellationToken cancellationToken) =>
        db.Set<MlModelVersion>().AnyAsync(v => v.Id == id, cancellationToken);

    /// <summary><c>forecast.set_model_pinned</c>: checks Forecasting.Model.Manage, records who and when, audited with the reason.</summary>
    public Task SetPinnedAsync(int id, bool pinned, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.set_model_pinned(@id, @pinned, @reason)",
            [
                new NpgsqlParameter<int>("id", id),
                new NpgsqlParameter<bool>("pinned", pinned),
                new NpgsqlParameter<string>("reason", reason),
            ],
            cancellationToken);
}
