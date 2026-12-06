using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// A trained ML.NET model kept in the database (ADR 0034 amendment 4): Container Apps have no persistent disk and scale to
/// zero, so the zip lives next to its version, written in the same transaction and backed up with the database.
/// </summary>
internal sealed class MlModelArtifact
{
    public int ModelVersionId { get; set; }

    public byte[] Content { get; set; } = [];

    public string Sha256 { get; set; } = null!;

    public int SizeBytes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary><c>forecast.ml_model_artifact</c>; grants in <c>db/sql/forecasting/0009_model_artifacts.sql</c>.</summary>
internal sealed class MlModelArtifactConfiguration : IEntityTypeConfiguration<MlModelArtifact>
{
    public void Configure(EntityTypeBuilder<MlModelArtifact> builder)
    {
        builder.ToTable("ml_model_artifact", "forecast", t =>
        {
            t.HasComment("Trained ML.NET models (ADR 0034 amendment 4): the zip of a model version with its hash over the zip's entries; written by the training job in the version's transaction, loaded only if the hash matches.");
            t.HasCheckConstraint("ck_ml_model_artifact_sha", "(sha256 ~ '^[0-9a-f]{64}$'::text)");
            t.HasCheckConstraint("ck_ml_model_artifact_size", "((size_bytes > 0) AND (size_bytes = octet_length(content)))");
        });
        builder.HasKey(x => x.ModelVersionId).HasName("pk_ml_model_artifact");
        builder.Property(x => x.ModelVersionId).HasColumnName("model_version_id").HasColumnOrder(0).HasColumnType("integer").ValueGeneratedNever().HasComment("Reference to forecast.ml_model_version.");
        builder.Property(x => x.Content).HasColumnName("content").HasColumnOrder(1).HasColumnType("bytea").HasComment("The ML.NET model zip.");
        builder.Property(x => x.Sha256).HasColumnName("sha256").HasColumnOrder(2).HasColumnType("character(64)").HasComment("SHA-256 over the zip's entry names and contents in name order (not the container, whose timestamps change).");
        builder.Property(x => x.SizeBytes).HasColumnName("size_bytes").HasColumnOrder(3).HasColumnType("integer").HasComment("Size of the zip in bytes.");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(4).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the model was stored.");
        builder.HasOne<MlModelVersion>().WithOne().HasForeignKey<MlModelArtifact>(x => x.ModelVersionId)
            .HasConstraintName("fk_ml_model_artifact_version").OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Where trained models are kept (ADR 0034 amendment 4); the seam to the store.</summary>
internal interface IModelStore
{
    /// <summary>Adds the model of a version to the unit of work (saved with the version's other rows).</summary>
    void Add(int modelVersionId, TrainedModel model);

    /// <summary>The model of a version, checked against its hash; throws if it is missing or does not match.</summary>
    Task<byte[]> LoadAsync(int modelVersionId, CancellationToken cancellationToken);
}

/// <summary>A model file that is missing or fails its hash check (STAGE_8_PLAN 15.8): never loaded.</summary>
#pragma warning disable S3871 // Internal like everything in a module (ADR 0002): the run catches it and falls back to the baselines; it never crosses the module boundary.
internal sealed class ModelArtifactException(string message) : Exception(message);
#pragma warning restore S3871

/// <summary>The database store of <see cref="IModelStore"/>: <c>forecast.ml_model_artifact</c>.</summary>
internal sealed class DatabaseModelStore(ForecastingDbContext db) : IModelStore
{
    public void Add(int modelVersionId, TrainedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        db.Add(new MlModelArtifact { ModelVersionId = modelVersionId, Content = model.Content, Sha256 = model.Sha256, SizeBytes = model.Content.Length });
    }

    public async Task<byte[]> LoadAsync(int modelVersionId, CancellationToken cancellationToken)
    {
        var artifact = await db.Set<MlModelArtifact>().AsNoTracking().SingleOrDefaultAsync(a => a.ModelVersionId == modelVersionId, cancellationToken)
            .ConfigureAwait(false) ?? throw new ModelArtifactException($"Model version {modelVersionId} has no stored model.");
        string actual;
        try
        {
            actual = FastTreeModel.Hash(artifact.Content);
        }
        catch (InvalidDataException notAZip)
        {
            throw new ModelArtifactException($"The model of version {modelVersionId} is not a readable model file ({notAZip.Message}).");
        }

        return actual == artifact.Sha256.Trim()
            ? artifact.Content
            : throw new ModelArtifactException($"The model of version {modelVersionId} fails its hash check (stored {artifact.Sha256.Trim()}, actual {actual}).");
    }
}
