namespace MovieApp.Contracts.PushDevices;

public sealed record RegisterPushDeviceRequest(
    string ExpoPushToken,
    string Platform,
    string? ContentLocale = null,
    string? TimeZone = null);
