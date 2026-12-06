namespace Astronautica.Tests;

public class ModConstantsTests
{
    [Fact]
    public void ModId_MatchesExpectedDomain()
    {
        Assert.Equal("astronautica", ModConstants.ModId);
    }
}
