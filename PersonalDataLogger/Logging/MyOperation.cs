using NuciLog.Core;

namespace PersonalDataLogger.Logging
{
    public sealed class MyOperation : Operation
    {
        MyOperation(string name)
            : base(name)
        {

        }

        public static Operation CalculateProfiAccountsBalance => new MyOperation(nameof(CalculateProfiAccountsBalance));
        public static Operation EmailLogIn => new MyOperation(nameof(EmailLogIn));
        public static Operation EmailLogOut => new MyOperation(nameof(EmailLogOut));
        public static Operation ExecuteTimedLog => new MyOperation(nameof(ExecuteTimedLog));
        public static Operation GetGitHubRepositories => new MyOperation(nameof(GetGitHubRepositories));
        public static Operation GetGitHubReleases => new MyOperation(nameof(GetGitHubReleases));
        public static Operation GetPersonalLogs => new MyOperation(nameof(GetPersonalLogs));
        public static Operation GetProfiAccounts => new MyOperation(nameof(GetProfiAccounts));
        public static Operation ProcessEmail => new MyOperation(nameof(ProcessEmail));
        public static Operation StoreLog => new MyOperation(nameof(StoreLog));
        public static Operation WatchEmails => new MyOperation(nameof(WatchEmails));
    }
}