using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using OwnCloudTool.Core;
using OwnCloudTool.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<JobStore>();

builder.Services.Configure<OwnCloudSettings>(builder.Configuration.GetSection("OwnCloud"));
builder.Services.Configure<SchedulingSettings>(builder.Configuration.GetSection("Scheduling"));
builder.Services.AddHttpClient<WebDavClient>();

// Register the periodic cleanup service
builder.Services.AddHostedService<CleanupJobService>();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost
        | ForwardedHeaders.XForwardedPrefix;
});
builder.Services.AddControllersWithViews();

var app = builder.Build();

app.UseForwardedHeaders();

string webUser = Environment.GetEnvironmentVariable("OWNCLOUDTOOL_WEB_USERNAME") ?? "admin";
string? webPassword = Environment.GetEnvironmentVariable("OWNCLOUDTOOL_WEB_PASSWORD");
if (string.IsNullOrWhiteSpace(webPassword))
    webPassword = Guid.NewGuid().ToString(); // when not set make the password random

app.Use(async (context, next) =>
{
    string? authorization = context.Request.Headers.Authorization;
    bool valid = authorization?.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase) == true && WebHelpers.IsValid(authorization[6..], webUser, webPassword);
    if (!valid)
    {
        context.Response.Headers.WWWAuthenticate = "Basic realm=OwnCloudTool";
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    await next();
});

app.UseRouting();
app.MapControllers();

app.Run();

// StartJob logic is obsolete as endpoints move to MVC Controller
public static class WebHelpers
{
    public static string Html(string value) => HtmlEncoder.Default.Encode(value);

    public static bool IsValid(string encoded, string username, string password)
    {
        try
        {
            string value = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            byte[] expected = Encoding.UTF8.GetBytes($"{username}:{password}");
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static void StartJob(JobStore store, string type, OwnCloudSettings configuration, Func<WebDavClient, Action<string>, Task> operation)
    {
        WebJob job = store.Create(type);
        _ = Task.Run(async () =>
        {
            try
            {
                using var httpClient = new HttpClient();
                var client = new WebDavClient(httpClient, configuration);
                await operation(client, job.Report);
                job.Complete();
            }
            catch (Exception exception)
            {
                job.Fail(exception);
            }
        });
    }
}

// Background service for periodic cleanup
public class CleanupJobService(JobStore jobStore, IOptions<SchedulingSettings> schedule, IOptions<OwnCloudSettings> configuration) : IHostedService
{
    private readonly TimeSpan fInterval = schedule.Value.CleanupInterval ?? TimeSpan.FromHours(1);
    private Timer? _timer;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Run immediately, then schedule
        Task.Run(() => WebHelpers.StartJob(jobStore, "WebDAV_Cleanup", configuration.Value, (client, report) => Task.CompletedTask), cancellationToken);
        _timer = new Timer(_ => Task.Run(() => WebHelpers.StartJob(jobStore, "WebDAV_Cleanup", configuration.Value, (client, report) => Task.CompletedTask), cancellationToken), null, fInterval, fInterval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }
}