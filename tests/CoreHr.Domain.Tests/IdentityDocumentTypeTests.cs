using CoreHr.Domain.Organization;

namespace CoreHr.Domain.Tests;

public class IdentityDocumentTypeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("es", "Documento nacional de identidad", "Pasaporte")]
    [InlineData("en", "National ID", "Passport")]
    public void A_company_starts_with_two_types_in_its_language(string language, string nationalId, string passport)
    {
        var tenant = Guid.NewGuid();

        var types = IdentityDocumentType.Defaults(tenant, language, Now);

        Assert.Equal([nationalId, passport], types.Select(type => type.Name));
        Assert.All(types, type => Assert.Equal(tenant, type.TenantId));
        Assert.Equal(2, types.Select(type => type.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Pass\tport")]
    public void A_name_is_required_and_has_no_control_characters(string name) =>
        Assert.ThrowsAny<ArgumentException>(() => IdentityDocumentType.Create(Guid.NewGuid(), name, Now));

    [Fact]
    public void A_tenant_is_required() =>
        Assert.Throws<ArgumentException>(() => IdentityDocumentType.Create(Guid.Empty, "Passport", Now));
}
