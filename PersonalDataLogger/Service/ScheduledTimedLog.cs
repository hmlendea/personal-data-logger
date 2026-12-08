using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace PersonalDataLogger.Service
{
    public abstract class ScheduledTimedLog : ITimedLog
    {
        protected abstract string ScheduledHoursConfiguration { get; }

        public DateTimeOffset GetNextExecution(DateTimeOffset currentTime)
        {
            DateTime localCurrentTime = currentTime.LocalDateTime;
            List<TimeSpan> scheduledHours = GetScheduledHours();
            DateTime nextExecution = localCurrentTime.Date.Add(scheduledHours[0]);

            foreach (TimeSpan scheduledHour in scheduledHours)
            {
                DateTime candidate = localCurrentTime.Date.Add(scheduledHour);

                if (candidate > localCurrentTime)
                {
                    nextExecution = candidate;
                    break;
                }
            }

            if (nextExecution <= localCurrentTime)
            {
                nextExecution = nextExecution.AddDays(1);
            }

            TimeSpan localOffset = TimeZoneInfo.Local.GetUtcOffset(nextExecution);

            return new DateTimeOffset(nextExecution, localOffset);
        }

        public abstract Task Execute();

        private List<TimeSpan> GetScheduledHours()
        {
            if (string.IsNullOrWhiteSpace(ScheduledHoursConfiguration))
            {
                throw new FormatException(
                    "The scheduled hours configuration is empty. Use one or more times in the HH:mm format.");
            }

            string[] configuredTimes = ScheduledHoursConfiguration.Split(',', StringSplitOptions.TrimEntries);
            List<TimeSpan> scheduledHours = [];

            foreach (string configuredTime in configuredTimes)
            {
                if (!TimeSpan.TryParseExact(
                    configuredTime,
                    ["h\\:mm", "hh\\:mm"],
                    CultureInfo.InvariantCulture,
                    out TimeSpan scheduledTime) ||
                    scheduledTime < TimeSpan.Zero ||
                    scheduledTime >= TimeSpan.FromDays(1))
                {
                    throw new FormatException(
                        $"The scheduled time '{configuredTime}' is invalid. Use the HH:mm format.");
                }

                scheduledHours.Add(scheduledTime);
            }

            scheduledHours.Sort();

            return scheduledHours;
        }
    }
}
