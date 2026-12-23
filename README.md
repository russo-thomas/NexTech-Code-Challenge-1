# Hacker News Reader

Angular front end + ASP.NET Core API for browsing the newest Hacker News stories with search and paging.

## Architecture

```
Angular (StoriesPageComponent -> StoriesService)
        |  GET /api/stories?page=&pageSize=&search=
ASP.NET Core (StoriesController -> IStoryService -> IHackerNewsClient)
        |  IMemoryCache (5 min)         |  IHttpClientFactory
        +--------------------------------> hacker-news.firebaseio.com/v0
```

- **Caching:** `StoryService` loads the newest 200 stories once per cache window (bounded concurrency, default 10),
  caches the list in `IMemoryCache`, and serves search + paging from memory. A `SemaphoreSlim` with a double-checked
  cache read prevents a stampede when the cache expires. If an upstream refresh fails, the last successful result can
  be served for up to 30 additional minutes (`StaleCacheDuration`); failures are logged, and a cold start with no
  cached result still returns an upstream error. Hacker News settings are validated at startup and live in
  `appsettings.json` (`HackerNews` section).
- **DI:** controller -> `IStoryService` -> `IHackerNewsClient`; everything is interface-based and swapped with fakes in tests.
- **Missing URLs:** `Story.Url` is `null` for Ask HN-style posts (and for non-http(s) URLs); the UI renders those as plain text.
- **Front end:** a single `vm$` stream (`BehaviorSubject` query -> `switchMap`) drives loading/error/ready states;
  search is debounced and always resets to page 1.

## Quick start

Requirements: .NET 10 SDK and Node.js/npm compatible with the Angular dependencies in `hn-client/package.json`.

The runnable Angular workspace is checked in under `hn-client/`; no global Angular CLI or workspace-generation steps are needed. `frontend-src/` is not used by the normal development or deployment workflow.

```bash
npm ci                         # installs the root development tools
npm --prefix hn-client ci      # installs Angular dependencies
npm start                      # API on http://localhost:5000 + Angular on http://localhost:4200
```

Open http://localhost:4200. Ctrl+C stops both. The Angular dev server proxies `/api` calls to the API (`proxy.conf.json`).

To run them separately:

```bash
dotnet run --project src/HackerNews.Api --urls http://localhost:5000
npm --prefix hn-client start -- --proxy-config proxy.conf.json
```

### Troubleshooting
- **`http proxy error ... ECONNREFUSED` in the Angular terminal:** the API isn't running on port 5000. Start it (or use `npm start`),
  or change the target port in `proxy.conf.json` and restart `ng serve`.
- **Port 5000 already in use:** pick another port in the `start:api` script and in `hn-client/proxy.conf.json`.

## Tests

```bash
npm test                                    # both suites
dotnet test tests/HackerNews.Api.Tests      # API: unit + integration (WebApplicationFactory)
npm --prefix hn-client test -- --watch=false # Angular: component + service specs
```

## Deploy to Azure (single Web App)

The ASP.NET Core app serves the Angular build from `wwwroot` and the API from `/api`, so both run on one Linux App Service. Run the following from the repository root in PowerShell. It publishes the Angular app first, copies it into the API project, publishes the combined app, and deploys a ZIP containing the published files.

### Create the Azure resources (once)

Prerequisites: Azure CLI, .NET 10 SDK, Node.js, and an authenticated Azure account. Choose a subscription and region where both the Linux `F1` tier and .NET 10 runtime are available.

```powershell
az login
az account set --subscription "<subscription-id-or-name>"
if ($LASTEXITCODE -ne 0) { throw "Could not select the Azure subscription" }

$resourceGroup = "hn-reader-rg"
$location = "eastus2"
$planName = "hn-reader-plan"
$appName = "<globally-unique-app-name>"

az group create --name $resourceGroup --location $location
if ($LASTEXITCODE -ne 0) { throw "Could not create the resource group" }

az appservice plan create --name $planName --resource-group $resourceGroup `
  --location $location --is-linux --sku F1
if ($LASTEXITCODE -ne 0) { throw "Could not create the Linux App Service plan" }

# Confirm DOTNETCORE:10.0 is listed before creating the app.
az webapp list-runtimes --os linux --runtime dotnet --output table

az webapp create --name $appName --resource-group $resourceGroup `
  --plan $planName --runtime "DOTNETCORE:10.0"
if ($LASTEXITCODE -ne 0) { throw "Could not create the Web App" }
```

