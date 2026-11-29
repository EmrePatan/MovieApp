using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MovieApp.Application.Abstractions.Persistence;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.Api.BackgroundJobs;

/// <summary>Runs one chunk of an import, then queues the next so other work gets a turn.</summary>
public sealed class LibraryImportChunkJob(
    ILibraryImportJobRunner runner,
    IBackgroundJobClient backgroundJobClient,
    ILogger<LibraryImportChunkJob> logger)
{
    public const string QueueName = "library-import";

    [Queue(QueueName)]
    [AutomaticRetry(Attempts = 3)]
    // One worker per import job. Maintenance re-enqueue must not overlap an active chunk.
    [DisableConcurrentByFirstArgument("movieapp:library-import", timeoutSeconds: 30 * 60)]
    public Task ExecuteAsync(Guid jobId) =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            $"library-import:{jobId:N}",
            async () =>
            {
                if (await runner.RunChunkAsync(jobId))
                {
                    backgroundJobClient.Enqueue<LibraryImportChunkJob>(job => job.ExecuteAsync(jobId));
                }
            });
}

/// <summary>Restarts imports that stopped moving and forgets old ones.</summary>
public sealed class LibraryImportMaintenanceJob(
    ILibraryImportJobStore store,
    ILibraryImportJobEnqueuer enqueuer,
    ILogger<LibraryImportMaintenanceJob> logger)
{
    private static readonly TimeSpan StalledAfter = TimeSpan.FromMinutes(5);

    /// <summary>The rows hold viewing history, so finished imports are not kept for long.</summary>
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(14);

    [DisableConcurrentExecution(timeoutInSeconds: 5 * 60)]
    [AutomaticRetry(Attempts = 0)]
    public Task ExecuteAsync() =>
        BackgroundJobOperationalRunner.RunAsync(
            logger,
            RecurringJobIds.LibraryImportMaintenance,
            async () =>
            {
                var utcNow = DateTime.UtcNow;
                await store.DeleteOlderThanAsync(utcNow - KeptFor);
                foreach (var jobId in await store.GetStalledJobIdsAsync(utcNow - StalledAfter))
                {
                    await enqueuer.EnqueueAsync(jobId);
                }
            });
}

public sealed class HangfireLibraryImportJobEnqueuer(IBackgroundJobClient backgroundJobClient)
    : ILibraryImportJobEnqueuer
{
    public Task EnqueueAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        backgroundJobClient.Enqueue<LibraryImportChunkJob>(job => job.ExecuteAsync(jobId));
        return Task.CompletedTask;
    }
}

/// <summary>For development without Hangfire. Work is lost if the process stops.</summary>
public sealed partial class InProcessLibraryImportJobEnqueuer(
    IServiceScopeFactory scopeFactory,
    ILogger<InProcessLibraryImportJobEnqueuer> logger) : ILibraryImportJobEnqueuer
{
    public Task EnqueueAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        _ = Task.Run(() => RunAsync(scopeFactory, jobId), CancellationToken.None);
        return Task.CompletedTask;
    }

    internal static async Task RunToEndAsync(IServiceScopeFactory scopeFactory, Guid jobId)
    {
        bool more;
        do
        {
            using var scope = scopeFactory.CreateScope();
            more = await scope.ServiceProvider.GetRequiredService<ILibraryImportJobRunner>()
                .RunChunkAsync(jobId);
        }
        while (more);
    }

    private async Task RunAsync(IServiceScopeFactory factory, Guid jobId)
    {
        try
        {
            await RunToEndAsync(factory, jobId);
        }
        catch (Exception exception)
        {
            LogFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An in-process library import failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>Finishes the work before the request returns, so tests are deterministic.</summary>
public sealed class SynchronousLibraryImportJobEnqueuer(IServiceScopeFactory scopeFactory)
    : ILibraryImportJobEnqueuer
{
    public Task EnqueueAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        InProcessLibraryImportJobEnqueuer.RunToEndAsync(scopeFactory, jobId);
}

public static class LibraryImportProcessingServiceCollectionExtensions
{
    public static IServiceCollection AddLibraryImportProcessing(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment hostEnvironment)
    {
        var backgroundJobsEnabled = configuration
            .GetSection(BackgroundJobsOptions.SectionName)
            .GetValue<bool>(nameof(BackgroundJobsOptions.Enabled));

        if (hostEnvironment.IsEnvironment("Testing"))
        {
            services.AddSingleton<ILibraryImportJobEnqueuer, SynchronousLibraryImportJobEnqueuer>();
        }
        else if (!backgroundJobsEnabled)
        {
            services.AddSingleton<ILibraryImportJobEnqueuer, InProcessLibraryImportJobEnqueuer>();
        }
        else
        {
            services.AddScoped<LibraryImportChunkJob>();
            services.AddScoped<LibraryImportMaintenanceJob>();
            services.AddSingleton<ILibraryImportJobEnqueuer, HangfireLibraryImportJobEnqueuer>();
        }

        return services;
    }
}
