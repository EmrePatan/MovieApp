using MovieApp.Domain.Entities;

namespace MovieApp.UnitTests.SyntheticSocial;

public sealed class SyntheticSocialPersonaWindowTests
{
    [Fact]
    public void IsActiveAt_RespectsInclusiveWindow()
    {
        var persona = SyntheticSocialPersona.Create(
            Guid.NewGuid(),
            "tr-TR",
            "casual",
            "local",
            "general",
            activeHourStartUtc: 10,
            activeHourEndUtc: 12,
            isLurker: false,
            DateTime.UtcNow);

        Assert.True(persona.IsActiveAt(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc)));
        Assert.True(persona.IsActiveAt(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
        Assert.False(persona.IsActiveAt(new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc)));
        Assert.False(persona.IsActiveAt(new DateTime(2026, 1, 1, 13, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void IsActiveAt_SupportsMidnightWrap()
    {
        var persona = SyntheticSocialPersona.Create(
            Guid.NewGuid(),
            "en-US",
            "hype",
            "local",
            "scifi",
            activeHourStartUtc: 22,
            activeHourEndUtc: 2,
            isLurker: false,
            DateTime.UtcNow);

        Assert.True(persona.IsActiveAt(new DateTime(2026, 1, 1, 23, 0, 0, DateTimeKind.Utc)));
        Assert.True(persona.IsActiveAt(new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Utc)));
        Assert.False(persona.IsActiveAt(new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
    }
}
