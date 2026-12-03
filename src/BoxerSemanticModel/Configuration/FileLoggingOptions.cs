namespace BoxerSemanticModel.Configuration;

/// <summary>
/// Rotating file-log configuration. The directory defaults to a path relative to the
/// app's content root (the project/publish directory), not `bin/&lt;config&gt;/&lt;tfm&gt;`
/// or the current working directory, so logs land in a stable `logs` folder next to
/// `appsettings.json` regardless of how the app is launched — override
/// <see cref="Directory"/> to point at a mounted volume in deployments where the app
/// directory itself shouldn't be written to.
/// </summary>
public sealed class FileLoggingOptions
{
    public const string SectionName = "FileLogging";

    public string Directory { get; set; } = "logs";

    /// <summary>Each log file rolls over once it reaches this size.</summary>
    public int MaxFileSizeMb { get; set; } = 5;

    /// <summary>
    /// How many rolled-over files to keep per log stream (debug, error — each has its own
    /// cap). Serilog deletes the oldest file itself once a new one would exceed this count.
    /// </summary>
    public int RetainedFileCount { get; set; } = 3;

    /// <summary>How often the cleanup pass runs.</summary>
    public int CleanupIntervalHours { get; set; } = 6;

    /// <summary>Log files older than this are deleted by the cleanup pass, if present.</summary>
    public int RetentionHours { get; set; } = 24;
}
