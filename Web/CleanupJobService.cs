using Microsoft.Extensions.Options;
using OwnCloudTool.Core;

namespace OwnCloudTool.Web
{
    /// <summary>
    /// Background service for periodic cleanup
    /// </summary>
    public class CleanupJobService(JobStore jobStore, IOptions<SchedulingSettings> schedule, IOptions<OwnCloudSettings> configuration) : IHostedService
    {
        private readonly TimeSpan fInterval = schedule.Value.CleanupInterval ?? TimeSpan.FromHours(1);

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(fInterval, cancellationToken);
                WebJob job = jobStore.Create("WebDAV_Cleanup");
                try
                {
                    using var httpClient = new HttpClient();
                    var client = new WebDavClient(httpClient, configuration.Value);
                    await client.CleanConfiguredRouteAsync(job.Report, cancellationToken);
                    job.Complete();
                }
                catch (Exception exception)
                {
                    job.Fail(exception);
                }
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}