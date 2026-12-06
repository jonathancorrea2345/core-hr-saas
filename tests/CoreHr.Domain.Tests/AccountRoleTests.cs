using CoreHr.Domain.Accounts;

namespace CoreHr.Domain.Tests;

public class AccountRoleTests
{
    [Fact]
    public void The_platform_admin_belongs_to_no_company()
    {
        Assert.False(AccountRole.PlatformAdmin.BelongsToCompany());
    }

    [Theory]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.Employee)]
    public void Every_other_role_belongs_to_a_company(AccountRole role)
    {
        Assert.True(role.BelongsToCompany());
    }
}
