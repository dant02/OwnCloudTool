using System.Text.Json;

namespace OwnCloudTool.Core;

public sealed record OwnCloudConfiguration(string Host, string Route, string Credentials)
{
    private static readonly JsonSerializerOptions fOpts = new() { PropertyNameCaseInsensitive = true };

    public static RootConfiguration Load(string configurationPath)
    {
        if (!File.Exists(configurationPath))
            throw new FileNotFoundException($"Missing configuration file '{configurationPath}'.");

        RootConfiguration root = JsonSerializer.Deserialize<RootConfiguration>(File.ReadAllText(configurationPath), fOpts)
            ?? throw new InvalidOperationException($"Unable to deserialize configuration file '{configurationPath}'");

        OwnCloudSettings settings = root.OwnCloud
            ?? throw new InvalidOperationException($"Missing OwnCloud setting in the configuration file '{configurationPath}'");
        string? credentials = Environment.GetEnvironmentVariable("OWNCLOUD_CREDENTIALS") ?? settings.Credentials;
        settings.Credentials = credentials;

        return root;
    }

    public sealed class RootConfiguration
    {
        public OwnCloudSettings? OwnCloud { get; set; }
    }
    public sealed class OwnCloudSettings
    {
        public string? Host { get; set; }
        public string? Route { get; set; }
        public string? Credentials { get; set; }
    }
}