using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using static OwnCloudTool.Core.OwnCloudConfiguration;

namespace OwnCloudTool.Core;

public sealed class WebDavClient(HttpClient httpClient, RootConfiguration configuration)
{
    private Uri? fBaseUri = null;

    public async Task<int> CleanConfiguredRouteAsync(Action<string>? report = null, CancellationToken cancellationToken = default)
    {
        int deleted = 0;
        var c = configuration.OwnCloud;
        if (c == null || c.Route == null)
        {
            report?.Invoke($"No route configured.");
            return deleted;
        }

        report?.Invoke($"Listing cleanup route: {c.Route}");
        List<WebDavItem> items = await ListDirectoryAsync(c.Route, cancellationToken);

        foreach (WebDavItem item in items.Where(item => !IsSamePath(item.Path, c.Route)))
        {
            try
            {
                using var request = CreateRequest(HttpMethod.Delete, item.Href);
                using var response = await httpClient.SendAsync(request, cancellationToken);
                response.EnsureSuccessStatusCode();
                report?.Invoke($"Deleted {++deleted}: {item.Path}");
            }
            catch (Exception ex)
            {
                // Catch and report specific deletion failure details
                var statusText = $"Status {await GetStatusCodeAsync(ex)}";
                report?.Invoke($"ERROR DELETING {item.Path}: Failed to delete item due to {statusText}. Details: {ex.Message}");
            }
        }
        report?.Invoke($"Cleanup finished. Attempted deletion of items.");
        return deleted;
    }

