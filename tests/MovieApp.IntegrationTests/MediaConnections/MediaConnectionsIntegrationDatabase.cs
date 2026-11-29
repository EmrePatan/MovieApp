namespace MovieApp.IntegrationTests.MediaConnections;

internal static class MediaConnectionsIntegrationDatabase
{
    internal const string DatabaseName = "movieapp_media_connections_integration_tests";

    internal static string GetConnectionString() =>
        IntegrationTestDatabase.GetConnectionString(DatabaseName);
}
