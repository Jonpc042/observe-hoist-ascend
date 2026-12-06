namespace Naturalia.Tests;

public class ModConstantsTests
{
    [Fact]
    public void ModId_MatchesExpectedDomain()
    {
        Assert.Equal("naturalia", ModConstants.ModId);
    }
}
