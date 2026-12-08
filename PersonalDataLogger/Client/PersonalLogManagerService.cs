using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

using NuciAPI.Client;
using NuciAPI.Responses;

using NuciLog.Core;

using PersonalDataLogger.Configuration;
using PersonalDataLogger.Logging;

namespace PersonalDataLogger.Client
{
    public class PersonalLogManagerService(
        PersonalLogManagerSettings settings,
        ILogger logger,
        INuciApiClient apiClient) : IPersonalLogManagerService
    {
        private static string DryRunMessage =>
            "Dry run enabled. The request to the Personal Log Manager was not sent.";
        private static string InvalidLogsResponseMessage =>
            "The Personal Log Manager returned an invalid logs response.";
        private static string PersonalLogRejectionMessage =>
            "The Personal Log Manager rejected the personal log.";
        private static string PersonalLogsQueryRejectionMessage =>
            "The Personal Log Manager rejected the personal logs query.";
        private static string RomaniaTimeZoneId => "Europe/Bucharest";
        private static string WindowsRomaniaTimeZoneId => "GTB Standard Time";

        public PersonalLogManagerService(
            PersonalLogManagerSettings settings,
            ILogger logger)
            : this(settings, logger, new NuciApiClient(settings.BaseUrl))
        {
        }

        public Task SendPersonalLogToManager(
            DateTimeOffset timestamp,
            string template)
            => SendPersonalLogToManager(timestamp, template, []);

        public Task SendPersonalLogToManager(
            DateTimeOffset timestamp,
            string template,
            Dictionary<string, string> data)
        {
            DateTimeOffset romaniaDateTime = ConvertToRomanianTime(timestamp);

            return SendPersonalLogToManager(
                romaniaDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                romaniaDateTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                "RO",
                template,
                data);
        }

        public async Task<IEnumerable<string>> GetPersonalLogs(
            string template,
            int count)
        {
            IEnumerable<LogInfo> logInfos =
            [
                new(MyLogInfoKey.Template, template),
                new(MyLogInfoKey.Count, count)
            ];

            logger.Info(
                MyOperation.GetPersonalLogs,
                OperationStatus.Started,
                logInfos);

            NuciApiRequestAuthorisationInfo authorisationInfo = new()
            {
                BearerToken = settings.ApiKey,
                ClientId = settings.ClientId,
                HmacSharedSecretKey = settings.HmacSharedSecretKey
            };

            NuciApiResponse response;

            try
            {
                response =
                    await apiClient.SendRequestAsync<GetPersonalLogsRequest, GetPersonalLogsResponse>(
                        HttpMethod.Get,
                        new GetPersonalLogsRequest
                        {
                            Template = template,
                            Count = count
                        },
                        authorisationInfo,
                        "/PersonalLog");

                if (response is not null)
                {
                    logInfos = logInfos.Append(new(MyLogInfoKey.ResponseCode, response.Code));
                }
            }
            catch (Exception exception)
            {
                string errorMessage = "Error while retrieving the personal logs from the Personal Log Manager.";

                logger.Error(
                    MyOperation.GetPersonalLogs,
                    OperationStatus.Failure,
                    errorMessage,
                    exception,
                    logInfos);

                throw new HttpRequestException(errorMessage, exception);
            }

            if (response is null || !response.IsSuccessful)
            {
                HttpRequestException exception = new(PersonalLogsQueryRejectionMessage);

                logger.Error(
                    MyOperation.GetPersonalLogs,
                    OperationStatus.Failure,
                    PersonalLogsQueryRejectionMessage,
                    exception,
                    logInfos);

                throw exception;
            }

            if (response is not GetPersonalLogsResponse logsResponse)
            {
                throw new HttpRequestException(InvalidLogsResponseMessage);
            }

            logger.Info(
                MyOperation.GetPersonalLogs,
                OperationStatus.Success,
                logInfos);

            return logsResponse.Logs;
        }

        public async Task SendPersonalLogToManager(
            string date,
            string time,
            string timeZone,
            string template)
            => await SendPersonalLogToManager(date, time, timeZone, template, []);

        public async Task SendPersonalLogToManager(
            string date,
            string time,
            string timeZone,
            string template,
            Dictionary<string, string> data)
        {
            IEnumerable<LogInfo> logInfos =
            [
                new(MyLogInfoKey.Date, date),
                new(MyLogInfoKey.Time, time),
                new(MyLogInfoKey.TimeZone, timeZone),
                new(MyLogInfoKey.Template, template),
                new(MyLogInfoKey.Data, data)
            ];

            logger.Info(
                MyOperation.StoreLog,
                OperationStatus.Started,
                logInfos);

            if (settings.IsDryRun)
            {
                logger.Info(
                    MyOperation.StoreLog,
                    OperationStatus.Success,
                    DryRunMessage,
                    logInfos);

                return;
            }

            NuciApiRequestAuthorisationInfo authorisationInfo = new()
            {
                BearerToken = settings.ApiKey,
                ClientId = settings.ClientId,
                HmacSharedSecretKey = settings.HmacSharedSecretKey
            };

            NuciApiResponse response;

            try
            {
                response =
                    await apiClient.SendRequestAsync<StoreLogRequest, NuciApiSuccessResponse>(
                        HttpMethod.Post,
                        new StoreLogRequest
                        {
                            Date = date,
                            Time = time,
                            TimeZone = timeZone,
                            Template = template,
                            Data = data
                        },
                        authorisationInfo,
                        "/PersonalLog");

                logInfos = logInfos
                    .Append(new(MyLogInfoKey.ResponseCode, response.Code));
            }
            catch (Exception exception)
            {
                string errorMessage = "Error while sending the personal log to the Personal Log Manager.";

                logger.Error(
                    MyOperation.StoreLog,
                    OperationStatus.Failure,
                    errorMessage,
                    exception,
                    logInfos);

                throw new HttpRequestException(errorMessage, exception);
            }

            if (!response.IsSuccessful)
            {
                HttpRequestException exception = new(response.Message);

                logger.Error(
                    MyOperation.StoreLog,
                    OperationStatus.Failure,
                    PersonalLogRejectionMessage,
                    exception,
                    logInfos);

                throw exception;
            }

            logger.Info(
                MyOperation.StoreLog,
                OperationStatus.Success,
                logInfos);
        }

        private static DateTimeOffset ConvertToRomanianTime(DateTimeOffset dateTime)
        {
            TimeZoneInfo romanianDateTime;

            try
            {
                romanianDateTime = TimeZoneInfo.FindSystemTimeZoneById(RomaniaTimeZoneId);
            }
            catch (TimeZoneNotFoundException)
            {
                romanianDateTime = TimeZoneInfo.FindSystemTimeZoneById(WindowsRomaniaTimeZoneId);
            }

            return TimeZoneInfo.ConvertTime(dateTime, romanianDateTime);
        }
    }
}
