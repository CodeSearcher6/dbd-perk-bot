using DBDPerkBot.Services;
using Xunit;

namespace DBDPerkBot.Tests;

public class NormalizeTests
{
    [Theory]
    [InlineData("T_UI_iconPerks_NoHoldsBarred.png", "noholdsbarred")]
    [InlineData("iconsPerks_bond", "bond")]
    [InlineData("No Holds Barred", "noholdsbarred")]
    public void PerkIconNames(string input, string expected) => Assert.Equal(expected, PerkStore.Normalize(input));

    [Fact]
    public void CharacterKeyIgnoresPunctuation()
        => Assert.Equal(CatalogSyncService.Key("Ashley J. Williams"), CatalogSyncService.Key("Ashley_J._Williams"));
}
