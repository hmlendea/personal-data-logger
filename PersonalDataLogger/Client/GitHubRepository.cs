using System.Text.Json.Serialization;

namespace PersonalDataLogger.Client
{
    public sealed class GitHubRepository
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("owner")]
        public GitHubOwner Owner { get; set; }
    }
}
