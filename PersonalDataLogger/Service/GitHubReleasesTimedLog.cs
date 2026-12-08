using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using NuciLog.Core;

using PersonalDataLogger.Client;
using PersonalDataLogger.Configuration;
using PersonalDataLogger.Logging;

namespace PersonalDataLogger.Service
{
    public sealed class GitHubReleasesTimedLog(
        IGitHubService gitHubService,
        IPersonalLogManagerService personalLogManagerService,
        GitHubSettings settings,
        ILogger logger)
        : ScheduledTimedLog
    {
        private static string DiscriminatorKey => "discriminator";
        private static int LoggedReleasesQueryCount => 100000;
        private static string PlatformKey => "platform";
        private static string PlatformName => "GitHub";
        private static string RepositoryGroupName => "repository";
        private static string RepositoryKey => "repository";
        private static string TemplateName => "GitRelease";
        private static string VersionGroupName => "version";
        private static string VersionKey => "version";

        private static readonly Regex GitReleaseLogPattern = new(
            @"I have released version (?<version>.+?) of the `(?<repository>[^`]+)` repository on",
            RegexOptions.Compiled);

        protected override string ScheduledHoursConfiguration => settings.ScheduledHours;

        public override async Task Execute()
        {
            logger.Info(
                MyOperation.ExecuteTimedLog,
                OperationStatus.Started,
                "Logging the new GitHub releases.",
                new LogInfo(MyLogInfoKey.Template, TemplateName));

            IEnumerable<GitHubRepository> repositories = await gitHubService.GetRepositories();
            Dictionary<string, HashSet<string>> loggedReleases = await GetLoggedReleases();

            foreach (GitHubRepository repository in repositories)
            {
                if (repository.Owner is null)
                {
                    continue;
                }

                await LogRepositoryReleases(repository, loggedReleases);
            }

            logger.Info(
                MyOperation.ExecuteTimedLog,
                OperationStatus.Success,
                "Logged the new GitHub releases.",
                new LogInfo(MyLogInfoKey.Template, TemplateName));
        }

        private async Task LogRepositoryReleases(
            GitHubRepository repository,
            Dictionary<string, HashSet<string>> loggedReleases)
        {
            string ownerLogin = repository.Owner.Login;
            HashSet<string> loggedVersions = GetLoggedVersions(loggedReleases, repository.Name);
            List<GitHubRelease> releases;

            try
            {
                releases = await gitHubService.GetReleases(ownerLogin, repository.Name);
            }
            catch (Exception exception)
            {
                logger.Error(
                    MyOperation.ExecuteTimedLog,
                    OperationStatus.Failure,
                    "Failed to retrieve the releases of the repository. The repository is skipped.",
                    exception,
                    new LogInfo(MyLogInfoKey.Repository, repository.Name));

                return;
            }

            int newReleaseCount = 0;

            foreach (GitHubRelease release in releases)
            {
                if (release.IsDraft || release.PublishedAt is null)
                {
                    continue;
                }

                string version = release.TagName;

                if (loggedVersions.Contains(version))
                {
                    break;
                }

                await LogRelease(repository.Name, ownerLogin, version, release.PublishedAt.Value);
                newReleaseCount += 1;
            }

            logger.Info(
                MyOperation.ExecuteTimedLog,
                OperationStatus.InProgress,
                "Logged the new releases of the repository.",
                new LogInfo(MyLogInfoKey.Repository, repository.Name),
                new LogInfo(MyLogInfoKey.Count, newReleaseCount));
        }

        private async Task LogRelease(
            string repository,
            string ownerLogin,
            string version,
            DateTimeOffset publishedAt)
        {
            Dictionary<string, string> data = new()
            {
                [PlatformKey] = PlatformName,
                [DiscriminatorKey] = ownerLogin,
                [RepositoryKey] = repository,
                [VersionKey] = version
            };

            await personalLogManagerService.SendPersonalLogToManager(
                publishedAt,
                TemplateName,
                data);
        }

        private async Task<Dictionary<string, HashSet<string>>> GetLoggedReleases()
        {
            IEnumerable<string> logs = await personalLogManagerService.GetPersonalLogs(
                TemplateName,
                LoggedReleasesQueryCount);
            Dictionary<string, HashSet<string>> loggedReleases = [];

            foreach (string log in logs)
            {
                Match match = GitReleaseLogPattern.Match(log);

                if (!match.Success)
                {
                    continue;
                }

                string repository = match.Groups[RepositoryGroupName].Value;
                string version = match.Groups[VersionGroupName].Value;

                if (!loggedReleases.TryGetValue(repository, out HashSet<string> versions))
                {
                    versions = [];
                    loggedReleases[repository] = versions;
                }

                versions.Add(version);
            }

            return loggedReleases;
        }

        private static HashSet<string> GetLoggedVersions(
            Dictionary<string, HashSet<string>> loggedReleases,
            string repositoryName)
        {
            if (!loggedReleases.TryGetValue(repositoryName, out HashSet<string> versions))
            {
                return [];
            }

            return versions;
        }
    }
}
