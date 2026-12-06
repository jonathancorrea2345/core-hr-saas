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

    [Fact]
    public void A_time_zone_that_does_not_exist_is_rejected_on_creation()
    {
        Assert.Throws<ArgumentException>(() => Company.Create("acme", "Acme", "Mars/Olympus_Mons", "es", Now));
    }

    [Fact]
    public void Configuring_changes_the_name_time_zone_and_language_and_reports_each_change()
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        var changes = company.Configure(" Acme Corp ", "America/Bogota", "en");

        Assert.Equal("Acme Corp", company.Name);
        Assert.Equal("America/Bogota", company.TimeZone);
        Assert.Equal("en", company.DefaultLanguage);
        Assert.Equal(
            [
                new CompanyChange("name", "Acme Inc", "Acme Corp"),
                new CompanyChange("time_zone", "UTC", "America/Bogota"),
                new CompanyChange("default_language", "es", "en"),
            ],
            changes);
    }

    [Fact]
    public void Configuring_reports_only_what_changed()
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        var changes = company.Configure("Acme Inc", "UTC", "en");

        Assert.Equal([new CompanyChange("default_language", "es", "en")], changes);
    }

    [Fact]
    public void Configuring_with_the_same_values_changes_nothing()
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        var changes = company.Configure(" Acme Inc ", "UTC", "es");

        Assert.Empty(changes);
    }

    [Theory]
    [InlineData(" ", "UTC", "es")]
    [InlineData("Acme Corp", "Mars/Olympus_Mons", "es")]
    [InlineData("Acme Corp", "", "es")]
    [InlineData("Acme Corp", "America/Bogota", "fr")]
    public void Configuring_with_invalid_data_is_rejected_and_keeps_every_value(string name, string timeZone, string language)
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        Assert.Throws<ArgumentException>(() => company.Configure(name, timeZone, language));

        Assert.Equal("Acme Inc", company.Name);
        Assert.Equal("UTC", company.TimeZone);
        Assert.Equal("es", company.DefaultLanguage);
    }

    [Fact]
    public void The_identifier_cannot_be_changed()
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        company.Configure("Acme Corp", "America/Bogota", "en");

        Assert.Equal("acme", company.Identifier);
        Assert.False(typeof(Company).GetProperty(nameof(Company.Identifier))!.SetMethod!.IsPublic);
    }

    [Fact]
    public void A_company_can_be_suspended_and_reactivated()
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        var suspended = company.Suspend();
        var statusAfterSuspending = company.Status;
        var reactivated = company.Reactivate();

        Assert.True(suspended);
        Assert.Equal(CompanyStatus.Suspended, statusAfterSuspending);
        Assert.True(reactivated);
        Assert.Equal(CompanyStatus.Active, company.Status);
    }

    [Fact]
    public void Suspending_or_reactivating_twice_reports_that_nothing_changed()
    {
        var company = Company.Create("acme", "Acme Inc", "UTC", "es", Now);

        var reactivatedWhileActive = company.Reactivate();
        company.Suspend();
        var suspendedTwice = company.Suspend();

        Assert.False(reactivatedWhileActive);
        Assert.False(suspendedTwice);
        Assert.Equal(CompanyStatus.Suspended, company.Status);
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
