using BoxerSemanticModel.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BoxerSemanticModel.ErrorHandling;

/// <summary>
/// Every <see cref="FileLoggingOptions.CleanupIntervalHours"/> (default 6), deletes any
/// log file older than <see cref="FileLoggingOptions.RetentionHours"/>, if the log
/// directory exists. This is a belt-and-braces pass on top of the file sink's own
/// size/count-based rolling (LoggingSetup) — that one triggers per write, this one is a
/// time-based sweep so old files don't linger indefinitely on a quiet log stream.
/// </summary>
public sealed class LogRetentionCleanupService(IOptions<FileLoggingOptions> options, ILogger<LogRetentionCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        var interval = TimeSpan.FromHours(Math.Max(opts.CleanupIntervalHours, 1));

        while (!stoppingToken.IsCancellationRequested)
        {
            CleanupOnce(opts);

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                // Shutting down.
            }
        }
    }

    private void CleanupOnce(FileLoggingOptions opts)
    {
        var logDirectory = Path.IsPathRooted(opts.Directory) ? opts.Directory : Path.Combine(AppContext.BaseDirectory, opts.Directory);

        if (!Directory.Exists(logDirectory))
        {
            return; // "if existing" — nothing to clean up.
        }

        var cutoff = DateTimeOffset.UtcNow.AddHours(-opts.RetentionHours);
        var deleted = 0;

        foreach (var file in Directory.EnumerateFiles(logDirectory, "*.log"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                    deleted++;
                }
            }
            catch (IOException)
            {
                // File actively being written to (e.g., the current day's file) — skip it, try again next pass.
            }
        }

        if (deleted > 0)
        {
            logger.LogInformation("Log retention cleanup removed {DeletedCount} file(s) older than {RetentionHours}h from {Directory}.", deleted, opts.RetentionHours, logDirectory);
        }
    }
}
