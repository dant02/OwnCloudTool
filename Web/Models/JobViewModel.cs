namespace OwnCloudTool.Web.Models;

public record class JobViewModel(string Type, string Status, string? LatestDetail, string StartedAt)
{
}
