using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace SmartSpare.AppHost;

/// <summary>
/// The "Load demo data" command of the postgres resource (issue #33):
/// <list type="number">
/// <item><c>db/testdata/T001__demo_dataset.sql</c> with the psql inside the postgres container
/// (<c>db/</c> is bind-mounted read-only), connected as <c>smartspare_migrator</c>;</item>
/// <item><c>MigrationRunner set-demo-passwords</c>, which hashes the AppHost's demo-user password;</item>
/// <item>the forecasting pipeline, <c>SmartSpare.Host --demo-pipeline</c> (demand publish, training, forecast run; the single
/// host must be built), and the demo decisions, <c>MigrationRunner demo-decisions</c> (STAGE_8_PLAN 15.37).</item>
/// </list>
/// "Refresh demo data" ends with the same pipeline and decisions. Passwords are handed to the child processes through their
/// environment, never on a command line.
/// </summary>
internal static partial class DemoDataCommand
{
    public const string ContainerName = "smartspare-postgres";

    private const int DemoSkus = 2000;

    /// <summary>The logins and projects the forecasting pipeline after a load needs.</summary>
    public sealed record PipelineSettings(ParameterResource ApiPassword, ParameterResource JobsPassword, string HostProject);

    public static void Add(
        IResourceBuilder<PostgresServerResource> postgres,
        IResourceBuilder<ParameterResource> migratorPassword,
        IResourceBuilder<ParameterResource> demoUserPassword,
        IResourceBuilder<ParameterResource> superadminPassword,
        string migrationRunnerProject,
        PipelineSettings pipeline)
    {
        postgres.WithCommand(
            name: "load-demo-data",
            displayName: "Load demo data",
            executeCommand: context => ExecuteAsync(context, postgres.Resource, migratorPassword.Resource, demoUserPassword.Resource, superadminPassword.Resource, migrationRunnerProject, pipeline),
            commandOptions: new CommandOptions
            {
                Description = "Loads the T001 demo dataset (2,000 SKUs) into an empty smartspare database, sets the demo users' password, runs the forecasting pipeline and the demo decisions.",
                ConfirmationMessage = "Load the T001 demo dataset? It needs a freshly migrated database without demo data.",
                IconName = "DatabaseArrowDown",
            });
    }

    private static async Task<ExecuteCommandResult> ExecuteAsync(
        ExecuteCommandContext context,
        PostgresServerResource postgres,
        ParameterResource migratorPassword,
        ParameterResource demoUserPassword,
        ParameterResource superadminPassword,
        string migrationRunnerProject,
        PipelineSettings pipeline)
    {
        var cancellationToken = context.CancellationToken;
        var migrator = await migratorPassword.GetValueAsync(cancellationToken).ConfigureAwait(false);
        var demo = await demoUserPassword.GetValueAsync(cancellationToken).ConfigureAwait(false);
        var superadmin = await superadminPassword.GetValueAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty;
        var admin = await postgres.ConnectionStringExpression.GetValueAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(migrator) || string.IsNullOrEmpty(demo) || string.IsNullOrEmpty(admin))
        {
            return CommandResults.Failure("The postgres connection or the generated passwords are not available yet.");
        }

        var t001 = await RunAsync(
            context.Logger,
            "docker",
            ["exec", "-e", "PGPASSWORD", ContainerName,
             "psql", "-X", "-q", "-v", "ON_ERROR_STOP=1", "-h", "localhost", "-U", "smartspare_migrator", "-d", "smartspare",
             "-v", $"parts={DemoSkus}", "-f", "/db/testdata/T001__demo_dataset.sql"],
            new Dictionary<string, string> { ["PGPASSWORD"] = migrator },
            cancellationToken).ConfigureAwait(false);
        if (t001 is not null)
        {
            return CommandResults.Failure($"T001 failed (is the demo data already loaded?): {t001}");
        }

        var passwords = await RunAsync(
            context.Logger,
            "dotnet",
            ["run", "--project", migrationRunnerProject, "--no-build", "--", "set-demo-passwords"],
            new Dictionary<string, string>
            {
                ["ConnectionStrings__postgres"] = admin,
                ["Migrations__Passwords__Migrator"] = migrator,
                ["SMARTSPARE_DEMO_USER_PASSWORD"] = demo,
                ["SMARTSPARE_SUPERADMIN_PASSWORD"] = superadmin,
            },
            cancellationToken).ConfigureAwait(false);

