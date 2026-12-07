using CoreHr.Domain.Organization;

namespace CoreHr.Domain.Tests;

public class PositionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_position_belongs_to_a_tenant_and_trims_its_name()
    {
        var tenantId = Guid.NewGuid();

        var position = Position.Create(tenantId, " Accountant ", Now);

        Assert.NotEqual(Guid.Empty, position.Id);
        Assert.Equal(tenantId, position.TenantId);
        Assert.Equal("Accountant", position.Name);
        Assert.Equal(Now, position.CreatedAt);
    }

    [Fact]
    public void A_tenant_and_a_name_are_required()
    {
        Assert.Throws<ArgumentException>(() => Position.Create(Guid.Empty, "Accountant", Now));
        Assert.Throws<ArgumentException>(() => Position.Create(Guid.NewGuid(), " ", Now));
        Assert.ThrowsAny<ArgumentException>(() => Position.Create(Guid.NewGuid(), null!, Now));
    }

    [Fact]
    public void A_name_of_up_to_100_characters_is_accepted_and_a_longer_one_is_not()
    {
        var tenantId = Guid.NewGuid();

        var position = Position.Create(tenantId, new string('a', 100), Now);

        Assert.Equal(100, position.Name.Length);
        Assert.Throws<ArgumentException>(() => Position.Create(tenantId, new string('a', 101), Now));
    }

    [Fact]
    public void The_length_limit_counts_the_trimmed_name()
    {
        var position = Position.Create(Guid.NewGuid(), $" {new string('a', 100)} ", Now);

        Assert.Equal(100, position.Name.Length);
    }

    [Fact]
    public void Renaming_trims_the_name_and_rejects_a_blank_or_long_one_keeping_the_old_name()
    {
        var position = Position.Create(Guid.NewGuid(), "Accountant", Now);

        position.Rename("  Senior accountant ");

        Assert.Equal("Senior accountant", position.Name);
        Assert.Throws<ArgumentException>(() => position.Rename(" "));
        Assert.Throws<ArgumentException>(() => position.Rename(new string('a', 101)));
        Assert.Equal("Senior accountant", position.Name);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Accountant", true)]
    [InlineData(" Accountant ", true)]
    public void IsValidName_tells_whether_a_name_is_acceptable(string? name, bool expected)
    {
        Assert.Equal(expected, Position.IsValidName(name));
    }
}
