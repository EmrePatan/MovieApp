using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.UnitTests.LibraryImports;

public sealed class ImportImdbIdTests
{
    [Theory]
    [InlineData("tt0133093", true)]
    [InlineData("tt15398776", true)]
    [InlineData("../../movie/550", false)]
    [InlineData("tt12", false)]
    [InlineData("nm0000001", false)]
    public void OnlyTitleIdsAreAccepted(string value, bool expected)
    {
        Assert.Equal(expected, ImportFileParser.IsImdbId(value));
    }
}
