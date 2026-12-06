using CoreHr.Domain.Companies;

namespace CoreHr.Domain.Tests;

public class CompanyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.FromHours(-5));

    [Fact]
    public void A_company_can_be_created_with_a_given_id()
    {
        var id = Guid.NewGuid();

        var company = Company.Create("acme", "Acme Inc", "UTC", "en", Now, id);

        Assert.Equal(id, company.Id);
    }

    [Fact]
    public void A_new_company_is_active_and_created_in_utc()
    {
        var company = Company.Create(" acme ", " Acme Inc ", "America/Bogota", "es", Now);

        Assert.NotEqual(Guid.Empty, company.Id);
        Assert.Equal("acme", company.Identifier);
        Assert.Equal("Acme Inc", company.Name);
        Assert.Equal("America/Bogota", company.TimeZone);
        Assert.Equal("es", company.DefaultLanguage);
        Assert.Equal(CompanyStatus.Active, company.Status);
        Assert.Equal(TimeSpan.Zero, company.CreatedAt.Offset);
        Assert.Equal(Now, company.CreatedAt);
    }

    [Fact]
    public void The_identifier_is_stored_in_lower_case_so_uniqueness_ignores_case()
    {
        var company = Company.Create("ACME", "Acme Inc", "UTC", "es", Now);

        Assert.Equal("acme", company.Identifier);
    }

    [Theory]
    [InlineData("", "Acme", "UTC", "es")]
    [InlineData("acme", " ", "UTC", "es")]
    [InlineData("acme", "Acme", "", "es")]
    [InlineData("acme", "Acme", "UTC", "fr")]
    public void Invalid_data_is_rejected(string identifier, string name, string timeZone, string language)
    {
        Assert.Throws<ArgumentException>(() => Company.Create(identifier, name, timeZone, language, Now));
    }
}
