using Microsoft.Extensions.Options;
using OwnCloudTool.Core;

namespace OwnCloudTool.Web
{
    /// <summary>
    /// Background service for periodic cleanup
    /// </summary>
    public class CleanupJobService(JobStore jobStore,
        IOptions<SchedulingSettings> schedule,
        IOptions<OwnCloudSettings> configuration) : BackgroundService
    {
        private readonly TimeSpan fInterval = schedule.Value.CleanupInterval ?? TimeSpan.FromHours(1);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                WebJob job = jobStore.Create("WebDAV_Cleanup");
                try
                {
                    using var httpClient = new HttpClient();
                    var client = new WebDavClient(httpClient, configuration.Value);
                    await client.CleanConfiguredRouteAsync(job.Report, stoppingToken);
                    job.Complete();
                }
                catch (Exception exception)
                {
                    job.Fail(exception);
                }

                await Task.Delay(fInterval, stoppingToken);
            }
        }
    }
}