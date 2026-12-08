using System.Collections.Generic;
using System.Threading.Tasks;

namespace PersonalDataLogger.Client
{
    public interface IGitHubService
    {
        Task<List<GitHubRepository>> GetRepositories();

        Task<List<GitHubRelease>> GetReleases(
            string ownerLogin,
            string repositoryName);
    }
}
