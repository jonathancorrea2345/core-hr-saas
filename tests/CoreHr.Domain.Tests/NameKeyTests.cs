namespace CoreHr.Domain.Tests;

public class NameKeyTests
{
    [Theory]
    [InlineData("Analista Técnico", "analista tecnico")]
    [InlineData("  ANALISTA TÉCNICO  ", "analista tecnico")]
    // The accent written as a separate character.
    [InlineData("Analista Técnico", "ANALISTA TECNICO")]
    public void Names_that_differ_only_in_case_accents_or_outer_spaces_share_a_key(string one, string other)
    {
        Assert.NotNull(NameKey.Of(one));
        Assert.Equal(NameKey.Of(one), NameKey.Of(other));
    }

    [Fact]
    public void Different_names_have_different_keys()
    {
        Assert.NotEqual(NameKey.Of("Sales"), NameKey.Of("Sale"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Sa\tles")]
    public void Text_that_no_name_can_be_has_no_key(string? typed)
    {
        Assert.Null(NameKey.Of(typed));
    }
}
