using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.RabbitMq;
using SmartSpare.MigrationRunner;
using SmartSpare.ModuleCatalog;

// Usage (locally, in CI, and as the Container Apps migration job in Azure, ADR 0020):
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner                 apply all migrations
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- --module inventory
//                                apply the Platform's and one module's migrations; fails if an earlier module is behind
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- check-model  exit 1 if a context's model
//                                                                                    has changes without a migration
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- list         print the migration order
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- set-demo-passwords
//                                hash SMARTSPARE_DEMO_USER_PASSWORD for the T001 demo users (after loading T001)
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- refresh-demo-data [--parts 2000] --confirm
//                                wipe and reload the demo data with today as "today" (ADR 0032); refused unless
//                                SMARTSPARE_DEMO_ENVIRONMENT=true; purges the broker's queues if ConnectionStrings:messaging is set
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- demo-decisions --confirm
//                                the demo users decide the latest forecast run's recommendations (T002), after the pipeline
//                                that follows a refresh (docs/operations/DEMO_REFRESH.md); refused like refresh-demo-data
//   dotnet run --project src/Bootstrapper/SmartSpare.MigrationRunner -- demand-copies [--since <time>] [--wait <seconds>]
//                                read only: how far Forecasting's demand copy is behind what Inventory published (STAGE_10_PLAN
//                                R14); with --wait, polls until the copy is complete and exits 1 if it is not by then
// The command is the first argument that is neither an option nor an option's value (--module inventory).
var command = args.Where((a, i) => !a.StartsWith('-') && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal) || args[i - 1].Contains('=', StringComparison.Ordinal)))
    .FirstOrDefault() ?? "migrate";

var builder = Host.CreateApplicationBuilder(args);
builder.ConfigureOpenTelemetry();

var options = builder.Configuration.GetSection(MigrationRunnerOptions.SectionName).Get<MigrationRunnerOptions>()
    ?? new MigrationRunnerOptions();
options.AdminConnectionString ??= builder.Configuration.GetConnectionString("postgres");
options.Module ??= builder.Configuration["module"];

using var host = builder.Build();
var databases = ModuleCatalog.Databases();

// Every command logs its start, its end and any failure through ILogger, so a Container Apps job's run is visible in Grafana
// Cloud under its job name (OTEL_SERVICE_NAME): the console is not collected there (STAGE_8_PLAN 12.1 F32).
var log = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("SmartSpare.MigrationRunner");
RunnerLog.Started(log, command);
int exitCode;
try
{
    exitCode = await RunCommandAsync().ConfigureAwait(false);
}
#pragma warning disable CA1031 // Top level: every failure is logged with its exception and ends the process non-zero.
catch (Exception ex)
#pragma warning restore CA1031
{
    RunnerLog.Failed(log, ex, command);
    exitCode = 1;
}

if (exitCode == 0)
{
    RunnerLog.Succeeded(log, command);
}
else
{
    RunnerLog.Ended(log, command, exitCode);
}

return exitCode;

async Task RefuseAsync(string reason)
{
    RunnerLog.Refused(log, command, reason);
    await Console.Error.WriteLineAsync(reason).ConfigureAwait(false);
}

