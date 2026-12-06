namespace Mechanica.Tests;

public class ModConstantsTests
{
    [Fact]
    public void ModId_MatchesExpectedDomain()
    {
        Assert.Equal("mechanica", ModConstants.ModId);
    }
}
