using MovieApp.Api.BackgroundJobs;

namespace MovieApp.UnitTests.BackgroundJobs;

public sealed class HangfireServerSettingsTests
{
    [Fact]
    public void WorkerCountRemainsTwo()
    {
        Assert.Equal(2, HangfireServerSettings.WorkerCount);
    }

    [Fact]
    public void QueuesListTheLibraryImportQueueLast()
    {
        Assert.Equal(
            new[]
            {
                "default",
                TvShowFollowBaselineJob.QueueName,
                ExternalRatingsRefreshJob.QueueName,
                // Last on purpose: a large import must not delay e-mail or follow work.
                LibraryImportChunkJob.QueueName,
            },
            HangfireServerSettings.Queues);
    }

    [Fact]
    public void ExternalRatingsQueueUsesJobConstant()
    {
        Assert.Equal(ExternalRatingsRefreshJob.QueueName, "external-ratings");
        Assert.Contains(ExternalRatingsRefreshJob.QueueName, HangfireServerSettings.Queues);
    }
}
