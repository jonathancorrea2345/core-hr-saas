using CoreHr.Domain.Organization;

namespace CoreHr.Domain.Tests;

/// <summary>The rules that the names of departments and positions share beyond length and blanks.</summary>
public class OrganizationNameTests
{
    private const string Composed = "Técnico";
    private const string Decomposed = "Te\u0301cnico";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("a\0b")]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    public void A_name_with_a_control_character_is_rejected(string name)
    {
        Assert.False(Position.IsValidName(name));
        Assert.False(Department.IsValidName(name));
        Assert.Throws<ArgumentException>(() => Position.Create(Guid.NewGuid(), name, Now));
        Assert.Throws<ArgumentException>(() => Department.Create(Guid.NewGuid(), name, Now));
    }

    [Fact]
    public void A_name_with_half_a_character_is_rejected()
    {
        // Built here: an unpaired surrogate does not survive as test-case data.
        var name = $"a{'\ud800'}b";

        Assert.False(Position.IsValidName(name));
        Assert.False(Department.IsValidName(name));
    }

    [Fact]
    public void Line_breaks_at_the_ends_are_still_trimmed()
    {
        Assert.Equal("Analyst", Position.Create(Guid.NewGuid(), "\tAnalyst\r\n", Now).Name);
    }

    [Fact]
    public void A_name_is_kept_in_composed_form()
    {
        var position = Position.Create(Guid.NewGuid(), Decomposed, Now);
        var department = Department.Create(Guid.NewGuid(), Decomposed, Now);

        Assert.Equal(Composed, position.Name, StringComparer.Ordinal);
        Assert.Equal(Composed, department.Name, StringComparer.Ordinal);
    }

    [Fact]
    public void The_length_limit_counts_the_composed_name()
    {
        var name = string.Concat(Enumerable.Repeat("e\u0301", 100));

        Assert.True(Position.IsValidName(name));
        Assert.True(Department.IsValidName(name));
    }
}
