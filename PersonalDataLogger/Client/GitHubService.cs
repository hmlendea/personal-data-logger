using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

using NuciLog.Core;
using NuciWeb.HTTP;

using PersonalDataLogger.Configuration;
using PersonalDataLogger.Logging;

namespace PersonalDataLogger.Client
{
    public sealed class GitHubService(
        GitHubSettings settings,
        HttpClient httpClient,
        ILogger logger) : IGitHubService
    {
        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static string AcceptMediaType => "application/vnd.github+json";
        private static string ApiBaseUrl => "https://api.github.com";
        private static string ApiVersion => "2022-11-28";
        private static int PageSize => 100;
        private static string RepositoriesFailureMessage =>
            "The GitHub repositories request failed.";
        private static string ReleasesFailureMessage =>
            "The GitHub releases request failed.";

        public GitHubService(GitHubSettings settings, ILogger logger)
            : this(settings, HttpClientCreator.Create(), logger)
        {
        }

        public async Task<List<GitHubRepository>> GetRepositories()
        {
            logger.Info(
                MyOperation.GetGitHubRepositories,
                OperationStatus.Started,
                "Retrieving the GitHub repositories.");

            List<GitHubRepository> repositories;

            try
            {
                repositories = await RetrievePages<GitHubRepository>(
                    page => $"{ApiBaseUrl}/user/repos?affiliation=owner&per_page={PageSize}&page={page}");
            }
            catch (Exception exception)
            {
                logger.Error(
                    MyOperation.GetGitHubRepositories,
                    OperationStatus.Failure,
                    RepositoriesFailureMessage,
                    exception);

                throw;
            }

            logger.Info(
                MyOperation.GetGitHubRepositories,
                OperationStatus.Success,
                "Retrieved the GitHub repositories.",
                new LogInfo(MyLogInfoKey.Count, repositories.Count));

            return repositories;
        }

        public async Task<List<GitHubRelease>> GetReleases(
            string ownerLogin,
            string repositoryName)
        {
            IEnumerable<LogInfo> logInfos =
            [
                new(MyLogInfoKey.Repository, repositoryName)
            ];

            logger.Info(
                MyOperation.GetGitHubReleases,
                OperationStatus.Started,
                "Retrieving the GitHub releases.",
                logInfos);

            string owner = Uri.EscapeDataString(ownerLogin);
            string repository = Uri.EscapeDataString(repositoryName);
            List<GitHubRelease> releases;

            try
            {
                releases = await RetrievePages<GitHubRelease>(
                    page => $"{ApiBaseUrl}/repos/{owner}/{repository}/releases?per_page={PageSize}&page={page}");
            }
            catch (Exception exception)
            {
                logger.Error(
                    MyOperation.GetGitHubReleases,
                    OperationStatus.Failure,
                    ReleasesFailureMessage,
                    exception,
                    logInfos);

                throw;
            }

            logger.Info(
                MyOperation.GetGitHubReleases,
                OperationStatus.Success,
                "Retrieved the GitHub releases.",
                logInfos,
                new LogInfo(MyLogInfoKey.Count, releases.Count));

            return releases;
        }

        private async Task<List<TItem>> RetrievePages<TItem>(
            Func<int, string> buildEndpoint)
        {
            List<TItem> items = [];
            int page = 1;

            while (true)
            {
                List<TItem> pageItems = await RetrievePage<TItem>(buildEndpoint(page));

                if (pageItems.Count == 0)
                {
                    return items;
                }

                items.AddRange(pageItems);
                page += 1;
            }
        }

        private async Task<List<TItem>> RetrievePage<TItem>(string endpoint)
        {
            using HttpResponseMessage response = await SendRequest(endpoint);
            response.EnsureSuccessStatusCode();

            string content = await response.Content.ReadAsStringAsync();
            List<TItem> items = JsonSerializer.Deserialize<List<TItem>>(
                content,
                SerializerOptions);

            if (items is null)
            {
                return [];
            }

            return items;
        }

        private async Task<HttpResponseMessage> SendRequest(string endpoint)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, endpoint);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(AcceptMediaType));
            request.Headers.Add("X-GitHub-Api-Version", ApiVersion);

            if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    settings.ApiKey);
            }

            return await httpClient.SendAsync(request);
        }
    }
}
