using MovieApp.Application.Services.CatalogShare;

namespace MovieApp.UnitTests.CatalogShare;

public sealed class CatalogPathSegmentTests
{
    private static readonly Guid Id = Guid.Parse("62c1356d-1111-4222-8333-444455556666");

    [Fact]
    public void EncodeId_Is22UrlSafeCharsAndRoundTrips()
    {
        var encoded = CatalogPathSegment.EncodeId(Id);

        Assert.Equal(22, encoded.Length);
        Assert.DoesNotContain('=', encoded);
        Assert.DoesNotContain('+', encoded);
        Assert.DoesNotContain('/', encoded);
        Assert.True(CatalogPathSegment.TryDecodeId(encoded, out var decoded));
        Assert.Equal(Id, decoded);
    }

    [Fact]
    public void EncodeId_MatchesTheMobileAppVector()
    {
        // Same vector as the mobile __tests__/auth/catalog-path-segment.test.ts: both sides must agree on byte order.
        Assert.Equal("bTXBYhERIkKDM0REVVVmZg", CatalogPathSegment.EncodeId(Id));
    }

    [Fact]
    public void EncodeId_RoundTripsManyRandomIds_IncludingOnesWithDashInEncoding()
    {
        var sawDash = false;
        for (var i = 0; i < 2000; i++)
        {
            var id = Guid.NewGuid();
            var segment = CatalogPathSegment.Build("Some Title", 2020, id);
            sawDash |= CatalogPathSegment.EncodeId(id).Contains('-', StringComparison.Ordinal);

            Assert.True(CatalogPathSegment.TryParseId(segment, out var parsed));
            Assert.Equal(id, parsed);
        }

        Assert.True(sawDash);
    }

    [Theory]
    [InlineData("Interstellar", 2014, "interstellar-2014-")]
    [InlineData("Amélie", 2001, "amelie-2001-")]
    [InlineData("Işıl'ın Günü: Çılgın!", 2020, "isil-in-gunu-cilgin-2020-")]
    [InlineData("Straße", null, "strasse-")]
    [InlineData("  --  ", 1999, "1999-")]
    [InlineData("千と千尋の神隠し", 2001, "2001-")]
    [InlineData(null, null, "")]
    public void Build_ProducesReadableSegment(string? title, int? year, string expectedPrefix)
    {
        var segment = CatalogPathSegment.Build(title, year, Id);

        Assert.Equal(expectedPrefix + CatalogPathSegment.EncodeId(Id), segment);
    }

    [Fact]
    public void Build_CapsLongTitlesAtAWordBoundary()
    {
        var title = string.Join(' ', Enumerable.Repeat("extraordinarily", 12));

        var slug = CatalogPathSegment.Slugify(title);

        Assert.True(slug.Length <= 60);
        Assert.False(slug.EndsWith('-'));
        Assert.StartsWith("extraordinarily", slug, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParseId_AcceptsBareGuid()
    {
        Assert.True(CatalogPathSegment.TryParseId(Id.ToString("D"), out var parsed));
        Assert.Equal(Id, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("interstellar")]
    [InlineData("interstellar-2014")]
    [InlineData("short-id")]
    [InlineData("bad!chars-in-the-id-here-0")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA")]
    public void TryParseId_RejectsGarbageAndEmptyGuid(string segment)
    {
        Assert.False(CatalogPathSegment.TryParseId(segment, out _));
    }

    [Fact]
    public void TryParseId_RejectsIdGluedToSlugWithoutDash()
    {
        var glued = "interstellar" + CatalogPathSegment.EncodeId(Id);

        Assert.False(CatalogPathSegment.TryParseId(glued, out _));
    }

    [Fact]
    public void TryParseId_IgnoresWrongSlug()
    {
        var segment = "wrong-title-1999-" + CatalogPathSegment.EncodeId(Id);

        Assert.True(CatalogPathSegment.TryParseId(segment, out var parsed));
        Assert.Equal(Id, parsed);
    }
}