The app name must be globally unique. `F1` is the free, shared tier with limited resources and no production SLA; apps may have cold starts. Confirm its availability for Linux in your selected region before creating the plan. App Service starts the published ASP.NET Core app automatically; no custom startup command is needed.

### Build and deploy (repeat for each release)

Set `$appName` and `$resourceGroup` to your existing Web App and resource group. The resource-creation section above is only needed when setting up a new environment.

```powershell
$ErrorActionPreference = "Stop"

npm --prefix hn-client ci
if ($LASTEXITCODE -ne 0) { throw "Angular dependency installation failed" }

npm --prefix hn-client run build
if ($LASTEXITCODE -ne 0) { throw "Angular build failed" }

New-Item -ItemType Directory -Force src\HackerNews.Api\wwwroot | Out-Null
Copy-Item hn-client\dist\hn-client\browser\* src\HackerNews.Api\wwwroot\ -Recurse -Force

dotnet publish src\HackerNews.Api\HackerNews.Api.csproj --configuration Release --output publish
if ($LASTEXITCODE -ne 0) { throw "ASP.NET Core publish failed" }

if (Test-Path hn-reader.zip) { Remove-Item hn-reader.zip -Force }
# Use tar so ZIP entries have forward-slash paths for the Linux App Service host.
tar.exe -a -c -f hn-reader.zip -C publish .
if ($LASTEXITCODE -ne 0) { throw "Could not package the published app" }

az webapp deploy --name $appName --resource-group $resourceGroup `
  --src-path hn-reader.zip --type zip --track-status false --enriched-errors true
if ($LASTEXITCODE -ne 0) { throw "Azure deployment failed" }

$hostName = az webapp show --name $appName --resource-group $resourceGroup `
  --query defaultHostName --output tsv
if ($LASTEXITCODE -ne 0 -or -not $hostName) { throw "Could not resolve the Web App hostname" }
"https://$hostName"
```

`--track-status false` returns when Azure accepts the ZIP; deployment and the first app start may take a few minutes, especially on the free tier. Use the HTTPS hostname printed above, not the `.scm` management hostname. Do not deploy only the Angular `dist` folder: the Web App also needs the published API. If startup fails, inspect the deployment and application logs in the Azure portal.

## How I used AI

### Key prompts
Planning - Using Claude I fed in the AC from the email.  Asked AI to break this into back-end and front-end work, proposed the architecture, caching strategy and test plan." |
Coding - Write the C# service that fetches the newest 200 stories with bounded concurrency and caches them.
Coding - Write the Angular page using one RxJS view-model with loading/error/ready states.
Testing - Cover all code, test for edge cases such as but not limited to  missing URLs, deleted/dead items, null items, page past the end, cache stampede etc.

### Accepted
- Cache the full list once and filter/page in memory (search never hits Hacker News).
- `IHttpClientFactory` + singleton services; `SemaphoreSlim` double-checked locking to prevent stampedes.
- `switchMap` so stale responses can't overwrite newer ones; debounced search resetting to page 1.

### Modified
- AI first proposed fetching items per requested page;=, changed to load-once-and-cache so search covers all 200 stories.
- Added URL scheme validation (http/https only)
- Added a per-item try/catch so one failed item request doesn't fail the whole list.
- Updated to start concurrently.
- Using CoPilot I ran a code review resulting in:
    Added timeout isolation and caller-cancellation handling & backend regression test
    Prevented paging integer overflow & backend regression tests
    Excluded malformed upstream timestamps & backend regression tests
    Added a cache-expiry regression test that confirms stories reload from upstream after expiration.
- Strengthened Angular retry test to verify the retry makes a second request and clears the error state.
- Had Copilot devise css changes to improve the look of the landing page
- Ran a scan to improve resilence resulting in:
    Adding startup validation for the Hacker News URL, story/concurrency limits, and cache durations.
    Adding a bounded stale-cache fallback for upstream outages, including when every item request fails.
    Treating null story-ID response as invalid upstream data instead of caching it as an empty feed.
    Syncing the Angular bootstrap and runnable source copies and updated the README to explain that they need to stay aligned.
- Added Azure setup steps to readme.

### Rejected
- Per-request upstream fetching (too slow, rate-limit risk) and a distributed cache like Redis (overkill for one instance).
- Server-side search via a third-party index (the data set is 200 titles).
- Updating Angular components for the UI changes instead of CSS as it would add files, inputs, and coordination without necessarily improving the experience and there is no reuse case.
