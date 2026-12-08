using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

using NUnit.Framework;
using Moq;

using NuciLog.Core;

using PersonalDataLogger.Client;
using PersonalDataLogger.Configuration;
using PersonalDataLogger.Service;

namespace PersonalDataLogger.UnitTests.Service
{
    [TestFixture]
    public class GitHubReleasesTimedLogTests
    {
        private static readonly DateTimeOffset NovemberReleaseTimestamp =
            new(2026, 11, 5, 12, 58, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset DecemberReleaseTimestamp =
            new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

        private Mock<IGitHubService> mockGitHubService = null!;
        private Mock<IPersonalLogManagerService> mockPersonalLogManagerService = null!;
        private Mock<ILogger> mockLogger = null!;
        private GitHubSettings settings = null!;
        private GitHubReleasesTimedLog timedLog = null!;

        [SetUp]
        public void SetUp()
        {
            mockGitHubService = new Mock<IGitHubService>();
            mockPersonalLogManagerService = new Mock<IPersonalLogManagerService>();
            mockLogger = new Mock<ILogger>();
            settings = new GitHubSettings
            {
                ApiKey = "test-api-key",
                ScheduledHours = "07:00"
            };

            mockPersonalLogManagerService
                .Setup(service => service.GetPersonalLogs(It.IsAny<string>(), It.IsAny<int>()))
                .ReturnsAsync([]);
            mockPersonalLogManagerService
                .Setup(service => service.SendPersonalLogToManager(
                    It.IsAny<DateTimeOffset>(),
                    It.IsAny<string>(),
                    It.IsAny<Dictionary<string, string>>()))
                .Returns(Task.CompletedTask);

            timedLog = new GitHubReleasesTimedLog(
                mockGitHubService.Object,
                mockPersonalLogManagerService.Object,
                settings,
                mockLogger.Object);
        }

        [Test]
        public void GivenAValidConfiguredTime_WhenGettingNextExecution_ThenItUsesTheConfiguredSchedule()
        {
            DateTime currentTime = new(2026, 9, 8, 6, 0, 0);
            DateTimeOffset current = new(currentTime, TimeZoneInfo.Local.GetUtcOffset(currentTime));

            DateTimeOffset nextExecution = timedLog.GetNextExecution(current);

            Assert.That(nextExecution.LocalDateTime, Is.EqualTo(new DateTime(2026, 9, 8, 7, 0, 0)));
        }

        [TestCase("")]
        [TestCase("24:00")]
        public void GivenAnInvalidScheduledHoursConfiguration_WhenGettingNextExecution_ThenThrowsFormatException(
            string scheduledHours)
        {
            settings.ScheduledHours = scheduledHours;
            DateTime currentTime = new(2026, 9, 8, 6, 0, 0);
            DateTimeOffset current = new(currentTime, TimeZoneInfo.Local.GetUtcOffset(currentTime));

            Assert.That(
                () => timedLog.GetNextExecution(current),
                Throws.TypeOf<FormatException>());
        }

        [Test]
        public async Task GivenAReleaseThatWasNotLogged_WhenExecuting_ThenItIsLoggedWithTheGitReleaseTemplate()
        {
            SetupRepository("personal-data-logger", BuildRelease("v1.2.3", NovemberReleaseTimestamp));

            await timedLog.Execute();

            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    NovemberReleaseTimestamp,
                    "GitRelease",
                    It.Is<Dictionary<string, string>>(data =>
                        data["platform"] == "GitHub" &&
                        data["discriminator"] == "Angetenar" &&
                        data["repository"] == "personal-data-logger" &&
                        data["version"] == "v1.2.3")),
                Times.Once);
        }

