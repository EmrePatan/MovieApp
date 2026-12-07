using MovieApp.Application.Services.InviteCodes;
using MovieApp.Domain.Entities;

namespace MovieApp.UnitTests.InviteCodes;

public sealed class InviteCodeTests
{
    [Fact]
    public void GeneratedCodesUseOnlyUnambiguousLetters()
    {
        for (var i = 0; i < 500; i++)
        {
            var code = InviteCode.Generate();
            Assert.Equal(InviteCode.CodeLength, code.Length);
            Assert.All(code, character => Assert.Contains(character, InviteCode.Alphabet));
            Assert.True(InviteCode.TryNormalize(code, out var normalized));
            Assert.Equal(code, normalized);
        }
    }

    [Theory]
    [InlineData(" abcd-2345 ", "ABCD2345")]
    [InlineData("abcd 2345", "ABCD2345")]
    [InlineData("ABCD2345", "ABCD2345")]
    public void TypedCodesAreNormalized(string typed, string expected)
    {
        Assert.True(InviteCode.TryNormalize(typed, out var code));
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD-234O")]
    [InlineData("ABCD2341")]
    [InlineData("ABCD2345X")]
    [InlineData("ABC")]
    public void MisreadOrWrongLengthCodesAreRejected(string? typed)
    {
        Assert.False(InviteCode.TryNormalize(typed, out _));
    }

    [Fact]
    public void KindsRoundTripThroughTheirWireNames()
    {
        foreach (var kind in new[] { InviteCodeKind.Room, InviteCodeKind.Watchlist, InviteCodeKind.Profile })
        {
            Assert.True(InviteCodeKinds.TryParse(InviteCodeKinds.ToWire(kind), out var parsed));
            Assert.Equal(kind, parsed);
        }

        Assert.False(InviteCodeKinds.TryParse("admin", out _));
        Assert.False(InviteCodeKinds.TryParse(null, out _));
    }

    [Fact]
    public void DisplayInsertsADashInTheMiddle()
    {
        Assert.Equal("ABCD-2345", InviteCodeFormat.Display("ABCD2345"));
    }
}
