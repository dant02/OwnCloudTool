using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OwnCloudTool.Core;
using OwnCloudTool.Web.Models;

namespace OwnCloudTool.Web.Controllers
{
    [Route("home")]
    public class HomeController(JobStore aJobStore, IOptions<OwnCloudSettings> configuration) : Controller
    {
        [HttpPost]
        [Route("clean")]
        public IActionResult Clean()
        {
            WebHelpers.StartJob(aJobStore, "Cleanup", configuration.Value, async (client, report) => await client.CleanConfiguredRouteAsync(report));
            return RedirectToAction("Index");
        }

        [HttpPost]
        [Route("download")]
        public IActionResult Download(IFormCollection form)
        {
            string? route = form["route"];
            string? folder = form["folder"];
            if (string.IsNullOrWhiteSpace(route) || string.IsNullOrWhiteSpace(folder))
                return BadRequest("Both route and folder are required.");

            WebHelpers.StartJob(aJobStore, "Download", configuration.Value, async (client, report) => await client.DownloadRouteAsync(route, folder, report));
            return RedirectToAction("Index");
        }

        [HttpGet]
        [Route("index")]
        public IActionResult Index()
        {
            OwnCloudSettings config = configuration.Value;
            var jobs = aJobStore.GetJobs().Select(job =>
                new JobViewModel(job.Type,
                                 job.Status,
                                 job.LastMessage ?? job.Error ?? "-",
                                 job.StartedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))).ToList();

            ViewData["Config"] = config;
            ViewData["Jobs"] = jobs;
            ViewData["PathBase"] = HttpContext.Request.PathBase.Value ?? string.Empty;
            return View();
        }
    }
}