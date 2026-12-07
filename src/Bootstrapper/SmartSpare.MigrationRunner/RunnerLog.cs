using Microsoft.Extensions.Logging;

namespace SmartSpare.MigrationRunner;

/// <summary>What every MigrationRunner command logs (F32): its start, its end, a refusal and a failure with its exception.</summary>
internal static partial class RunnerLog
{
    [LoggerMessage(EventId = 9001, Level = LogLevel.Information, Message = "MigrationRunner {Command} started.")]
    public static partial void Started(ILogger logger, string command);

    [LoggerMessage(EventId = 9002, Level = LogLevel.Information, Message = "MigrationRunner {Command} succeeded.")]
    public static partial void Succeeded(ILogger logger, string command);

    [LoggerMessage(EventId = 9003, Level = LogLevel.Error, Message = "MigrationRunner {Command} ended with exit code {ExitCode}.")]
    public static partial void Ended(ILogger logger, string command, int exitCode);

    [LoggerMessage(EventId = 9004, Level = LogLevel.Error, Message = "MigrationRunner {Command} refused: {Reason}")]
    public static partial void Refused(ILogger logger, string command, string reason);

    [LoggerMessage(EventId = 9005, Level = LogLevel.Critical, Message = "MigrationRunner {Command} failed.")]
    public static partial void Failed(ILogger logger, Exception exception, string command);
}
