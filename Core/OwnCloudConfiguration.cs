namespace OwnCloudTool.Core;

public sealed class OwnCloudSettings
{
    public string? Credentials { get; set; }
    public string? Host { get; set; }
    public string? Route { get; set; }
}

public sealed class SchedulingSettings
{
    public TimeSpan? CleanupInterval { get; set; }
}