        [Test]
        public async Task GivenAMixedOrderOfLoggedAndNewReleases_WhenExecuting_ThenItStopsAtTheFirstLoggedRelease()
        {
            mockPersonalLogManagerService
                .Setup(service => service.GetPersonalLogs("GitRelease", It.IsAny<int>()))
                .ReturnsAsync(
                [
                    "L123456789 2026-11-05: 12:58 RO: I have released version v1.2.2 of the `personal-data-logger` repository on GitHub."
                ]);
            SetupRepository(
                "personal-data-logger",
                BuildRelease("v1.2.3", DecemberReleaseTimestamp),
                BuildRelease("v1.2.2", NovemberReleaseTimestamp),
                BuildRelease("v1.2.1", NovemberReleaseTimestamp));

            await timedLog.Execute();

            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    It.IsAny<DateTimeOffset>(),
                    "GitRelease",
                    It.Is<Dictionary<string, string>>(data => data["version"] == "v1.2.3")),
                Times.Once);
            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    It.IsAny<DateTimeOffset>(),
                    "GitRelease",
                    It.Is<Dictionary<string, string>>(data => data["version"] != "v1.2.3")),
                Times.Never);
        }

        [Test]
        public async Task GivenANewReleaseInAnotherRepository_WhenExecuting_ThenLoggingContinuesForThatRepository()
        {
            mockPersonalLogManagerService
                .Setup(service => service.GetPersonalLogs("GitRelease", It.IsAny<int>()))
                .ReturnsAsync(
                [
                    "L123456789 2026-11-05: 12:58 RO: I have released version v1.2.2 of the `personal-data-logger` repository on GitHub."
                ]);

            GitHubRepository personalDataLogger = BuildRepository("personal-data-logger");
            GitHubRepository nucilandia = BuildRepository("nucilandia");
            mockGitHubService
                .Setup(service => service.GetRepositories())
                .ReturnsAsync([personalDataLogger, nucilandia]);
            mockGitHubService
                .Setup(service => service.GetReleases("Angetenar", "personal-data-logger"))
                .ReturnsAsync([BuildRelease("v1.2.2", NovemberReleaseTimestamp)]);
            mockGitHubService
                .Setup(service => service.GetReleases("Angetenar", "nucilandia"))
                .ReturnsAsync([BuildRelease("v3.14", DecemberReleaseTimestamp)]);

            await timedLog.Execute();

            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    It.IsAny<DateTimeOffset>(),
                    "GitRelease",
                    It.Is<Dictionary<string, string>>(data =>
                        data["repository"] == "personal-data-logger")),
                Times.Never);
            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    DecemberReleaseTimestamp,
                    "GitRelease",
                    It.Is<Dictionary<string, string>>(data =>
                        data["repository"] == "nucilandia" &&
                        data["version"] == "v3.14")),
                Times.Once);
        }

        [Test]
        public async Task GivenDraftAndUnpublishedReleases_WhenExecuting_ThenTheyAreIgnored()
        {
            GitHubRelease draft = BuildRelease("v9.9.9", DecemberReleaseTimestamp);
            draft.IsDraft = true;
            GitHubRelease unpublished = BuildRelease("v8.8.8", DecemberReleaseTimestamp);
            unpublished.PublishedAt = null;

            SetupRepository("personal-data-logger", draft, unpublished);

            await timedLog.Execute();

            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    It.IsAny<DateTimeOffset>(),
                    It.IsAny<string>(),
                    It.IsAny<Dictionary<string, string>>()),
                Times.Never);
        }

        [Test]
        public async Task GivenARepositoryWithoutOwnerInformation_WhenExecuting_ThenItIsSkipped()
        {
            mockGitHubService
                .Setup(service => service.GetRepositories())
                .ReturnsAsync([new GitHubRepository { Name = "personal-data-logger" }]);

            await timedLog.Execute();

            mockGitHubService.Verify(
                service => service.GetReleases(It.IsAny<string>(), It.IsAny<string>()),
                Times.Never);
        }

        [Test]
        public async Task GivenARepositoryWhoseReleasesCannotBeRetrieved_WhenExecuting_ThenTheOtherRepositoriesAreStillProcessed()
        {
            mockGitHubService
                .Setup(service => service.GetRepositories())
                .ReturnsAsync([BuildRepository("personal-data-logger"), BuildRepository("nucilandia")]);
            mockGitHubService
                .Setup(service => service.GetReleases("Angetenar", "personal-data-logger"))
                .ThrowsAsync(new HttpRequestException("The releases endpoint failed."));
            mockGitHubService
                .Setup(service => service.GetReleases("Angetenar", "nucilandia"))
                .ReturnsAsync([BuildRelease("v3.14", DecemberReleaseTimestamp)]);

            await timedLog.Execute();

            mockPersonalLogManagerService.Verify(
                service => service.SendPersonalLogToManager(
                    DecemberReleaseTimestamp,
                    "GitRelease",
                    It.Is<Dictionary<string, string>>(data => data["repository"] == "nucilandia")),
                Times.Once);
        }

        private void SetupRepository(
            string repositoryName,
            params GitHubRelease[] releases)
        {
            mockGitHubService
                .Setup(service => service.GetRepositories())
                .ReturnsAsync([BuildRepository(repositoryName)]);
            mockGitHubService
                .Setup(service => service.GetReleases("Angetenar", repositoryName))
                .ReturnsAsync([.. releases]);
        }

        private static GitHubRepository BuildRepository(string repositoryName)
            => new()
            {
                Name = repositoryName,
                Owner = new GitHubOwner { Login = "Angetenar" }
            };

        private static GitHubRelease BuildRelease(string tagName, DateTimeOffset publishedAt)
            => new()
            {
                TagName = tagName,
                Name = tagName,
                IsDraft = false,
                PublishedAt = publishedAt
            };
    }
}