using BoxerSemanticModel.Configuration;
using Serilog;
using Serilog.Events;

namespace BoxerSemanticModel.ErrorHandling;

public static class LoggingSetup
{
    /// <summary>
    /// Configures Serilog with two rotating file sinks — no console sink, file only.
    /// Each sink caps at <see cref="FileLoggingOptions.MaxFileSizeMb"/> per file and keeps
    /// at most <see cref="FileLoggingOptions.RetainedFileCount"/> files (Serilog deletes the
    /// oldest itself the moment a new one would exceed that count — no separate sweep
    /// needed for this). The two sinks are split by level so "debugging" and "error" logs
    /// land in separate files/retention windows rather than one interleaved stream:
    /// `boxer-api-debug-*.log` (everything below Error) and `boxer-api-error-*.log`
    /// (Error and Fatal only).
    /// </summary>
    public static void UseBoxerFileLogging(this ConfigureHostBuilder host, FileLoggingOptions options, string contentRootPath)
    {
        var logDirectory = Path.IsPathRooted(options.Directory)
            ? options.Directory
            : Path.Combine(contentRootPath, options.Directory);

        Directory.CreateDirectory(logDirectory);

        var fileSizeLimitBytes = options.MaxFileSizeMb * 1024L * 1024L;

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.Logger(debug => debug
                .Filter.ByExcluding(evt => evt.Level >= LogEventLevel.Error)
                .WriteTo.File(
                    Path.Combine(logDirectory, "boxer-api-debug-.log"),
                    rollingInterval: RollingInterval.Day,
                    rollOnFileSizeLimit: true,
                    fileSizeLimitBytes: fileSizeLimitBytes,
                    retainedFileCountLimit: options.RetainedFileCount,
                    shared: true))
            .WriteTo.Logger(error => error
                .Filter.ByIncludingOnly(evt => evt.Level >= LogEventLevel.Error)
                .WriteTo.File(
                    Path.Combine(logDirectory, "boxer-api-error-.log"),
                    rollingInterval: RollingInterval.Day,
                    rollOnFileSizeLimit: true,
                    fileSizeLimitBytes: fileSizeLimitBytes,
                    retainedFileCountLimit: options.RetainedFileCount,
                    shared: true))
            .CreateLogger();

        host.UseSerilog();
    }
}
