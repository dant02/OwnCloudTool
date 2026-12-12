# OwnCloudTool

[![Build](https://github.com/dant02/OwnCloudTool/actions/workflows/build.yml/badge.svg)](https://github.com/dant02/OwnCloudTool/actions/workflows/build.yml)

OwnCloudTool is a cross-platform .NET 10 web dashboard for managing an ownCloud WebDAV folder, such as a trash-bin route. It can start cleanup and download jobs and runs periodic cleanup in the background.

## Solution layout

- `Core`: shared ownCloud configuration types and the WebDAV client.
- `Web`: ASP.NET Core dashboard and the periodic cleanup hosted service.
- `Deployment`: sample systemd and Apache configuration for a Linux deployment.

There is no standalone command-line application in the current solution.

## How it works

The dashboard uses HTTP Basic authentication and provides these actions:

- **Cleanup**: sends a WebDAV `PROPFIND` request with depth 1 for the configured cleanup route, then sends `DELETE` requests for each returned entry other than the route itself. Deleting a collection may recursively remove its contents, depending on the WebDAV server.
- **Download**: recursively lists a route and downloads each file to a folder on the machine running the web service. Existing files at the destination are overwritten.
- **Periodic cleanup**: starts as soon as the web service starts, then repeats after `Scheduling:CleanupInterval`. The sample configuration uses `00:00:30`; set an appropriate production interval before deployment.

Jobs run in the background and their current status and most recent detail are held in memory. Restarting the web app clears the job history.

## Configuration

`Web/appsettings.json` is copied next to the published web executable. Configure it before running the service:

```json
{
  "OwnCloud": {
    "Host": "https://example.com",
    "Route": "/remote.php/dav/trash-bin/example-user/",
    "Credentials": ""
  },
  "Scheduling": {
    "CleanupInterval": "01:00:00"
  }
}
```

- `OwnCloud:Host`: base ownCloud server URL.
- `OwnCloud:Route`: WebDAV route used by cleanup jobs.
- `OwnCloud:Credentials`: ownCloud Basic-auth credentials in `username:password` form.
- `Scheduling:CleanupInterval`: interval between automatic cleanup jobs. If absent, the application defaults to one hour.

For deployment, avoid storing credentials in `appsettings.json`. ASP.NET Core configuration maps environment variables with double underscores to configuration sections, so use `OwnCloud__Credentials`, not `OWNCLOUD_CREDENTIALS`:

```bash
export OwnCloud__Credentials='username:password'
```

Dashboard access is controlled separately:

- `OWNCLOUDTOOL_WEB_PASSWORD`: dashboard password. Set this explicitly; if omitted, the application generates an unknown random password at startup.
- `OWNCLOUDTOOL_WEB_USERNAME`: dashboard username; defaults to `admin`.

## Run locally

1. Update `Web/appsettings.json` with the real ownCloud host, cleanup route, and a safe cleanup interval.
2. Provide ownCloud credentials and dashboard access credentials.
3. Start the dashboard:

```bash
export OwnCloud__Credentials='username:password'
export OWNCLOUDTOOL_WEB_PASSWORD='use-a-long-random-password'
dotnet run --project Web/Web.csproj
```

Open `/home/index` on the reported local URL and sign in with the configured dashboard credentials.

The download form's destination is a folder on the **web server**, not the browser client. Enter only a path that the service account is permitted to write to.

## Build and publish

Build the full solution:

```bash
dotnet build OwnCloudTool.slnx
```

Publish the dashboard for a specific runtime:

```bash
dotnet publish Web/Web.csproj -c Release -r linux-x64 --self-contained false -o ./publish/web-linux-x64
dotnet publish Web/Web.csproj -c Release -r win-x64 --self-contained false -o ./publish/web-win-x64
```

On Windows, `build.bat` publishes the solution for `win-x64` and `linux-x64`. The published `Web` output includes `appsettings.json`.

## CI

GitHub Actions runs on every push and pull request. It restores `OwnCloudTool.slnx` and publishes framework-dependent `Web` artifacts for Windows (`owncloudtool-web-win-x64`) and Linux (`owncloudtool-web-linux-x64`). See [.github/workflows/build.yml](.github/workflows/build.yml).

## Linux deployment with Apache

1. Publish the Linux web project and copy the output to `/opt/owncloudtool-web`.
2. Install [Deployment/owncloudtool-web.service](Deployment/owncloudtool-web.service) as `/etc/systemd/system/owncloudtool-web.service`. Replace its placeholder credentials; use `OwnCloud__Credentials` for the ownCloud secret.
3. Set the real host, route, and cleanup interval in `/opt/owncloudtool-web/appsettings.json`.
4. Enable and start the service:

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now owncloudtool-web.service
```

5. Enable Apache modules and the supplied site configuration:

```bash
sudo a2enmod proxy proxy_http headers
sudo a2ensite owncloudtool-web
sudo systemctl reload apache2
```

The supplied service binds Kestrel to `127.0.0.1:5080`; Apache is the LAN-facing component. Its proxy configuration serves the dashboard at `/owncloudtool/home/index`. Configure HTTPS before exposing it beyond a trusted network.

## Safety notes

- Cleanup deletes remote items for real; there is no dry-run or confirmation prompt.
- Ensure the configured route is correct before starting the service: an automatic cleanup job starts immediately.
- The dashboard uses HTTP Basic authentication. Use HTTPS and a strong password.
- Downloads overwrite existing files with matching paths.
- Job history is in memory only and grows until the application restarts.
