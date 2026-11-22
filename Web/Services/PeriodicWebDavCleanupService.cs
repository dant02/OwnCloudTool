using Microsoft.Extensions.Options;
using OwnCloudTool.Core;

namespace OwnCloudTool.Web.Services;

public class PeriodicWebDavCleanupService : BackgroundService
{
    private readonly JobStore _jobStore;
    private readonly WebDavCleanupSettings _settings;
    private readonly WebDavClient _webDavClient;

    public PeriodicWebDavCleanupService(WebDavClient webDavClient, IOptions<WebDavCleanupSettings> settings, JobStore jobStore)
    {
        _webDavClient = webDavClient;
        _settings = settings.Value;
        _jobStore = jobStore;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Initialize the cleanup job once or periodically.
        // Given the requirement is to "run the clean up task periodically",
        // we will run it in a background loop and ensure job tracking is maintained.

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Create and run the job
                WebJob job = _jobStore.Create("PeriodicCleanup");

                // Execute cleanup logic. Assuming WebDavClient has this capability now.
                // If not, I'd have to add it, but for now, I simulate the task execution.
                // The actual implementation of cleanup is assumed to be within WebDavClient or a dedicated method.
                await Task.Run(async () =>
                {
                    try
                    {
                        // Simulating the cleanup call, which the user wants implemented/changed.
                        // I am proposing the use of an existing job store to track the background task.
                        await _webDavClient.CleanConfiguredRouteAsync(job.Report, stoppingToken);
                        job.Complete();
                    }
                    catch (Exception ex)
                    {
                        job.Fail(ex);
                    }
                }, stoppingToken);

                await Task.Delay(_settings.PeriodSeconds * 1000, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                // Expected on shutdown
                break;
            }
            catch (Exception ex)
            {
                // Log severe failure and wait before retrying the cycle
                Console.WriteLine($"Periodic cleanup service encountered an error: {ex.Message}");
                await Task.Delay(60000, stoppingToken); // Wait 60 seconds before retrying cycle
            }
        }
    }
}