    public async Task<int> DownloadRouteAsync(string sourceRoute, string destinationFolder, Action<string>? report = null, CancellationToken cancellationToken = default)
    {
        sourceRoute = NormalizeDirectoryPath(sourceRoute);
        Directory.CreateDirectory(destinationFolder);
        report?.Invoke($"Listing source route: {sourceRoute}");
        List<WebDavItem> files = await ListFilesRecursiveAsync(sourceRoute, report, cancellationToken);
        report?.Invoke($"Found {files.Count} file(s).");
        for (int index = 0; index < files.Count; index++)
        {
            WebDavItem file = files[index];
            string relativePath = GetRelativeLocalPath(sourceRoute, file.Path);
            string destinationPath = Path.Combine(destinationFolder, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            try
            {
                using var request = CreateRequest(HttpMethod.Get, file.Href);
                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                await using Stream remote = await response.Content.ReadAsStreamAsync(cancellationToken);
                await using var local = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await CopyWithProgressAsync(remote, local, response.Content.Headers.ContentLength ?? file.ContentLength, index + 1, files.Count, relativePath, report, cancellationToken);
            }
            catch (Exception ex)
            {
                // Catch and report specific download failure details
                var statusText = $"Status {await GetStatusCodeAsync(ex)}";
                report?.Invoke($"ERROR DOWNLOADING {file.Path}: Failed to download item due to {statusText}. Details: {ex.Message}");
            }
        }
        report?.Invoke($"Download finished.");
        return files.Count;
    }

    private static async Task CopyWithProgressAsync(Stream source, Stream destination, long? total, int index, int count, string path, Action<string>? report, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920]; long copied = 0; int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken); copied += read;
            string progress = total is > 0 ? $"{copied}/{total} bytes ({copied * 100 / total}%)" : $"{copied} bytes";
            report?.Invoke($"Downloading {index}/{count}: {path} - {progress}");
        }
    }

    private static string GetRelativeLocalPath(string root, string item)
    {
        string normalizedRoot = NormalizeDirectoryPath(root);
        string normalizedItem = NormalizePath(item);
        string relative = normalizedItem.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            ? normalizedItem[normalizedRoot.Length..]
            : Path.GetFileName(normalizedItem);
        return Path.Combine([.. relative.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(SanitizePathSegment)]);
    }

    // Helper method to extract HTTP status code from an exception (more robust than relying on the inner exception)
    private static async Task<string> GetStatusCodeAsync(Exception ex)
    {
        if (ex is HttpRequestException httpEx && httpEx.StatusCode.HasValue)
        {
            return ((int)httpEx.StatusCode).ToString();
        }
        // Fallback for other exception types or if the status code isn't immediately visible.
        return "UNKNOWN";
    }

    private static bool IsSamePath(string first, string second) => string.Equals(NormalizePath(first), NormalizePath(second), StringComparison.OrdinalIgnoreCase);

    private static string NormalizeDirectoryPath(string path) => NormalizePath(path).TrimEnd('/') + "/";

    private static string NormalizePath(string path)
    {
        string normalized = Uri.UnescapeDataString(path).Replace('\\', '/').TrimEnd('/');
        return normalized.StartsWith('/') ? normalized : "/" + normalized;
    }

    private static string SanitizePathSegment(string segment)
        => string.Concat(segment.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));

    private HttpRequestMessage CreateRequest(HttpMethod method, string pathOrHref)
    {
        var request = new HttpRequestMessage(method, GetRequestUri(pathOrHref));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(configuration?.OwnCloud?.Credentials ?? string.Empty)));
        return request;
    }

    private string GetPathFromHref(string href)
        => Uri.UnescapeDataString(GetRequestUri(href).AbsolutePath);

    private Uri GetRequestUri(string path)
    {
        if (fBaseUri == null)
            fBaseUri = new Uri(configuration.OwnCloud?.Host ?? string.Empty);

        return new Uri(fBaseUri, path);
    }

    private async Task<List<WebDavItem>> ListDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(new HttpMethod("PROPFIND"), path);
        request.Headers.TryAddWithoutValidation("Depth", "1");

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var xml = new XmlDocument();
            xml.Load(await response.Content.ReadAsStreamAsync(cancellationToken));

            var manager = new XmlNamespaceManager(xml.NameTable);
            manager.AddNamespace("d", "DAV:");

            XmlNodeList? nodes = xml.SelectNodes("//d:response", manager);
            if (nodes is null)
                return [];

            var items = new List<WebDavItem>();
            foreach (XmlNode node in nodes)
            {
                string? href = node.SelectSingleNode("d:href", manager)?.InnerText;
                if (string.IsNullOrWhiteSpace(href))
                    continue;

                bool isCollection = node.SelectSingleNode(".//d:resourcetype/d:collection", manager) is not null;
                string? length = node.SelectSingleNode(".//d:getcontentlength", manager)?.InnerText;
                items.Add(new WebDavItem(href, GetPathFromHref(href), isCollection, long.TryParse(length, out long parsed) ? parsed : null));
            }
            return items;
        }
        catch (HttpRequestException httpEx)
        {
            // Explicitly log HTTP failure details if listing fails
            throw new Exception($"WebDAV API request failed while listing contents of '{path}'. Status Code: {httpEx.StatusCode}. Error Message: {httpEx.Message}", httpEx);
        }
        catch (Exception ex)
        {
            throw new Exception($"An unexpected error occurred while listing directory contents at '{path}': {ex.Message}", ex);
        }
    }

    private async Task<List<WebDavItem>> ListFilesRecursiveAsync(string sourcePath, Action<string>? report, CancellationToken cancellationToken)
    {
        var files = new List<WebDavItem>();
        var directories = new Stack<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            NormalizePath(sourcePath)
        };
        directories.Push(sourcePath);
        while (directories.Count > 0)
        {
            string current = directories.Pop();
            report?.Invoke($"Scanning {current}");
            try
            {
                foreach (WebDavItem item in await ListDirectoryAsync(current, cancellationToken))
                {
                    if (IsSamePath(item.Path, current)) continue;
                    if (item.IsCollection)
                    {
                        if (visited.Add(NormalizePath(item.Path)))
                            directories.Push(NormalizeDirectoryPath(item.Path));
                    }
                    else files.Add(item);
                }
            }
            catch (Exception ex)
            {
                report?.Invoke($"SKIPPING RECURSION AT '{current}' due to listing error: {ex.Message}");
            }
        }
        return files;
    }

    private sealed record WebDavItem(string Href, string Path, bool IsCollection, long? ContentLength);
}