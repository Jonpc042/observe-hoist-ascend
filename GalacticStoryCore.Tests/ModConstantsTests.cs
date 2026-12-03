using GalacticStoryCore;

namespace GalacticStoryCore.Tests;

public class ModConstantsTests
{
    [Fact]
    public void ModId_MatchesExpectedDomain()
    {
        Assert.Equal("galacticstorycore", ModConstants.ModId);
    }
}