        if (passwords is not null)
        {
            return CommandResults.Failure($"set-demo-passwords failed: {passwords}");
        }

        var forecasting = await RunPipelineAsync(context.Logger, admin, migrator, migrationRunnerProject, pipeline, cancellationToken).ConfigureAwait(false);
        return forecasting is null
            ? CommandResults.Success("Demo data loaded, forecast and decided. Sign in as e.g. tomas.radzevicius with the demo-user-password parameter.")
            : CommandResults.Failure(forecasting);
    }

    /// <summary>
    /// The forecasting pipeline after a load or a refresh (STAGE_8_PLAN 15.37): <c>SmartSpare.Host --demo-pipeline</c> with the
    /// API and jobs logins, then <c>MigrationRunner demo-decisions</c>. Null on success, otherwise what failed.
    /// </summary>
    private static async Task<string?> RunPipelineAsync(
        ILogger logger, string admin, string migrator, string migrationRunnerProject, PipelineSettings pipeline, CancellationToken cancellationToken)
    {
        var api = await pipeline.ApiPassword.GetValueAsync(cancellationToken).ConfigureAwait(false);
        var jobs = await pipeline.JobsPassword.GetValueAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(api) || string.IsNullOrEmpty(jobs))
        {
            return "The generated API and jobs passwords are not available yet.";
        }

        var run = await RunAsync(
            logger,
            "dotnet",
            ["run", "--project", pipeline.HostProject, "--no-build", "--", "--demo-pipeline"],
            new Dictionary<string, string>
            {
                ["DOTNET_ENVIRONMENT"] = "Development",
                ["ConnectionStrings__smartspare"] = Login(admin, "smartspare_api", api),
                ["ConnectionStrings__smartspare-jobs"] = Login(admin, "smartspare_jobs", jobs),
            },
            cancellationToken).ConfigureAwait(false);
        if (run is not null)
        {
            return $"The forecasting pipeline failed (build the single host first: dotnet build src/Bootstrapper/SmartSpare.Host): {run}";
        }

        var decisions = await RunAsync(
            logger,
            "dotnet",
            ["run", "--project", migrationRunnerProject, "--no-build", "--", "demo-decisions", "--confirm"],
            new Dictionary<string, string>
            {
                ["DOTNET_ENVIRONMENT"] = "Development",
                ["SMARTSPARE_DEMO_ENVIRONMENT"] = "true",
                ["ConnectionStrings__postgres"] = admin,
                ["Migrations__Passwords__Migrator"] = migrator,
            },
            cancellationToken).ConfigureAwait(false);
        return decisions is null ? null : $"demo-decisions failed: {decisions}";
    }

    /// <summary>The admin connection's server with another login, on the smartspare database.</summary>
    private static string Login(string admin, string user, string password)
    {
        var builder = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = admin };
        builder["Database"] = "smartspare";
        builder["Username"] = user;
        builder["Password"] = password;
        return builder.ConnectionString;
    }

    /// <summary>
    /// The "Refresh demo data" command (ADR 0032, docs/operations/DEMO_REFRESH.md): <c>MigrationRunner refresh-demo-data
    /// --confirm</c>, which wipes the demo data, purges the broker's queues (services topology) and reloads T001 with today
    /// as "today". The local stack is a demo environment by definition, so the command sets the demo mark itself; Azure
    /// sets it only on the demo deployment's job.
    /// </summary>
    public static void AddRefresh(
        IResourceBuilder<PostgresServerResource> postgres,
        IResourceBuilder<ParameterResource> migratorPassword,
        IResourceBuilder<ParameterResource> demoUserPassword,
        IResourceBuilder<ParameterResource> superadminPassword,
        string migrationRunnerProject,
        PipelineSettings pipeline,
        IResourceWithConnectionString? messaging,
        EndpointReference? management)
    {
        postgres.WithCommand(
            name: "refresh-demo-data",
            displayName: "Refresh demo data",
            executeCommand: context => RefreshAsync(context, postgres.Resource, migratorPassword.Resource, demoUserPassword.Resource, superadminPassword.Resource, migrationRunnerProject, pipeline, messaging, management),
            commandOptions: new CommandOptions
            {
                Description = "Wipes the demo data and loads it again with today as \"today\" (2,000 SKUs), purging the broker's queues in the services topology, then runs the forecasting pipeline and the demo decisions.",
                ConfirmationMessage = "Refresh the demo data? Everything changed since the last load, the audit trail included, is replaced by a fresh demo dataset.",
                IconName = "ArrowSync",
            });
    }

    private static async Task<ExecuteCommandResult> RefreshAsync(
        ExecuteCommandContext context,
        PostgresServerResource postgres,
        ParameterResource migratorPassword,
        ParameterResource demoUserPassword,
        ParameterResource superadminPassword,
        string migrationRunnerProject,
        PipelineSettings pipeline,
        IResourceWithConnectionString? messaging,
        EndpointReference? management)
    {
        var cancellationToken = context.CancellationToken;
        var migrator = await migratorPassword.GetValueAsync(cancellationToken).ConfigureAwait(false);
        var demo = await demoUserPassword.GetValueAsync(cancellationToken).ConfigureAwait(false);
        var superadmin = await superadminPassword.GetValueAsync(cancellationToken).ConfigureAwait(false) ?? string.Empty;
        var admin = await postgres.ConnectionStringExpression.GetValueAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(migrator) || string.IsNullOrEmpty(demo) || string.IsNullOrEmpty(admin))
        {
            return CommandResults.Failure("The postgres connection or the generated passwords are not available yet.");
        }

        var environment = new Dictionary<string, string>
        {
            ["DOTNET_ENVIRONMENT"] = "Development",
            ["SMARTSPARE_DEMO_ENVIRONMENT"] = "true",
            ["ConnectionStrings__postgres"] = admin,
            ["Migrations__Passwords__Migrator"] = migrator,
            ["SMARTSPARE_DEMO_USER_PASSWORD"] = demo,
            ["SMARTSPARE_SUPERADMIN_PASSWORD"] = superadmin,
        };
        if (messaging is not null)
        {
            var broker = await messaging.ConnectionStringExpression.GetValueAsync(cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(broker))
            {
                return CommandResults.Failure("The broker is not available yet: start the services topology first.");
            }

            environment["ConnectionStrings__messaging"] = broker;
            if (management is not null)
            {
                environment["RabbitMq__ManagementUrl"] = management.Url;
            }
        }

        var refreshed = await RunAsync(
            context.Logger,
            "dotnet",
            ["run", "--project", migrationRunnerProject, "--no-build", "--", "refresh-demo-data", "--parts", DemoSkus.ToString(System.Globalization.CultureInfo.InvariantCulture), "--confirm"],
            environment,
            cancellationToken).ConfigureAwait(false);

        if (refreshed is not null)
        {
            return CommandResults.Failure($"refresh-demo-data failed: {refreshed}");
        }

        var forecasting = await RunPipelineAsync(context.Logger, admin, migrator, migrationRunnerProject, pipeline, cancellationToken).ConfigureAwait(false);
        return forecasting is null
            ? CommandResults.Success("Demo data refreshed with today as \"today\", forecast and decided. Sign in as e.g. tomas.radzevicius with the demo-user-password parameter.")
            : CommandResults.Failure(forecasting);
    }

    /// <summary>Runs a process and returns <see langword="null"/> on success, otherwise the end of its error output.</summary>
    private static async Task<string?> RunAsync(
        ILogger logger, string fileName, IEnumerable<string> arguments, IReadOnlyDictionary<string, string> environment, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        var errors = new StringBuilder();
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) { errors.AppendLine(e.Data); } };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) { LogOutput(logger, fileName, e.Data); } };
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        if (process.ExitCode == 0)
        {
            return null;
        }

        var text = errors.ToString().Trim();
        return text.Length > 500 ? text[^500..] : text;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Tool}: {Line}")]
    private static partial void LogOutput(ILogger logger, string tool, string line);
}
