using System;

namespace PersonalDataLogger.Configuration
{
    public sealed class GitHubSettings
    {
        public string ApiKey { get; set; }

        public string ScheduledHours { get; set; } = "07:00";

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(ApiKey) &&
            !ApiKey.StartsWith("[[", StringComparison.Ordinal) &&
            !ApiKey.EndsWith("]]", StringComparison.Ordinal);
    }
}
