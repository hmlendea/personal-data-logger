# Documentation Coverage

This is the traceability audit for the current repository. It records both directions: concept to implementation and implementation to documentation.

## Concept-to-Code Audit

| Concept | Entry point | Principal implementation | Data/configuration | Registration | Tests | Status |
| --- | --- | --- | --- | --- | --- | --- |
| Email polling and dispatch | `Program.Main` | `EmailWorker.WatchEmails`, `GetAvailableEmails`, `ProcessAvailableEmails` | `AvailableEmail*`, `EmailCheckpoint`, `ImapSettings` | `Program.CreateIOC` | [EmailWorkerTests.cs](../PersonalDataLogger.UnitTests/Service/EmailWorkerTests.cs) | Connection retries, retry delay, and lifecycle covered; dispatch and persistence gaps remain |
| IMAP retrieval | `EmailWorker.WatchEmails` | `EmailProcessor.LogIn`, `GetAvailableEmails`, `LogOut` | `ImapSettings` | `Program.CreateIOC` | None direct | Documented; protocol gap |
| AliExpress processing | Email sender route | `AliExpressProcessor.ProcessEmail` | `AvailableEmail`, `AliExpressSettings` | `Program.CreateIOC` | `AliExpressProcessorTests` | Covered by unit tests only |
| Gandi processing | Email sender route | `GandiProcessor.ProcessEmail` | `AvailableEmail` | `Program.CreateIOC` | `GandiProcessorTests` | Covered by unit tests only |
| Google processing | Email sender route | `GoogleProcessor.ProcessEmail` | `AvailableEmail`; English `security alert` and Romanian `alertă de securitate` subjects | `Program.CreateIOC` | `GoogleProcessorTests` | Covered by unit tests only |
| Discord processing | Email sender route | `DiscordProcessor.ProcessEmail` | `AvailableEmail` | `Program.CreateIOC` | `DiscordProcessorTests` | Covered by unit tests only |
| PayPal processing | Email sender route | `PayPalProcessor.ProcessEmail` | `AvailableEmail` | `Program.CreateIOC` | `PayPalProcessorTests` | Covered by unit tests only |
| Profi notification processing | Email sender route | `ProfiProcessor.ProcessEmail` | `AvailableEmail` | `Program.CreateIOC` | `ProfiProcessorTests` | Covered by unit tests only |
| Opsgenie processing | Email sender route | `OpsGenieEmailProcessor.ProcessEmail` | `AvailableEmail`, `PersonalSettings` | `Program.CreateIOC` | `OpsGenieEmailProcessorTests` | Covered by unit tests only |
| Personal Log Manager submission | Processors and `ProfiBalanceTimedLog.Execute` | `PersonalLogManagerService.SendPersonalLogToManager` | `StoreLogRequest`, `PersonalLogManagerSettings` | `Program.CreateIOC` | `PersonalLogManagerServiceTests` | Covered by unit tests; live boundary gap |
| Timed-log scheduling | `Program.Main` when Profi configured | `TimedLogWorker.WatchTimedLogs`, `WatchTimedLog` | `ITimedLog`, `ProfiBotServerSettings` | Conditional `CreateIOC` registration | No worker tests | Documented; orchestration gap |
| Profi balance event | Timed-log scheduler | `ProfiBalanceTimedLog.GetNextExecution`, `Execute` | `ProfiAccount`, settings, event dictionary | Conditional `CreateIOC` registration | `ProfiBalanceTimedLogTests` | Unit covered |
| Profi account retrieval and sum | `ProfiBalanceTimedLog.Execute` | `ProfiAccountsService.GetEnabledAccountsBalance` | Request/response/account DTOs | Conditional `CreateIOC` registration | `ProfiAccountsServiceTests`, `GetProfiAccountsRequestTests` | Unit covered; live boundary gap |
| GitHub release logging | `Program.Main` when GitHub configured | `GitHubReleasesTimedLog.Execute`, `GitHubService.GetRepositories`, `GitHubService.GetReleases` | `GitHubSettings`, GitHub DTOs, `GetPersonalLogsRequest`, `GetPersonalLogsResponse` | Conditional `CreateIOC` registration | `GitHubReleasesTimedLogTests`, `GitHubServiceTests`, `PersonalLogManagerServiceTests` | Unit covered; live GitHub boundary gap |
| Configuration binding | `Program.CreateIOC` | `ConfigurationBuilder`, `config.Bind` | `appsettings.json`, settings POCOs | Composition root | None | Documented; validation gap |
| Logging and operations | All workers/clients | `MyOperation`, `MyLogInfoKey`, injected `ILogger` calls | `NuciLoggerSettings` | `Program.CreateIOC` | Indirect only | Documented; no direct tests |
| CI, release, and security | GitHub workflows | `dotnet.yml`, `github-release.yml`, `security.yml` | Project files and external build helper | GitHub Actions | CI build/test; release asset publication; dependency and CodeQL scanning | Documented |

## Algorithm Audit

| Algorithm | Implementation | Direct tests | Gap |
| --- | --- | --- | --- |
| UID checkpoint recovery and routing | `EmailWorker.ProcessAvailableEmails`, `LoadCheckpoint`, `SaveCheckpoint` | None | Branches, persistence, and sender routing are untested as a process |
| Next daily 06:30 execution | `ProfiBalanceTimedLog.GetNextExecution` | `ProfiBalanceTimedLogTests` | Time-zone/DST integration behaviour is not tested against a real clock |
| Enabled-account sum | `ProfiAccountsService.CalculateEnabledAccountsBalance` | `ProfiAccountsServiceTests` | No live response-contract test |
| GitHub release deduplication | `GitHubReleasesTimedLog.Execute`, `GetLoggedReleases`, `LogRepositoryReleases` | `GitHubReleasesTimedLogTests` | No live GitHub-to-query integration test |
| Platform parsing/template mapping | Each `*Processor.ProcessEmail` | Matching `*ProcessorTests` | No complete email-to-API integration test |

## Inverse Audit

All substantial production areas are indexed in [code-map.md](code-map.md). The following documentation links are the reverse navigation targets:

| Implementation area | Documentation |
| --- | --- |
| Composition, workers, clients, processors | [ARCHITECTURE.md](../ARCHITECTURE.md), [feature-map.md](feature-map.md) |
| DTOs, models, configuration, logging | [feature-map.md](feature-map.md), [ARCHITECTURE.md](../ARCHITECTURE.md) |
| Unit tests | [feature-map.md](feature-map.md), this audit |
| CI and release | [feature-map.md](feature-map.md), [README.md](../README.md) |

## Explicit Gaps

- No integration or end-to-end test project exists.
- No direct tests cover `Program`, `EmailProcessor`, or `TimedLogWorker`. `EmailWorker` tests cover connection retries, the configured retry delay, UID retention across failed fetches, logout fault tolerance, and lifecycle, but not successful dispatch or checkpoint persistence.
- The GitHub release flow is covered by unit tests only; the live GitHub API and the log-query parsing against real Personal Log Manager sentences are not verified.
- No automated check validates configuration binding, required secrets, or conditional timed-log registration.
- External API failure, retry absence, checkpoint file permissions, and IMAP UID reset behaviour are not covered by end-to-end tests.

These are documented limitations, not claims of complete coverage.