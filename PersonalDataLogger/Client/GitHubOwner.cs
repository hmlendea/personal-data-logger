using System.Text.Json.Serialization;

namespace PersonalDataLogger.Client
{
    public sealed class GitHubOwner
    {
        [JsonPropertyName("login")]
        public string Login { get; set; }
    }
}
