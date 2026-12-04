namespace SmartSpare.Infrastructure.Jobs;

/// <summary>
/// Marks a DI scope as a job's (ADR 0024, STAGE_8_PLAN 12.1 F10): <see cref="JobRunner"/> enters it before it resolves the job,
/// so the module DbContexts resolved for the job connect with the jobs login (<c>ConnectionStrings:smartspare-jobs</c>) where
/// one is configured. The single host configures it (<c>smartspare_jobs</c>: <c>app_write</c> and <c>app_ml</c>, the training
/// and the forecast run); API requests keep the application login (<c>app_write</c> only). A service image configures none:
/// its login holds what its jobs need.
/// </summary>
public sealed class JobScope
{
    /// <summary>Whether this scope runs a job.</summary>
    public bool IsJob { get; private set; }

    /// <summary>Marks the scope as a job's; call it before resolving anything that opens a database connection.</summary>
    public void Enter() => IsJob = true;
}
