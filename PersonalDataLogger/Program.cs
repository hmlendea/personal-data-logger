using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NuciAPI.Client;
using NuciLog;
using NuciLog.Configuration;
using NuciLog.Core;

using PersonalDataLogger.Client;
using PersonalDataLogger.Configuration;
using PersonalDataLogger.Service;
using PersonalDataLogger.Service.Processors;

namespace PersonalDataLogger
{
    public sealed class Program
    {
        private static ILogger logger;

        private static IServiceProvider serviceProvider;

        private static ProfiBotServerSettings profiBotServerSettings;

        private static GitHubSettings gitHubSettings;

        private static void Main(string[] args)
        {
            serviceProvider = CreateIOC();
            logger = serviceProvider.GetService<ILogger>();
            IEmailWorker emailWorker = serviceProvider.GetService<IEmailWorker>();

            logger.Info(Operation.StartUp, "The service has started.");

            try
            {
                Task emailWorkerTask = Task.Run(emailWorker.WatchEmails);
                List<Task> workerTasks = [emailWorkerTask];

                bool isTimedLoggingConfigured =
                    profiBotServerSettings.IsConfigured ||
                    gitHubSettings.IsConfigured;

                if (isTimedLoggingConfigured)
                {
                    ITimedLogWorker timedLogWorker = serviceProvider.GetService<ITimedLogWorker>();
                    Task timedLogWorkerTask = Task.Run(timedLogWorker.WatchTimedLogs);
                    workerTasks.Add(timedLogWorkerTask);
                }

                Task completedTask = Task.WhenAny(workerTasks).GetAwaiter().GetResult();

                completedTask.GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                logger.Fatal(Operation.Unknown, OperationStatus.Failure, exception);
            }
            finally
            {
                logger.Info(Operation.ShutDown, "The service has stopped.");
            }
        }

        private static IServiceProvider CreateIOC()
        {
            PersonalLogManagerSettings personalLogManagerSettings = new();
            ImapSettings imapSettings = new();
            PersonalSettings personalSettings = new();
            AliExpressSettings aliExpressSettings = new();
            profiBotServerSettings = new();
            gitHubSettings = new();
            NuciLoggerSettings loggerSettings = new();

            IConfiguration config = new ConfigurationBuilder()
                .AddJsonFile("appsettings.json", true, true)
                .Build();

            config.Bind(nameof(PersonalLogManagerSettings), personalLogManagerSettings);
            config.Bind(nameof(ImapSettings), imapSettings);
            config.Bind(nameof(PersonalSettings), personalSettings);
            config.Bind(nameof(AliExpressSettings), aliExpressSettings);
            config.Bind(nameof(ProfiBotServerSettings), profiBotServerSettings);
            config.Bind(nameof(GitHubSettings), gitHubSettings);
            config.Bind(nameof(NuciLoggerSettings), loggerSettings);

            IServiceCollection services = new ServiceCollection()
                .AddSingleton(personalLogManagerSettings)
                .AddSingleton(imapSettings)
                .AddSingleton(personalSettings)
                .AddSingleton(aliExpressSettings)
                .AddSingleton(profiBotServerSettings)
                .AddSingleton(gitHubSettings)
                .AddSingleton(loggerSettings)
                .AddSingleton<IAliExpressProcessor, AliExpressProcessor>()
                .AddSingleton<IDiscordProcessor, DiscordProcessor>()
                .AddSingleton<IGandiProcessor, GandiProcessor>()
                .AddSingleton<IGoogleProcessor, GoogleProcessor>()
                .AddSingleton<IOpsGenieEmailProcessor, OpsGenieEmailProcessor>()
                .AddSingleton<IPayPalProcessor, PayPalProcessor>()
                .AddSingleton<IProfiProcessor, ProfiProcessor>()
                .AddSingleton<IEmailProcessor, EmailProcessor>()
                .AddSingleton<IEmailWorker, EmailWorker>()
                .AddSingleton<INuciApiClient>(new NuciApiClient(personalLogManagerSettings.BaseUrl))
                .AddSingleton<IPersonalLogManagerService, PersonalLogManagerService>()
                .AddSingleton<ITimedLogWorker, TimedLogWorker>()
                .AddSingleton<ILogger, NuciLogger>();

            if (profiBotServerSettings.IsConfigured)
            {
                services
                    .AddSingleton<ITimedLog, ProfiBalanceTimedLog>()
                    .AddSingleton<IProfiAccountsService>(provider => new ProfiAccountsService(
                        profiBotServerSettings,
                        new NuciApiClient(profiBotServerSettings.BaseUrl),
                        provider.GetRequiredService<ILogger>()));
            }

            if (gitHubSettings.IsConfigured)
            {
                services
                    .AddSingleton<ITimedLog, GitHubReleasesTimedLog>()
                    .AddSingleton<IGitHubService>(provider => new GitHubService(
                        gitHubSettings,
                        provider.GetRequiredService<ILogger>()));
            }

            return services.BuildServiceProvider();
        }
    }
}
