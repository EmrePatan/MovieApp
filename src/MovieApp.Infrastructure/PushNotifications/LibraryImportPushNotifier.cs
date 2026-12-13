using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.PushNotifications;
using MovieApp.Application.Configuration;
using MovieApp.Application.Models.PushNotifications;
using MovieApp.Application.Services.LibraryImports;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.PushNotifications;

/// <summary>
/// Pushes the end of an import step. The user started the import and is waiting for it, so the
/// release and message opt-outs do not apply; the operating system permission still does.
/// </summary>
public sealed partial class LibraryImportPushNotifier(
    ApplicationDbContext dbContext,
    IExpoPushClient expoPushClient,
    IOptions<PushNotificationsOptions> pushOptions,
    ILogger<LibraryImportPushNotifier> logger) : ILibraryImportNotifier
{
    /// <summary>The app opens the import screen for this push type.</summary>
    public const string PushDataType = "library-import";

    private static readonly TimeSpan PushTimeout = TimeSpan.FromSeconds(8);

    public async Task NotifyAsync(
        LibraryImportJob job,
        LibraryImportJobStatus reached,
        int count,
        CancellationToken cancellationToken = default)
    {
        if (!pushOptions.Value.Enabled)
        {
            return;
        }

        try
        {
            var devices = await dbContext.PushDevices
                .Where(device => device.UserId == job.UserId && device.IsActive && device.ExpoPushToken != "")
                .ToListAsync(cancellationToken);
            devices = await dbContext.WithoutQuietDevicesAsync(job.UserId, devices, cancellationToken);
            if (devices.Count == 0)
            {
                return;
            }

            var data = new Dictionary<string, string>
            {
                ["type"] = PushDataType,
                ["jobId"] = job.Id.ToString(),
            };
            var messages = devices
                .Select(device =>
                {
                    var (title, body) = LibraryImportPushText.Compose(
                        reached, count, device.ContentLocale ?? job.Language);
                    return new PushNotificationMessage(Guid.NewGuid(), device.ExpoPushToken, title, body, data);
                })
                .ToArray();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(PushTimeout);
            var results = await expoPushClient.SendAsync(messages, timeout.Token);

            var deactivated = false;
            for (var index = 0; index < results.Count && index < devices.Count; index++)
            {
                if (!results[index].IsSuccess
                    && ExpoPushErrorClassifier.IsPermanentDeviceError(results[index].ErrorCode))
                {
                    devices[index].IsActive = false;
                    devices[index].UpdatedAtUtc = DateTime.UtcNow;
                    deactivated = true;
                }
            }

            if (deactivated)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The app also shows the state, so a lost push must not fail the import.
            LogPushFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A library import push could not be sent.")]
    private static partial void LogPushFailed(ILogger logger, Exception exception);
}