async Task<int> RunCommandAsync()
{
    switch (command)
    {
        case "list":
            foreach (var database in databases)
            {
                Console.WriteLine($"{database.Name}: {database.HistorySchema}.{PersistenceRegistration.MigrationsHistoryTable}");
            }

            return 0;

        case "check-model":
            var changed = databases.Where(d => d.HasPendingModelChanges()).Select(d => d.Name).ToList();
            foreach (var name in changed)
            {
                await Console.Error.WriteLineAsync(
                    $"{name}: the model has changes that are not in a migration; add one with 'dotnet ef migrations add'.").ConfigureAwait(false);
            }

            if (changed.Count == 0)
            {
                Console.WriteLine($"No pending model changes in {databases.Count} context(s).");
            }

            return changed.Count == 0 ? 0 : 1;

        case "migrate":
            var migrator = new DatabaseMigrator(options, databases, host.Services.GetRequiredService<ILogger<DatabaseMigrator>>());
            try
            {
                await migrator.RunAsync(CancellationToken.None).ConfigureAwait(false);
                return 0;
            }
#pragma warning disable CA1031 // Top level: report any failure and exit non-zero so Aspire and CI stop.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                migrator.LogFailed(ex);
                return 1;
            }

        case "set-demo-passwords":
            var password = builder.Configuration[DemoPasswords.PasswordVariable];
            if (string.IsNullOrWhiteSpace(password))
            {
                await Console.Error.WriteLineAsync(
                    $"{DemoPasswords.PasswordVariable} is not set: choose a demo password in .env (see .env.example).").ConfigureAwait(false);
                return 1;
            }

            var updated = await DemoPasswords.SetAsync(
                options.BuildMigratorConnectionString(), password, CancellationToken.None,
                builder.Configuration[DemoPasswords.SuperadministratorPasswordVariable]).ConfigureAwait(false);
            Console.WriteLine($"Set the password of {updated} demo users (anonymised users are skipped).");
            return 0;

        case "refresh-demo-data":
            var refusal = DemoRefresh.Refusal(builder.Configuration[DemoRefresh.EnvironmentVariable], args.Contains(DemoRefresh.ConfirmFlag, StringComparer.Ordinal));
            var demoPassword = builder.Configuration[DemoPasswords.PasswordVariable];
            if (refusal is null && string.IsNullOrWhiteSpace(demoPassword))
            {
                refusal = $"{DemoPasswords.PasswordVariable} is not set: the refreshed demo users need a password.";
            }

            if (refusal is not null)
            {
                await RefuseAsync(refusal).ConfigureAwait(false);
                return 1;
            }

            var broker = builder.Configuration.GetSection(RabbitMqOptions.Section).Get<RabbitMqOptions>() ?? new RabbitMqOptions();
            broker.ConnectionString ??= builder.Configuration.GetConnectionString(RabbitMqOptions.ConnectionStringName);
            // Read from the arguments, not the configuration: the command-line provider would take "--confirm --parts 300"
            // as confirm=--parts and silently load the default size.
            var partsAt = Array.IndexOf(args, "--parts");
            var parts = 2000;
            if (partsAt >= 0 && (partsAt + 1 >= args.Length
                || !int.TryParse(args[partsAt + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out parts) || parts < 1))
            {
                await Console.Error.WriteLineAsync("--parts needs a positive number of SKUs.").ConfigureAwait(false);
                return 1;
            }
            // Who ran it: the Container Apps job execution in Azure, otherwise the user and the machine.
            var runBy = builder.Configuration["CONTAINER_APP_JOB_EXECUTION_NAME"] is { Length: > 0 } execution
                ? $"job {execution}"
                : $"{Environment.UserName}@{Environment.MachineName}";
            var refreshed = await DemoRefresh.RunAsync(
                new DemoRefreshRequest(
                    options.BuildMigratorConnectionString(), demoPassword!, builder.Configuration[DemoPasswords.SuperadministratorPasswordVariable],
                    parts, runBy, builder.Environment.EnvironmentName, broker),
                host.Services.GetRequiredService<ILogger<DatabaseMigrator>>(),
                CancellationToken.None).ConfigureAwait(false);
            Console.WriteLine(
                $"Refreshed the demo data: {refreshed.TablesWiped} tables wiped, {refreshed.QueuesPurged} queue(s) purged, {refreshed.UsersWithPassword} demo users with a password.");
            return 0;
        case "demo-decisions":
            var decisionsRefusal = DemoRefresh.Refusal(builder.Configuration[DemoRefresh.EnvironmentVariable], args.Contains(DemoRefresh.ConfirmFlag, StringComparer.Ordinal));
            if (decisionsRefusal is not null)
            {
                await RefuseAsync(decisionsRefusal).ConfigureAwait(false);
                return 1;
            }

            await DemoRefresh.RunDecisionsAsync(options.BuildMigratorConnectionString(), CancellationToken.None).ConfigureAwait(false);
            Console.WriteLine("The demo users decided the latest forecast run's recommendations.");
            return 0;
        case DemandCopies.Command:
            var (wait, since, optionError) = DemandCopies.ParseOptions(args);
            if (optionError is not null)
            {
                await Console.Error.WriteLineAsync(optionError).ConfigureAwait(false);
                return 2;
            }

            var copiesConnection = options.BuildMigratorConnectionString();
            var complete = await DemandCopies.CheckAsync(
                ct => DemandCopies.ReadAsync(copiesConnection, since, ct), wait, TimeSpan.FromSeconds(10), TimeProvider.System, log, CancellationToken.None).ConfigureAwait(false);
            Console.WriteLine(complete ? "Forecasting's demand copy matches what Inventory published." : "Forecasting's demand copy is incomplete.");
            return complete ? 0 : 1;
        default:
            await Console.Error.WriteLineAsync($"Unknown command '{command}'. Use migrate, check-model, list, set-demo-passwords, refresh-demo-data, demo-decisions or demand-copies.").ConfigureAwait(false);
            return 2;
    }
}
