using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;
using Moq;

using NuciLog.Core;

using PersonalDataLogger.Client;
using PersonalDataLogger.Configuration;

namespace PersonalDataLogger.UnitTests.Client
{
    [TestFixture]
    public class GitHubServiceTests
    {
        private Mock<ILogger> mockLogger = null!;
        private GitHubSettings settings = null!;
        private RecordingHttpMessageHandler handler = null!;
        private GitHubService service = null!;

        [SetUp]
        public void SetUp()
        {
            mockLogger = new Mock<ILogger>();
            settings = new GitHubSettings
            {
                ApiKey = "test-api-key",
                ScheduledHours = "07:00"
            };
            handler = new RecordingHttpMessageHandler();
            service = new GitHubService(
                settings,
                new HttpClient(handler),
                mockLogger.Object);
        }

        [Test]
        public async Task GivenRepositoriesAcrossPages_WhenGettingRepositories_ThenTheyAreRetrievedAndMapped()
        {
            handler.AddResponse(
                "affiliation=owner&per_page=100&page=1",
                "[{\"name\":\"personal-data-logger\",\"owner\":{\"login\":\"Angetenar\"}}]");
            handler.AddResponse(
                "affiliation=owner&per_page=100&page=2",
                "[{\"name\":\"nucilandia\",\"owner\":{\"login\":\"Angetenar\"}}]");
            handler.AddResponse(
                "affiliation=owner&per_page=100&page=3",
                "[]");

            List<GitHubRepository> repositories = await service.GetRepositories();

            Assert.That(repositories, Has.Count.EqualTo(2));
            Assert.That(repositories[0].Name, Is.EqualTo("personal-data-logger"));
            Assert.That(repositories[0].Owner.Login, Is.EqualTo("Angetenar"));
            Assert.That(repositories[1].Name, Is.EqualTo("nucilandia"));
        }

        [Test]
        public async Task GivenReleasesAcrossPages_WhenGettingReleases_ThenTheyAreRetrievedAndMapped()
        {
            handler.AddResponse(
                "/repos/Angetenar/nucilandia/releases?per_page=100&page=1",
                "[{\"tag_name\":\"v1.2.3\",\"name\":\"v1.2.3\",\"draft\":false,\"published_at\":\"2026-11-05T12:58:00Z\"}]");
            handler.AddResponse(
                "/repos/Angetenar/nucilandia/releases?per_page=100&page=2",
                "[]");

            List<GitHubRelease> releases = await service.GetReleases("Angetenar", "nucilandia");

            Assert.That(releases, Has.Count.EqualTo(1));
            Assert.That(releases[0].TagName, Is.EqualTo("v1.2.3"));
            Assert.That(releases[0].IsDraft, Is.False);
            Assert.That(
                releases[0].PublishedAt,
                Is.EqualTo(new DateTimeOffset(2026, 11, 5, 12, 58, 0, TimeSpan.Zero)));
        }

        [Test]
        public async Task GivenAConfiguredApiKey_WhenSendingRequest_ThenTheAuthorizationHeaderIsAttached()
        {
            handler.AddResponse("releases", "[]");

            await service.GetReleases("Angetenar", "nucilandia");

            HttpRequestMessage request = handler.Requests[0];
            Assert.That(
                request.Headers.Authorization!.Scheme,
                Is.EqualTo("Bearer"));
            Assert.That(
                request.Headers.Authorization.Parameter,
                Is.EqualTo("test-api-key"));
        }

        [Test]
        public void GivenARejectedRequest_WhenGettingRepositories_ThenAnExceptionIsThrown()
        {
            handler.AddStatus("repos", HttpStatusCode.Unauthorized);

            Assert.That(
                async () => await service.GetRepositories(),
                Throws.InstanceOf<HttpRequestException>());
        }

        private sealed class RecordingHttpMessageHandler : HttpMessageHandler
        {
            private readonly List<(string UrlFragment, HttpStatusCode StatusCode, string Body)> responses = [];

            public List<HttpRequestMessage> Requests { get; } = [];

            public void AddResponse(string urlFragment, string body)
                => responses.Add((urlFragment, HttpStatusCode.OK, body));

            public void AddStatus(string urlFragment, HttpStatusCode statusCode)
                => responses.Add((urlFragment, statusCode, string.Empty));

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                Requests.Add(request);

                string url = request.RequestUri!.ToString();
                (string UrlFragment, HttpStatusCode StatusCode, string Body) match =
                    responses.Find(response => url.Contains(response.UrlFragment, StringComparison.Ordinal));

                HttpResponseMessage response = new(match.StatusCode)
                {
                    Content = new StringContent(match.Body, Encoding.UTF8, "application/json")
                };

                return Task.FromResult(response);
            }
        }
    }
}
