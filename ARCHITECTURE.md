# Personal Data Logger Architecture

This document describes the current architecture of Personal Data Logger, a .NET 10 background service that polls an IMAP inbox, processes email events from multiple platforms, executes scheduled timed logs, retrieves GitHub release history, and forwards all events to a Personal Log Manager API.

## 📑 Table of Contents

- [Purpose](#-purpose)
- [System Context](#-system-context)
- [Architectural Style](#-architectural-style)
- [Runtime Flow](#-runtime-flow)
- [Components](#-components)
- [Data Architecture](#-data-architecture)
- [Interfaces and Integrations](#-interfaces-and-integrations)
- [Dependency Direction and Rules](#-dependency-direction-and-rules)
- [External Dependencies](#-external-dependencies)
- [Deployment and Operations](#-deployment-and-operations)
- [Testing and Verification](#-testing-and-verification)
- [Design Constraints](#-design-constraints)
- [Cross-Cutting Concerns](#-cross-cutting-concerns)
- [Source Map](#-source-map)

## 🎯 Purpose

This architecture document describes the runtime structure, component responsibilities, data flows, and integration boundaries of Personal Data Logger. The service operates as a standalone .NET console application designed to run continuously as a background process. Its primary responsibility is to monitor an IMAP inbox for email events, apply transformations and filtering rules, and forward standardised event records to a centralised Personal Log Manager API. The document is intended for contributors who need to understand request flows, locate component ownership, and evaluate the impact of changes on event processing semantics, API contracts, and deployment constraints.

## 🌐 System Context

Personal Data Logger operates at the boundary between an IMAP mailbox and a Personal Log Manager API. The service receives email notifications from multiple external platforms (AliExpress, Gandi, PayPal, Profi, Opsgenie) and transforms them into standardised event records. A secondary flow executes scheduled timed logs (e.g., Profi Bot account balance collection) on a daily schedule, and another retrieves the authenticated GitHub account's repositories and their releases and logs any release that has not yet been recorded. All processed events are transmitted to the Personal Log Manager API with timestamps converted to Romanian time.

```mermaid
graph TB
    IMAP["IMAP Server<br/>(Email Source)"]
    PDL["Personal Data Logger<br/>(This Service)"]
    PLMAPI["Personal Log Manager API<br/>(Event Sink)"]
    ProfiAPI["Profi Bot Server API<br/>(Account Data)"]
    GitHubAPI["GitHub REST API<br/>(Repositories and Releases)"]

    IMAP -->|Email Events| PDL
    PDL -->|Processed Events| PLMAPI
    PDL -->|Account Queries| ProfiAPI
    ProfiAPI -->|Account Data| PDL
    PDL -->|Repository and Release Queries| GitHubAPI
    GitHubAPI -->|Repository and Release Data| PDL
```

The principal external boundaries are:

- **IMAP Server:** Inbound email notifications from AliExpress, Gandi, PayPal, Profi, and Opsgenie. The service polls continuously and maintains a checkpoint to prevent duplicate processing.
- **Personal Log Manager API:** Outbound HTTP API for submitting processed events with HMAC authentication and timezone conversion. It is also queried for the events that were already logged, which the GitHub integration uses to avoid duplicate release records.
- **Profi Bot Server API:** Outbound HTTP API for retrieving authenticated account data (balances, enabled status) during scheduled timed logs.
- **GitHub REST API:** Outbound HTTP API for listing the authenticated account's repositories and each repository's releases during scheduled timed logs.

## 🏗️ Architectural Style

Personal Data Logger implements a **concurrent pipeline pattern** orchestrated by a composition root. The service uses **dependency injection** (Microsoft.Extensions.DependencyInjection) to wire components and promote testability. Email polling and timed log execution are independent workers that may terminate independently.

```mermaid
graph LR
    Config["appsettings.json<br/>Environment"]
    IOC["Composition Root<br/>(Program)"]
    EmailW["EmailWorker<br/>(Polling Loop)"]
    TimedW["TimedLogWorker<br/>(Scheduler)"]
    ProfiLog["ProfiBalanceTimedLog<br/>(Scheduled)"]
    Logger["Logger<br/>(NuciLog)"]

    Config -->|Binds| IOC
    IOC -->|Creates| EmailW
    IOC -->|Creates| TimedW
    IOC -->|Creates| ProfiLog
    IOC -->|Creates| Logger
    EmailW -.->|Logs| Logger
    TimedW -.->|Logs| Logger
    ProfiLog -.->|Logs| Logger
```

The principal architecture boundaries are:

- **Composition Root** ([Program.cs](PersonalDataLogger/Program.cs)): Initialises configuration, registers dependencies, and starts the continuous workers.
- **Email Worker** (`Service/EmailWorker.cs`): Polls IMAP, maintains checkpoint state, and dispatches emails to platform-specific processors.
- **Timed Log Worker** (`Service/TimedLogWorker.cs`): Schedules and executes registered timed logs (currently `ProfiBalanceTimedLog`).
- **Processors** (`Service/Processors/`): Platform-specific email extraction and event transformation (AliExpress, Gandi, Google, PayPal, Profi, Opsgenie).
- **Client Services** (`Client/`): External API integrations (Personal Log Manager, Profi Bot Server).

## 🔄 Runtime Flow

```mermaid
graph TD
    Start["Application Start"] -->|Compose| Compose["Compose Services<br/>(DI Container)"]
    Compose --> Email["EmailWorker.WatchEmails"]
    Compose -->|Profi Configured| Timed["TimedLogWorker.WatchTimedLogs"]
    Email --> CheckCP["Load Checkpoint<br/>(imap-checkpoint.json)"]
    CheckCP -->|Fetch| IMAPFetch["EmailProcessor.GetAvailableEmails<br/>(by UID)"]
    IMAPFetch -->|Connection failure| Reconnect["Wait retryDelayMinutes<br/>and reconnect<br/>Retry the same UID"]
    Reconnect --> IMAPFetch
    IMAPFetch -->|For Each Email| Extract["Route to Platform Processor<br/>(AliExpress, Gandi, etc.)"]
    Extract -->|If Matches| ParseEvent["Extract Event Data<br/>(Username, IP, Prize, etc.)"]
    ParseEvent -->|Convert TZ| SendAPI["PersonalLogManagerService.SendPersonalLogToManager<br/>(HMAC Auth)"]
    SendAPI -->|Update| SaveCP["Save Checkpoint<br/>(New UID)"]
    SaveCP -->|Sleep 5s| IMAPFetch

    Timed -->|For Each TimedLog| Wait["Wait Until NextExecution"]
    Wait -->|Configured daily times| ProfiLog["ProfiBalanceTimedLog.Execute"]
    ProfiLog -->|Fetch| ProfiAPI["ProfiAccountsService.GetAccounts<br/>(Authenticated)"]
    ProfiAPI -->|Sum Balances| SendBalance["Send Balance Event<br/>(HMAC Auth)"]
    SendBalance --> Wait

    Wait -->|Configured daily times| GitHubLog["GitHubReleasesTimedLog.Execute"]
    GitHubLog -->|List repositories| GitHubRepos["GitHubService.GetRepositories"]
    GitHubLog -->|Query logged releases| LoggedReleases["PersonalLogManagerService.GetPersonalLogs"]
    GitHubRepos -->|For each repository| GitHubReleases["GitHubService.GetReleases"]
    GitHubReleases -->|Newest to oldest| SendRelease["Send GitRelease Event<br/>until an already-logged release"]
    SendRelease --> Wait

    Err["Unhandled Exception"] -->|Catch| Shutdown["Log Shutdown<br/>Exit Process"]
```

The principal runtime sequence is:

1. **Application Start**: The entry point creates the dependency injection service provider.
2. **Worker Startup**: Two independent `Task.Run()` calls start `EmailWorker.WatchEmails()` and, when the Profi integration is configured, `TimedLogWorker.WatchTimedLogs()`. The main thread waits for the first worker to complete or throw.
3. **Email Polling Loop**: `EmailWorker` loads the checkpoint (UID validity and last processed UID) at startup and polls IMAP every 5 seconds. Each iteration retrieves emails newer than the checkpoint, routes each email to a platform-specific processor, and saves the checkpoint after successful processing.
4. **Scheduled Execution Loop**: `TimedLogWorker` iterates through registered `ITimedLog` implementations, calculates the next execution time for each, sleeps until that time, and executes the log. `ProfiBalanceTimedLog` uses the comma-separated `profiBotServerSettings.scheduledHours` values in local time. `GitHubReleasesTimedLog` uses `gitHubSettings.scheduledHours` together with the shared `ScheduledTimedLog` base class.
5. **GitHub Release Flow**: `GitHubReleasesTimedLog` lists the authenticated account's repositories, queries the Personal Log Manager for the already-logged `GitRelease` sentences, reads every repository's releases from the latest towards the oldest, and logs each release that is not already present. It stops processing a repository at the first release that is already logged, and skips repositories whose releases cannot be retrieved.
6. **Error Handling**: IMAP connection failures during login or retrieval are logged and retried after the configured retry delay (`imapSettings.retryDelayMinutes`, minimum one minute), using a fresh client and the same requested UID. Authentication and command failures are not retried; checkpoint-write failures are logged and the worker continues. Other unhandled exceptions reach the composition root, are logged as fatal, and terminate the process.

## 🧩 Components

| Component | Responsibility | Principal Dependencies | Lifetime or Ownership |
|-----------|----------------|------------------------|-----------------------|
| `EmailWorker` | Polling loop: IMAP login, checkpoint load/save, email retrieval, platform routing, API dispatch | `IEmailProcessor`, five `I*Processor` implementations, `ImapSettings`, `ILogger` | Singleton, retrieved in `Main()` |
| `TimedLogWorker` | Scheduler: iterate registered `ITimedLog` implementations, calculate next execution, execute at scheduled time | `IEnumerable<ITimedLog>`, `ILogger` | Singleton, retrieved in `Main()` |
| `ScheduledTimedLog` | Base class: parse the configured daily `HH:mm` times and calculate the next execution | Configured hours string | Base class, not registered |
| `ProfiBalanceTimedLog` | Configured daily schedule: retrieve Profi accounts, sum balances for enabled accounts, send as timed log event | `IProfiAccountsService`, `IPersonalLogManagerService`, `ProfiBotServerSettings` | Singleton, registered in `ServiceCollection` |
| `GitHubReleasesTimedLog` | Configured daily schedule: list owned repositories, read each repository's releases from latest to oldest, and log the releases that are not already logged | `IGitHubService`, `IPersonalLogManagerService`, `GitHubSettings` | Singleton, registered in `ServiceCollection` when the GitHub token is configured |
| `EmailProcessor` | IMAP connectivity: login, UID validity check, fetch emails by UID range | `ImapSettings`, `ILogger` | Singleton, injected into `EmailWorker` |
| `AliExpressProcessor` | Platform extraction: detect verification code emails, parse email address, emit account login event | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `GandiProcessor` | Platform extraction: detect new device connection, parse username and IP address via regex, emit account login event | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `GoogleProcessor` | Platform extraction: detect English (`security alert`) and Romanian (`alertă de securitate`) security-alert emails, parse Gmail username via regex, emit account login event | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `DiscordProcessor` | Platform extraction: detect new location login emails, parse IP address and location via regex, emit account login event | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `PayPalProcessor` | Platform extraction: detect new device connection (Romanian), parse email address via regex, emit account login event | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `ProfiProcessor` | Platform extraction: detect prize-winning emails, parse account ID and prize description via regex, emit prize event | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `OpsGenieEmailProcessor` | Platform extraction: detect on-call rotation changes, emit shift beginning/ending events | `IPersonalLogManagerService` | Singleton, injected into `EmailWorker` |
| `PersonalLogManagerService` | API client: format events, convert timezone to `Europe/Bucharest`, send HTTP POST with HMAC authentication, and query already-logged events | `PersonalLogManagerSettings`, HTTP client (implicit) | Singleton, injected into processors and timed logs |
| `ProfiAccountsService` | API client: authenticated HTTP GET to retrieve account list from Profi Bot Server | `ProfiBotServerSettings`, HTTP client (implicit) | Singleton, injected into `ProfiBalanceTimedLog` |
| `GitHubService` | API client: authenticated paginated GET requests for owned repositories and their releases | `GitHubSettings`, `HttpClient` (NuciWeb.HTTP), `ILogger` | Singleton, injected into `GitHubReleasesTimedLog` |

## 💾 Data Architecture

The service processes two categories of data: **transient event data** flowing from email or scheduled triggers through processors to the API, and **persistent checkpoint state** for idempotent email processing.

```mermaid
graph LR
    IMAP["IMAP Server"]
    CPF["Checkpoint File<br/>(imap-checkpoint.json)"]
    EMAIL["Email Event<br/>(In-Memory)"]
    PROC["Platform Processor<br/>(Extraction)"]
    LOG["Standardised Event<br/>(In-Memory)"]
    API["Personal Log Manager<br/>API"]

    IMAP -->|Fetch| EMAIL
    CPF -->|Load| IMAP
    EMAIL -->|Route| PROC
    PROC -->|Transform| LOG
    LOG -->|Send| API
    API -->|Success| CPF
```

| Data or Store | Owner | Representation and Storage | Lifecycle or Consistency |
|---------------|-------|----------------------------|--------------------------|
| `EmailCheckpoint` (UID, UidValidity) | `EmailWorker` | JSON file at `${AppContext.BaseDirectory}/imap-checkpoint.json`; loaded at startup, saved after each email | Created on first run; persists across restarts to enable idempotent reprocessing; UID validity change triggers safe reset |
| `AvailableEmail` (Subject, Body, Timestamp, etc.) | `EmailWorker` (transient) | In-memory POCO; fetched from IMAP and immediately routed to processors; no persistence | Single-use lifetime within polling iteration; not retained after routing to processor |
| Standardised Event (EventType, Timestamp, Data Dictionary) | Processor-specific | JSON in HTTP POST body; converted to Romanian time (`Europe/Bucharest`) by `PersonalLogManagerService` before transmission | Sent immediately to API; no local persistence; successful POST response confirms receipt |
| Account Balances (Account ID, Balance, Currency, IsEnabled) | `ProfiBalanceTimedLog` (transient) | Retrieved from Profi Bot Server API on schedule; aggregated in memory; no persistence | Summed for enabled accounts; sent immediately as an event; no retention |
| GitHub Release History (Repository, Version, Published timestamp) | `GitHubReleasesTimedLog` (transient) | Retrieved from the GitHub API and the Personal Log Manager query on schedule; retained in memory only for the duration of one execution | Used to determine which releases are already logged; no local persistence; deduplication relies on the Personal Log Manager records |

## 🔌 Interfaces and Integrations

| Interface or Integration | Direction | Contract | Owner | Failure Semantics |
|--------------------------|-----------|----------|-------|-------------------|
| IMAP Server | Inbound | IMAP protocol (port 993 implicit TLS); fetch emails by UID range; credentials from `ImapSettings` | `EmailProcessor`; retry policy in `EmailWorker` | I/O, socket, timeout, IMAP protocol, authentication-state, and disconnected-client failures during login or retrieval trigger reconnection after the configured retry delay, without a retry limit or UID advancement. Other failures propagate. |
| Personal Log Manager API | Outbound | HTTP POST to `/event` endpoint; HMAC-SHA256 authentication; JSON body with event type, timestamp, and data; timezone converted to `Europe/Bucharest` | `PersonalLogManagerService` | HTTP errors logged; event discarded (no retry or queue); polling continues |
| Personal Log Manager API (query) | Outbound | HTTP GET to `/PersonalLog` with the `Template` filter and a large `Count`; HMAC-SHA256 authentication; returns rendered log sentences | `PersonalLogManagerService` | HTTP errors logged and rethrown; the GitHub timed log execution fails without recording partial state |
| Profi Bot Server API | Outbound | HTTP GET to `/Users/{username}/accounts`; HMAC-SHA256 authentication; JSON response with account objects (ID, balance, currency, isEnabled) | `ProfiAccountsService` | HTTP errors logged; timed log execution fails; `TimedLogWorker` continues to next scheduled log |
| GitHub REST API | Outbound | HTTP GET to `/user/repos` and `/repos/{owner}/{repository}/releases` with 100 items per page; bearer-token authentication; `application/vnd.github+json` media type | `GitHubService` | HTTP errors logged; a repository whose releases cannot be retrieved is skipped; the remaining repositories are still processed |
| Email Platform Notifications | Inbound | Email protocol (IMAP); subject and body contain platform-specific signals (e.g., "Your AliExpress verification code", "security alert", or "alertă de securitate") | Platform-specific processors | Non-matching emails ignored; unparseable data fields logged as warnings; event sent with partial or default data |

## 🧭 Dependency Direction and Rules

The service observes a **strict acyclic dependency direction**: composition root → workers → processors/services → configuration and logger. Processors are pluggable and stateless; they depend only on `IPersonalLogManagerService` and the logger. Workers consume interfaces, and the timed-log worker schedules registered `ITimedLog` implementations.

```mermaid
graph TB
    Program["Program.cs<br/>(Composition Root)"]
    EmailW["EmailWorker"]
    TimedW["TimedLogWorker"]
    ProcA["AliExpressProcessor"]
    ProcG["GandiProcessor"]
    ProcGo["GoogleProcessor"]
    ProcD["DiscordProcessor"]
    ProcP["PayPalProcessor"]
    ProcPr["ProfiProcessor"]
    ProcO["OpsGenieProcessor"]
    ClientPLM["PersonalLogManagerService"]
    ClientProfi["ProfiAccountsService"]
    ClientGitHub["GitHubService"]
    EmailProc["EmailProcessor"]
    Config["Configuration"]
    Logger["ILogger"]

    Program -->|creates| EmailW
    Program -->|creates| TimedW
    Program -->|creates| ProcA
    Program -->|creates| ProcG
    Program -->|creates| ProcGo
    Program -->|creates| ProcD
    Program -->|creates| ProcP
    Program -->|creates| ProcPr
    Program -->|creates| ProcO
    Program -->|creates| ClientPLM
    Program -->|creates| ClientProfi
    Program -->|creates| ClientGitHub
    Program -->|creates| EmailProc

    EmailW -->|depends| EmailProc
    EmailW -->|depends| ProcA
    EmailW -->|depends| ProcG
    EmailW -->|depends| ProcGo
    EmailW -->|depends| ProcD
    EmailW -->|depends| ProcP
    EmailW -->|depends| ProcPr
    EmailW -->|depends| ProcO
    EmailW -->|depends| Config
    EmailW -->|depends| Logger

    TimedW -->|depends| Logger
    TimedW -->|schedules| ProfiLog
    TimedW -->|schedules| GitHubLog["GitHubReleasesTimedLog"]
    ProfiLog -->|depends| ClientPLM
    ProfiLog -->|depends| ClientProfi
    GitHubLog -->|depends| ClientPLM
    GitHubLog -->|depends| ClientGitHub

    ProcA -->|depends| ClientPLM
    ProcG -->|depends| ClientPLM
    ProcGo -->|depends| ClientPLM
    ProcD -->|depends| ClientPLM
    ProcP -->|depends| ClientPLM
    ProcPr -->|depends| ClientPLM
    ProcO -->|depends| ClientPLM

    ClientPLM -->|depends| Config
    ClientProfi -->|depends| Config
    ClientGitHub -->|depends| Config
```

The principal dependency rules are:

- **Permitted**: Composition root → everything; workers → processors and HTTP clients; processors → `IPersonalLogManagerService` and logger; HTTP clients → configuration.
- **Prohibited**: Processors must not depend on workers, other processors, or checkpoint state; workers must not have circular dependencies; configuration objects must not create services.

## 📦 External Dependencies

| Dependency | Responsibility | Integration Boundary | Architectural Consequence |
|------------|----------------|----------------------|---------------------------|
| `NuciLog` | Structured logging and operation tracking | Injected as `ILogger` singleton; all components log via `ILogger` methods | Consistent log format and operation correlation across all workers and processors |
| `MailKit` | IMAP protocol implementation | Encapsulated in `EmailProcessor`; called only from `EmailWorker` | The client is replaced on each login; `EmailWorker` owns connection retries and UID checkpoint semantics. |
| `System.Net.Http` (implicit) | HTTP client for API calls | Implicit in `PersonalLogManagerService` and `ProfiAccountsService`; created per-service or pooled by .NET | Timeout and retry semantics delegated to HttpClient default behaviour; no explicit retry loop implemented |
| `NuciWeb.HTTP` | HttpClient creation with a realistic User-Agent for the GitHub integration | Used by `GitHubService` to create its `HttpClient` | Centralises user-agent handling for the outbound GitHub requests |
| `System.Text.Json` | JSON serialisation for checkpoint persistence and HTTP bodies | Used in `EmailWorker.LoadCheckpoint()` and implicitly in HTTP client serialisation | Ensures compact, idempotent checkpoint persistence; no custom serialisation needed |
| `Microsoft.Extensions.DependencyInjection` | Service container and lifetime management | Instantiated in `Program.CreateIOC()`; all components registered as singletons | All workers and processors are singletons; no per-request scoping |

## 🚀 Deployment and Operations

Personal Data Logger is distributed as a console application (.NET 10 executable). The service is intended to run continuously as a background process on a single host with network access to the IMAP server and Personal Log Manager API.

The service maintains a single persistent file, `imap-checkpoint.json`, in the application base directory (`AppContext.BaseDirectory`). This file records the IMAP UID validity and last-processed UID to enable idempotent polling across restarts. No database or external state management is required.

| Concern | Current Design | Architectural Consequence |
|---------|----------------|---------------------------|
| **Process topology** | Single process; two independent worker threads (EmailWorker and TimedLogWorker) orchestrated by `Main()` | No inter-process state sharing; termination of either worker terminates the entire process |
| **Persistent state** | Single JSON checkpoint file (`imap-checkpoint.json`) in application base directory | Manually delete checkpoint to force reprocessing from beginning; restart preserves state automatically |
| **Scalability** | Single-threaded per worker; no queue or batching | Polling interval (5 seconds for emails, scheduled for timed logs) is fixed; no dynamic load shedding or backpressure |
| **Availability** | Process termination required to stop; no graceful shutdown hook | Abrupt termination may leave checkpoint in inconsistent state; operator must ensure clean shutdown via SIGTERM handling (not implemented) |
| **Resource use** | RAM footprint minimal (checkpoint in memory, no caching); one IMAP connection per EmailWorker | No explicit resource limits; relies on host OS process limits |

## ✅ Testing and Verification

The [PersonalDataLogger.UnitTests](PersonalDataLogger.UnitTests/) NUnit project verifies API clients, processor transformations, timed-log scheduling and execution, and email-worker connection retries. [EmailWorkerTests.cs](PersonalDataLogger.UnitTests/Service/EmailWorkerTests.cs) verifies retry UID retention, initial and repeated connection failures, non-retryable failures, and repeated worker invocations without real delays. Live integrations still require manual verification using non-production services and credentials.

Verification points of architectural significance:

- **Checkpoint persistence**: Restart the service mid-polling; verify that `imap-checkpoint.json` is loaded and no emails are reprocessed.
- **Platform-specific extraction**: Send test emails to the IMAP inbox matching each processor's signal (e.g., AliExpress verification code); verify that events are emitted with correct platform and data fields.
- **Timezone conversion**: Verify that event timestamps are converted to `Europe/Bucharest` time in API requests.
- **Timed log execution**: Advance the system clock to 06:30; verify that `ProfiBalanceTimedLog` executes and sends an event with the summed enabled-account balance.
- **GitHub release logging**: Configure a GitHub token, run the service once before a scheduled time, and verify that every unpublished release that is not already logged is stored as a `GitRelease` event, and that a second execution does not duplicate them.
- **Error handling**: Disconnect the IMAP server mid-polling; verify that connection failures are logged, the process remains active, and retrieval resumes from the same checkpoint after reconnection. Verify that authentication failures still terminate the process.

Execute the principal automated verification with:

```bash
dotnet test personal-data-logger.slnx
```

## ⚠️ Design Constraints

- **Synchronous polling**: Email polling and timed log execution are synchronous `Thread.Sleep()` loops, not async/await. This simplifies state management but limits throughput and scalability.
- **No queueing or retry**: Events that fail to send to the Personal Log Manager API are discarded immediately. No persistence or retry mechanism exists; lost events are not recovered.
- **Fixed checkpoint file location**: The checkpoint file is always stored at `${AppContext.BaseDirectory}/imap-checkpoint.json`. No configuration option to specify a custom path; this may cause issues if the application runs from a read-only directory.
- **UID validity assumption**: The checkpoint assumes IMAP UID validity never changes during the service lifetime. A mailbox reset (e.g., mailbox recreated) will silently reset the checkpoint, but an incorrect UID validity could cause reprocessing or data loss.
- **Romanian timezone hardcoded**: All timestamps sent to the Personal Log Manager API are converted to `Europe/Bucharest` time. No configuration option to specify an alternative timezone.
- **Single timed log**: Only `ProfiBalanceTimedLog` is registered by default. Registering additional `ITimedLog` implementations requires code changes in `Program.CreateIOC()`.
- **GitHub release assumptions**: The GitHub timed log assumes that all releases newer than the newest logged release are already logged. It stops scanning a repository at the first already-logged release, so a gap in the logged history would not be filled. Draft and unpublished releases are never logged.
- **No graceful shutdown**: The service terminates immediately on the first worker failure or unhandled exception. No SIGTERM handler, no graceful drain period, no cleanup of IMAP connection.

## 🧵 Cross-Cutting Concerns

### Error Handling

External client failures are logged at their owning boundary and rethrown. `EmailWorker` retries I/O, socket, timeout, IMAP protocol, authentication-state, and disconnected-client exceptions only around IMAP login and retrieval. Each failure produces a warning and a configurable delay (`imapSettings.retryDelayMinutes`, minimum one minute), followed by a fresh login and a retry with the same requested UID. The retry boundary excludes email dispatch and checkpoint writes; a checkpoint-write failure is logged and the loop continues. During scheduled execution, `TimedLogWorker` records a timed-log failure and continues its loop; it has no retry loop or fallback. Platform processors do not throw on unparseable email data; they emit partial events with default or warning-logged fields.

### Observability

The service logs to NuciLog with lifecycle operations and the operation keys defined in [MyOperation.cs](PersonalDataLogger/Logging/MyOperation.cs):
- `StartUp`: Application startup
- `ShutDown`: Application shutdown
- `EmailLogIn` and `EmailLogOut`: IMAP session boundaries
- `WatchEmails`: Email polling loop
- `ProcessEmail`: Individual email processing
- `ExecuteTimedLog`: Timed log execution
- `GetGitHubRepositories` and `GetGitHubReleases`: GitHub REST API retrieval
- `GetPersonalLogs`: Query of the already-logged events
- `GetProfiAccounts`: Profi Bot Server request and response validation
- `CalculateProfiAccountsBalance`: Enabled-account filtering and balance aggregation
- `StoreLog`: Personal Log Manager request and response
- `Unknown`: Catch-all for unclassified operations

The Profi balance path records the HTTP method, response codes, total and enabled account counts, and aggregate amount. It does not record credentials, the Profi username, request endpoint, or individual account balances. No structured tracing or spans are implemented; correlation is limited to operation keys. The log destination is configured in `appsettings.json`.

### Configuration

Configuration is loaded from `appsettings.json` using Microsoft.Extensions.Configuration. All settings are stored as singletons in configuration POCOs (`PersonalLogManagerSettings`, `ImapSettings`, etc.) and injected into dependent components. The `GitHubSettings.IsConfigured` predicate controls whether the GitHub timed log is registered, in the same way as `ProfiBotServerSettings.IsConfigured` controls the Profi timed log. `PersonalLogManagerSettings.IsDryRun` suppresses every Personal Log Manager write request: stored events are logged with their full payload instead of being sent. Read operations, such as the existing-log query, are unaffected and still reach the Personal Log Manager so that duplicate detection remains accurate. Sensitive values (API keys, passwords, the GitHub token) are not validated at startup; missing credentials result in runtime failures during the first API call or IMAP login.

### Concurrency and Resource Use

Two independent worker threads (`EmailWorker` and `TimedLogWorker`) run concurrently but do not share mutable state. Each worker maintains its own checkpoint state (in memory for `TimedLogWorker`; file-backed for `EmailWorker`). No explicit synchronisation or locking is used; contention is limited to singleton dependency injection and logging. The IMAP connection is held open for the lifetime of the `EmailWorker` and is not pooled. HTTP clients for API calls are not explicitly pooled.

## 🗺️ Source Map

| Area | Path |
|------|------|
| Entry point and composition root | [Program.cs](PersonalDataLogger/Program.cs) |
| Email polling and checkpoint state | [Service/EmailWorker.cs](PersonalDataLogger/Service/EmailWorker.cs) |
| Scheduled log execution | [Service/TimedLogWorker.cs](PersonalDataLogger/Service/TimedLogWorker.cs) |
| Profi balance timed log | [Service/ProfiBalanceTimedLog.cs](PersonalDataLogger/Service/ProfiBalanceTimedLog.cs) |
| IMAP connectivity | [Service/Processors/EmailProcessor.cs](PersonalDataLogger/Service/Processors/EmailProcessor.cs) |
| Platform-specific processors | [Service/Processors/](PersonalDataLogger/Service/Processors/) |
| Personal Log Manager API client | [Client/PersonalLogManagerService.cs](PersonalDataLogger/Client/PersonalLogManagerService.cs) |
| Profi Bot Server API client | [Client/ProfiAccountsService.cs](PersonalDataLogger/Client/ProfiAccountsService.cs) |
| Configuration model classes | [Configuration/](PersonalDataLogger/Configuration/) |
| Logging operation definitions | [Logging/](PersonalDataLogger/Logging/) |

## Implementation Reference

| Responsibility | Location | Symbol |
| --- | --- | --- |
| Composition and registration | [Program.cs](PersonalDataLogger/Program.cs) | `Program.Main`, `Program.CreateIOC` |
| Email polling and checkpoint process | [Service/EmailWorker.cs](PersonalDataLogger/Service/EmailWorker.cs) | `EmailWorker.WatchEmails`, `ProcessAvailableEmails`, `LoadCheckpoint`, `SaveCheckpoint` |
| IMAP retrieval | [Service/Processors/EmailProcessor.cs](PersonalDataLogger/Service/Processors/EmailProcessor.cs) | `EmailProcessor.LogIn`, `GetAvailableEmails`, `LogOut` |
| Timed-log scheduling | [Service/TimedLogWorker.cs](PersonalDataLogger/Service/TimedLogWorker.cs) | `TimedLogWorker.WatchTimedLogs`, `WatchTimedLog` |
| Profi balance event | [Service/ProfiBalanceTimedLog.cs](PersonalDataLogger/Service/ProfiBalanceTimedLog.cs) | `ProfiBalanceTimedLog.GetNextExecution`, `Execute` |
| Platform transformations | [Service/Processors/](PersonalDataLogger/Service/Processors/) | `*Processor.ProcessEmail` |
| Personal Log Manager API client | [Client/PersonalLogManagerService.cs](PersonalDataLogger/Client/PersonalLogManagerService.cs) | `SendPersonalLogToManager`, `GetPersonalLogs`, `ConvertToRomanianTime` |
| Profi Bot Server API client | [Client/ProfiAccountsService.cs](PersonalDataLogger/Client/ProfiAccountsService.cs) | `GetEnabledAccountsBalance`, `CalculateEnabledAccountsBalance` |
| GitHub API client | [Client/GitHubService.cs](PersonalDataLogger/Client/GitHubService.cs) | `GetRepositories`, `GetReleases` |
| GitHub release timed log | [Service/GitHubReleasesTimedLog.cs](PersonalDataLogger/Service/GitHubReleasesTimedLog.cs) | `Execute`, `LogRepositoryReleases`, `GetLoggedReleases` |
| Timed log scheduling base | [Service/ScheduledTimedLog.cs](PersonalDataLogger/Service/ScheduledTimedLog.cs) | `GetNextExecution`, `GetScheduledHours` |
| Configuration and data | [Configuration/](PersonalDataLogger/Configuration/), [Service/Models/](PersonalDataLogger/Service/Models/), [Client/](PersonalDataLogger/Client/) | Settings and DTO types |

## Test Reference

| Behaviour | Location | Test group |
| --- | --- | --- |
| Personal Log Manager request/auth/timezone behaviour | [PersonalLogManagerServiceTests.cs](PersonalDataLogger.UnitTests/Client/PersonalLogManagerServiceTests.cs) | `PersonalLogManagerServiceTests` |
| Profi API and balance aggregation | [ProfiAccountsServiceTests.cs](PersonalDataLogger.UnitTests/Client/ProfiAccountsServiceTests.cs) | `ProfiAccountsServiceTests` |
| GitHub API retrieval, pagination, and authentication | [GitHubServiceTests.cs](PersonalDataLogger.UnitTests/Client/GitHubServiceTests.cs) | `GitHubServiceTests` |
| GitHub release deduplication, ordering, and resilience | [GitHubReleasesTimedLogTests.cs](PersonalDataLogger.UnitTests/Service/GitHubReleasesTimedLogTests.cs) | `GitHubReleasesTimedLogTests` |
| Profi request validation/data contract | [GetProfiAccountsRequestTests.cs](PersonalDataLogger.UnitTests/Client/GetProfiAccountsRequestTests.cs) | `GetProfiAccountsRequestTests` |
| Daily schedule and timed event | [ProfiBalanceTimedLogTests.cs](PersonalDataLogger.UnitTests/Service/ProfiBalanceTimedLogTests.cs) | `ProfiBalanceTimedLogTests` |
| Platform parsing and template mapping | [Service/Processors/](PersonalDataLogger.UnitTests/Service/Processors/) | Matching `*ProcessorTests` classes |
| Email worker, IMAP lifecycle, timed worker, composition, and end-to-end flows | None | Coverage gap; no direct tests |

For bidirectional feature and source navigation, see [docs/feature-map.md](docs/feature-map.md), [docs/code-map.md](docs/code-map.md), and [docs/documentation-coverage.md](docs/documentation-coverage.md).