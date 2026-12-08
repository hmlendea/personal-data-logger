[![Donate](https://img.shields.io/badge/-%E2%99%A5%20Donate-%23ff69b4)](https://hmlendea.go.ro/funding)
[![Latest Release](https://img.shields.io/github/v/release/hmlendea/personal-data-logger)](https://github.com/hmlendea/personal-data-logger/releases/latest)
[![Build Status](https://github.com/hmlendea/personal-data-logger/actions/workflows/dotnet.yml/badge.svg)](https://github.com/hmlendea/personal-data-logger/actions/workflows/dotnet.yml)
[![Security Scan](https://github.com/hmlendea/personal-data-logger/actions/workflows/security.yml/badge.svg)](https://github.com/hmlendea/personal-data-logger/actions/workflows/security.yml)
[![License](https://img.shields.io/github/license/hmlendea/personal-data-logger)](https://github.com/hmlendea/personal-data-logger/blob/master/LICENSE)

# Personal Data Logger

Personal Data Logger is a .NET 10 background service that polls an IMAP inbox, processes supported email events, executes timed logs, and forwards the resulting events to a Personal Log Manager API.

## 📑 Table of Contents

- [Capabilities](#capabilities)
- [Usage](#usage)
- [Known Limitations](#known-limitations)
- [System Requirements](#system-requirements)
- [Installation](#installation)
- [Configuration](#configuration)
- [Project Structure](#project-structure)
- [Architecture](#architecture)
- [Development](#development)
- [GitHub Actions](#github-actions)
- [Deployment](#deployment)
- [Contributing](#contributing)
- [Code of Conduct](#code-of-conduct)
- [Security](#security)
- [Privacy and Data](#privacy-and-data)
- [Project Engagement](#project-engagement)
- [License](#license)

## ✨ Capabilities

- Connects to an IMAP server and reads inbox emails
- Polls continuously (every 5 seconds)
- Reconnects automatically after transient IMAP connection failures while retaining the requested UID
- Keeps a persistent checkpoint based on IMAP UID to prevent duplicate processing
- Applies maximum email age filtering
- Retrieves Profi Bot Server account balances at configured local times
- Logs GitHub releases for every owned repository at configured local times, skipping releases that are already logged
- Processes email events from multiple platforms (AliExpress, Discord, Gandi, Google, PayPal, Profi), including English and Romanian Google security-alert subjects
- Detects and handles Opsgenie on-call rotation notifications
- Converts timestamps to Romanian time (`Europe/Bucharest`) before sending to the API

## 🚀 Usage

```bash
dotnet run --project PersonalDataLogger/PersonalDataLogger.csproj
```

## ⚠️ Known Limitations

- Transient IMAP connection failures are retried indefinitely at a configurable interval (`imapSettings.retryDelayMinutes`, minimum one minute). Authentication failures are not retried; checkpoint persistence failures are logged and the worker continues.
- Events sent to the Personal Log Manager API are not queued locally or retried after an HTTP failure.
- GitHub release logging assumes that all releases newer than the newest logged release are already logged, so it processes each repository from the latest release towards the oldest and stops at the first release that is already logged.

## 🖥️ System Requirements

| Component | Minimum | Recommended |
|-----------|---------|-------------|
| .NET SDK/Runtime | .NET 10.0 | .NET 10.0 LTS |
| Operating System | Linux, macOS, Windows | Linux |
| RAM | 256 MB | 512 MB |
| Network | IMAP and API connectivity | Dedicated network access |

## 📦 Installation

### Installation from Source

```bash
git clone https://github.com/hmlendea/personal-data-logger.git
cd personal-data-logger
dotnet build personal-data-logger.slnx
dotnet run --project PersonalDataLogger/PersonalDataLogger.csproj
```

## ⚙️ Configuration

### Configuration Files

| File | Scope | Purpose |
|------|-------|---------|
| `appsettings.json` | Application | IMAP, API, and service settings |

### Secret Management

Sensitive configuration must be supplied through environment-specific configuration or secure secret-management systems. Never commit the following to version control:

- API keys and HMAC secrets for `personalLogManagerSettings`
- IMAP server credentials
- Profi Bot Server API keys and HMAC secrets
- The GitHub access token configured in `gitHubSettings`

Configuration example:

```json
{
  "personalLogManagerSettings": {
    "baseUrl": "https://example.local",
    "apiKey": "<api-key>",
    "hmacSharedSecretKey": "<hmac-secret>",
    "clientId": "<client-id>",
    "isDryRun": false
  },
  "imapSettings": {
    "server": "imap.example.local",
    "port": 993,
    "username": "user@example.local",
    "password": "<password>",
    "maxEmailAge": 1800,
    "retryDelayMinutes": 5
  },
  "personalSettings": {
    "employerName": "My Employer"
  },
  "aliExpressSettings": {
    "emailAddress": "user@example.local"
  },
  "profiBotServerSettings": {
    "accountName": "Hori",
    "scheduledHours": "06:30,18:00",
    "accountsEndpoint": "/Users/{username}/accounts",
    "baseUrl": "https://profi.example.local",
    "clientId": "Bruno",
    "hmacSharedSecretKey": "<hmac-secret>",
    "userApiKey": "<user-api-key>",
    "username": "hori"
  },
  "gitHubSettings": {
    "apiKey": "<github-token>",
    "scheduledHours": "07:00"
  },
  "nuciLoggerSettings": {
    "minimumLevel": "Debug",
    "logFilePath": "logfile.log",
    "isFileOutputEnabled": true
  }
}
```

`profiBotServerSettings.scheduledHours` accepts one or more comma-separated times in `HH:mm` format. Each configured time runs once per day in the server's local time zone.

`gitHubSettings.scheduledHours` accepts the same format. When `gitHubSettings.apiKey` is configured, the service retrieves every repository owned by the authenticated account, reads each repository's releases from the latest towards the oldest, and logs every release that is not already logged in the Personal Log Manager. Draft and unpublished releases are ignored.

`personalLogManagerSettings.isDryRun` enables a dry run for testing. When it is `true`, no write request is sent to the Personal Log Manager: stored events are written to the console log with their full payload instead. Read requests, such as the existing-log query, are still sent so that duplicate detection keeps working. Set it back to `false` for normal operation.

## 🗂️ Project Structure

The repository contains a .NET solution with separate application and unit-test projects.

### Projects and Packages

| Project | Type | Purpose |
|---------|------|---------|
| `PersonalDataLogger/PersonalDataLogger.csproj` | Executable | Background service for collecting and forwarding personal events |
| `PersonalDataLogger.UnitTests/PersonalDataLogger.UnitTests.csproj` | NUnit test project | Unit tests for the application services and processors |

### Directories

| Directory | Purpose |
|-----------|---------|
| `PersonalDataLogger/Service/` | Email polling, timed log execution, and email processors |
| `PersonalDataLogger/Client/` | API client services, including the Personal Log Manager, Profi Bot Server, and GitHub integrations |
| `PersonalDataLogger/Configuration/` | Configuration model classes |
| `PersonalDataLogger/Logging/` | Logging operation and key definitions |

## 🏗️ Architecture

See the [architecture documentation](ARCHITECTURE.md) for the system context, principal components, runtime flows, ownership boundaries, dependencies, constraints, and extension points.

Agent-oriented traceability is available in the [feature map](docs/feature-map.md), [code map](docs/code-map.md), and [documentation coverage audit](docs/documentation-coverage.md).

## 🛠️ Development

### Requirements

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Setup

```bash
git clone https://github.com/hmlendea/personal-data-logger.git
cd personal-data-logger
dotnet restore personal-data-logger.slnx
```

### Build

```bash
dotnet build personal-data-logger.slnx
```

### Run

```bash
dotnet run --project PersonalDataLogger/PersonalDataLogger.csproj
```

### Test

```bash
dotnet test personal-data-logger.slnx
```

### Release

Releases are published from GitHub releases. Publishing a release whose tag (for example `v1.2.3`) marks the version triggers the [GitHub Release](https://github.com/hmlendea/personal-data-logger/blob/master/.github/workflows/github-release.yml) workflow, which builds the versioned archives for every supported runtime and attaches them to that release.

```bash
gh release create v1.2.3 --title "v1.2.3" --generate-notes
```

The workflow downloads and executes an external build helper from `https://raw.githubusercontent.com/hmlendea/dotnet-release-scripts/master/dotnet/<version>.sh`.

**Note:** Piping into `bash` is an intensely controversial topic. Please review any external scripts before running them in your environment!

### Dependencies

| Package | Version | Scope | Purpose |
|---------|---------|-------|---------|
| NuciLog | Latest | Runtime | Structured logging and diagnostics |

## ⚙️ GitHub Actions

| Workflow | Purpose | What it does |
|----------|---------|--------------|
| [ .NET ](https://github.com/hmlendea/personal-data-logger/blob/master/.github/workflows/dotnet.yml) | Continuous integration | Restores, builds, and tests the solution on pushes and pull requests to `master` |
| [ GitHub Release ](https://github.com/hmlendea/personal-data-logger/blob/master/.github/workflows/github-release.yml) | Release distribution | Builds self-contained archives for each supported runtime and attaches them to the published GitHub release |
| [ Security ](https://github.com/hmlendea/personal-data-logger/blob/master/.github/workflows/security.yml) | Security scanning | Runs dependency-vulnerability checks and CodeQL analysis on pushes, pull requests, and a weekly schedule |

## 🚢 Deployment

The service is designed to run as a background process on a host with network access to the configured IMAP server and Personal Log Manager API. It maintains application state in `imap-checkpoint.json` to track processed emails and prevent duplicate processing.

### Configuration and Secrets

Sensitive configuration (API keys, HMAC secrets, IMAP passwords) must be supplied through environment-specific configuration and never committed to the repository. Use secure secret management systems for production deployments.

## 🤝 Contributing

You are welcome to submit any suggestion, feedback, or modification to this project.

When doing so, please:
- Maintain cross-platform compatibility
- Submit focused pull requests that conform to the existing code style
- Maintain your branch synchronised with `master`
- Revise the documentation when functionality changes
- Properly test all modifications, including edge cases and error conditions
- Include tests for additional or modified functionality
- Raise a new [issue](https://github.com/hmlendea/personal-data-logger/issues) for problems or suggestions

See the [contributing guidelines](./CONTRIBUTING.md) for details on how to report issues, suggest enhancements, and submit changes.

## 📜 Code of Conduct

See the [Code of Conduct](./CODE_OF_CONDUCT.md) for the standards of conduct expected in all project spaces.

## 🔒 Security

Personal Data Logger handles sensitive configuration including API keys, HMAC secrets, and IMAP credentials.

For information on reporting security vulnerabilities, see the [Security Policy](./SECURITY.md).

## 🛡️ Privacy and Data

Personal Data Logger processes personal email data and configuration credentials. For the detailed description of how the application handles privacy and personal data, see [PRIVACY.md](./PRIVACY.md).

## 💝 Project Engagement

Discovered a problem or have a suggestion? [Open an issue](https://github.com/hmlendea/personal-data-logger/issues)!

If you find this project useful, consider [funding it](https://hmlendea.go.ro/funding) or starring ⭐️ it on GitHub!

[![Donate](https://raw.githubusercontent.com/hmlendea/readme-assets/master/donate_generic.png)](https://hmlendea.go.ro/funding)

## 📄 License

This project is being distributed under the `GNU General Public License v3.0 or later`.
See [LICENSE](./LICENSE) for additional information.