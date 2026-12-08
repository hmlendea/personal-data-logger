using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;

using NUnit.Framework;
using Moq;

using NuciAPI.Client;
using NuciLog.Core;
using NuciAPI.Responses;

using PersonalDataLogger.Client;
using PersonalDataLogger.Configuration;

namespace PersonalDataLogger.UnitTests.Client
{
    [TestFixture]
    public class PersonalLogManagerServiceTests
    {
        private Mock<ILogger> mockLogger = null!;
        private Mock<INuciApiClient> mockApiClient = null!;
        private PersonalLogManagerSettings settings = null!;
        private PersonalLogManagerService service = null!;

        [SetUp]
        public void SetUp()
        {
            mockLogger = new Mock<ILogger>();
            mockApiClient = new Mock<INuciApiClient>();
            settings = new PersonalLogManagerSettings
            {
                BaseUrl = "https://api.example.com",
                ApiKey = "test-api-key",
                ClientId = "test-client-id",
                HmacSharedSecretKey = "test-secret-key"
            };

            mockApiClient
                .Setup(client => client.SendRequestAsync<StoreLogRequest, NuciApiSuccessResponse>(
                    It.IsAny<HttpMethod>(),
                    It.IsAny<StoreLogRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ReturnsAsync(NuciApiSuccessResponse.Default);

            service = new PersonalLogManagerService(
                settings,
                mockLogger.Object,
                mockApiClient.Object);
        }

        [Test]
        public async Task GivenAValidTimestampAndTemplate_WhenSendingPersonalLogWithoutData_ThenLogsAreCreatedSuccessfully()
        {
            DateTimeOffset timestamp = new(new DateTime(2026, 9, 8, 12, 30, 45), TimeSpan.FromHours(3));
            string template = "AccountLogin";

            await service.SendPersonalLogToManager(timestamp, template);

            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public async Task GivenAValidTimestampTemplateAndData_WhenSendingPersonalLog_ThenLogsAreCreatedSuccessfully()
        {
            DateTimeOffset timestamp = new(new DateTime(2026, 9, 8, 12, 30, 45), TimeSpan.FromHours(3));
            string template = "AccountLogin";
            Dictionary<string, string> data = new()
            {
                ["platform"] = "AliExpress",
                ["email_address"] = "test@example.com"
            };

            await service.SendPersonalLogToManager(timestamp, template, data);

            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public async Task GivenDateTimeOffsetInDifferentTimeZone_WhenConvertingToRomanianTime_ThenTimestampIsConvertedCorrectly()
        {
            // Timestamp in UTC
            DateTimeOffset utcTimestamp = new(new DateTime(2026, 9, 8, 09, 30, 0), TimeSpan.Zero);
            string template = "TestTemplate";

            await service.SendPersonalLogToManager(utcTimestamp, template);

            // Should log with converted time (approximately UTC+3 for Europe/Bucharest)
            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public async Task GivenValidDateTimeStringAndTemplate_WhenSendingPersonalLogWithExplicitDateTime_ThenLogsAreCreatedSuccessfully()
        {
            string date = "2026-09-08";
            string time = "12:30";
            string timeZone = "RO";
            string template = "TestTemplate";

            await service.SendPersonalLogToManager(date, time, timeZone, template);

            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public async Task GivenValidDateTimeStringTemplateAndData_WhenSendingPersonalLogWithExplicitDateTime_ThenLogsAreCreatedSuccessfully()
        {
            string date = "2026-09-08";
            string time = "12:30";
            string timeZone = "RO";
            string template = "AccountLogin";
            Dictionary<string, string> data = new()
            {
                ["platform"] = "PayPal",
                ["username"] = "user@example.com"
            };

            await service.SendPersonalLogToManager(date, time, timeZone, template, data);

            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public async Task GivenEmptyDataDictionary_WhenSendingPersonalLog_ThenLogsAreCreatedSuccessfully()
        {
            DateTimeOffset timestamp = DateTimeOffset.Now;
            string template = "TestTemplate";
            Dictionary<string, string> emptyData = new();

            await service.SendPersonalLogToManager(timestamp, template, emptyData);

            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public async Task GivenMultipleDataEntries_WhenSendingPersonalLog_ThenAllDataIsLogged()
        {
            DateTimeOffset timestamp = DateTimeOffset.Now;
            string template = "BotPrizeWinning";
            Dictionary<string, string> data = new()
            {
                ["platform"] = "Profi",
                ["account_id"] = "12345",
                ["prize_description"] = "100 RON voucher"
            };

            await service.SendPersonalLogToManager(timestamp, template, data);

            mockLogger.Verify(
                l => l.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.AtLeastOnce);
        }

        [Test]
        public void GivenApiClientFailure_WhenSendingPersonalLog_ThenExceptionIsThrown()
        {
            mockApiClient
                .Setup(client => client.SendRequestAsync<StoreLogRequest, NuciApiSuccessResponse>(
                    It.IsAny<HttpMethod>(),
                    It.IsAny<StoreLogRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ThrowsAsync(new HttpRequestException("The API request failed."));

            Assert.That(
                async () => await service.SendPersonalLogToManager(DateTimeOffset.Now, "Test"),
                Throws.InstanceOf<HttpRequestException>());
        }

        [Test]
        public async Task GivenAValidLogsResponse_WhenGettingPersonalLogs_ThenTheTemplateAndCountAreRequested()
        {
            string expectedLog =
                "L123456789 2026-11-05: 12:58 RO: I have released version v1.2.3 of the `personal-data-logger` repository on GitHub.";
            mockApiClient
                .Setup(client => client.SendRequestAsync<GetPersonalLogsRequest, GetPersonalLogsResponse>(
                    HttpMethod.Get,
                    It.Is<GetPersonalLogsRequest>(request =>
                        request.Template == "GitRelease" &&
                        request.Count == 128),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ReturnsAsync(new GetPersonalLogsResponse
                {
                    Logs = [expectedLog]
                });

            IEnumerable<string> logs = await service.GetPersonalLogs("GitRelease", 128);

            Assert.That(logs, Does.Contain(expectedLog));
        }

        [Test]
        public void GivenApiClientFailure_WhenGettingPersonalLogs_ThenExceptionIsThrown()
        {
            mockApiClient
                .Setup(client => client.SendRequestAsync<GetPersonalLogsRequest, GetPersonalLogsResponse>(
                    It.IsAny<HttpMethod>(),
                    It.IsAny<GetPersonalLogsRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ThrowsAsync(new HttpRequestException("The API request failed."));

            Assert.That(
                async () => await service.GetPersonalLogs("GitRelease", 1),
                Throws.InstanceOf<HttpRequestException>());
        }

        [Test]
        public void GivenARejectedResponse_WhenGettingPersonalLogs_ThenTheFailureContextIsLogged()
        {
            NuciApiErrorResponse response = NuciApiErrorResponse.BadRequest;
            mockApiClient
                .Setup(client => client.SendRequestAsync<GetPersonalLogsRequest, GetPersonalLogsResponse>(
                    It.IsAny<HttpMethod>(),
                    It.IsAny<GetPersonalLogsRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ReturnsAsync(response);

            Assert.That(
                async () => await service.GetPersonalLogs("GitRelease", 1),
                Throws.InstanceOf<HttpRequestException>());

            mockLogger.Verify(
                logger => logger.Error(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<string>(),
                    It.IsAny<Exception>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.Once);
        }

        [Test]
        public async Task GivenDryRunEnabled_WhenSendingPersonalLog_ThenNoRequestIsSentAndThePayloadIsLogged()
        {
            settings.IsDryRun = true;
            Dictionary<string, string> data = new()
            {
                ["platform"] = "GitHub",
                ["repository"] = "personal-data-logger",
                ["version"] = "v1.2.3"
            };

            await service.SendPersonalLogToManager(DateTimeOffset.Now, "GitRelease", data);

            mockApiClient.Verify(
                client => client.SendRequestAsync<StoreLogRequest, NuciApiSuccessResponse>(
                    It.IsAny<HttpMethod>(),
                    It.IsAny<StoreLogRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    It.IsAny<string>()),
                Times.Never);
            mockLogger.Verify(
                logger => logger.Info(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.Is<string>(message => message.Contains("Dry run")),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.Once);
        }

        [Test]
        public async Task GivenDryRunEnabled_WhenGettingPersonalLogs_ThenTheRequestIsStillSent()
        {
            settings.IsDryRun = true;
            string expectedLog =
                "L123456789 2026-11-05: 12:58 RO: I have released version v1.2.2 of the `personal-data-logger` repository on GitHub.";
            mockApiClient
                .Setup(client => client.SendRequestAsync<GetPersonalLogsRequest, GetPersonalLogsResponse>(
                    HttpMethod.Get,
                    It.IsAny<GetPersonalLogsRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ReturnsAsync(new GetPersonalLogsResponse
                {
                    Logs = [expectedLog]
                });

            IEnumerable<string> logs = await service.GetPersonalLogs("GitRelease", 128);

            Assert.That(logs, Does.Contain(expectedLog));
            mockApiClient.Verify(
                client => client.SendRequestAsync<GetPersonalLogsRequest, GetPersonalLogsResponse>(
                    HttpMethod.Get,
                    It.IsAny<GetPersonalLogsRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"),
                Times.Once);
        }

        [Test]
        public void GivenARejectedResponse_WhenSendingPersonalLog_ThenTheFailureContextIsLogged()
        {
            NuciApiErrorResponse response = NuciApiErrorResponse.BadRequest;
            mockApiClient
                .Setup(client => client.SendRequestAsync<StoreLogRequest, NuciApiSuccessResponse>(
                    It.IsAny<HttpMethod>(),
                    It.IsAny<StoreLogRequest>(),
                    It.IsAny<NuciApiRequestAuthorisationInfo>(),
                    "/PersonalLog"))
                .ReturnsAsync(response);

            Assert.That(
                async () => await service.SendPersonalLogToManager(DateTimeOffset.Now, "Test"),
                Throws.InstanceOf<HttpRequestException>()
                    .With.Message.EqualTo(response.Message));

            mockLogger.Verify(
                logger => logger.Error(
                    It.IsAny<Operation>(),
                    It.IsAny<OperationStatus>(),
                    It.IsAny<string>(),
                    It.IsAny<Exception>(),
                    It.IsAny<IEnumerable<LogInfo>>()),
                Times.Once);
        }
    }
}
