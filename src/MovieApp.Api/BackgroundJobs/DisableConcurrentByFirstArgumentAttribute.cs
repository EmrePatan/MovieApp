using Hangfire.Common;
using Hangfire.Server;
using Hangfire.Storage;

namespace MovieApp.Api.BackgroundJobs;

/// <summary>
/// Like <see cref="Hangfire.DisableConcurrentExecutionAttribute"/>, but the lock key includes the
/// first job argument so two imports for different users can run together.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DisableConcurrentByFirstArgumentAttribute(string resourcePrefix, int timeoutSeconds)
    : JobFilterAttribute, IServerFilter
{
    private const string LockItemKey = "DisableConcurrentByFirstArgumentLock";

    public void OnPerforming(PerformingContext filterContext)
    {
        var argument = filterContext.BackgroundJob.Job.Args.Count > 0
            ? filterContext.BackgroundJob.Job.Args[0]?.ToString()
            : null;
        if (string.IsNullOrWhiteSpace(argument))
        {
            throw new InvalidOperationException(
                "DisableConcurrentByFirstArgument requires a non-empty first job argument.");
        }

        var resource = $"{resourcePrefix}:{argument}";
        filterContext.Items[LockItemKey] = filterContext.Connection.AcquireDistributedLock(
            resource,
            TimeSpan.FromSeconds(timeoutSeconds));
    }

    public void OnPerformed(PerformedContext filterContext)
    {
        if (filterContext.Items.TryGetValue(LockItemKey, out var value) && value is IDisposable distributedLock)
        {
            distributedLock.Dispose();
        }
    }
}
