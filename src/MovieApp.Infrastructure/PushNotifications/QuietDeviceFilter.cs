using Microsoft.EntityFrameworkCore;
using MovieApp.Application.Services.PushNotifications;
using MovieApp.Domain.Entities;
using MovieApp.Infrastructure.Persistence;

namespace MovieApp.Infrastructure.PushNotifications;

internal static class QuietDeviceFilter
{
    /// <summary>
    /// For pushes sent on the spot. A device in its quiet window gets nothing; the message or alert is
    /// still waiting inside the app.
    /// </summary>
    public static async Task<List<PushDevice>> WithoutQuietDevicesAsync(
        this ApplicationDbContext dbContext,
        Guid userId,
        List<PushDevice> devices,
        CancellationToken cancellationToken)
    {
        var preference = await dbContext.UserNotificationPreferences.AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        var utcNow = DateTime.UtcNow;
        return devices.Where(device => !PushQuietHours.IsQuiet(utcNow, device.TimeZone, preference)).ToList();
    }
}
