using CoreHr.Domain.Organization;

namespace CoreHr.Domain.Tests;

/// <summary>A code point that is not a character is an invalid name, never a failure.</summary>
public class NameNoncharacterTests
{
    [Theory]
    [InlineData(0xFFFE)]
    [InlineData(0xFFFF)]
    [InlineData(0xFDD0)]
    [InlineData(0x1FFFE)]
    [InlineData(0x10FFFF)]
    public void A_name_with_a_noncharacter_is_rejected(int codePoint)
    {
        // Built here: attribute arguments cannot carry these code points faithfully.
        var name = "a" + char.ConvertFromUtf32(codePoint);

        Assert.False(IdentityDocumentType.IsValidName(name));
        Assert.False(Position.IsValidName(name));
    }

    [Fact]
    public void A_name_with_a_character_outside_the_basic_plane_is_still_accepted() =>
        Assert.True(Position.IsValidName("Analyst " + char.ConvertFromUtf32(0x1F600)));
}
