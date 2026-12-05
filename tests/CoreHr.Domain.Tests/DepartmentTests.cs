using CoreHr.Domain.Organization;

namespace CoreHr.Domain.Tests;

public class DepartmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_department_belongs_to_a_tenant_and_may_have_a_parent()
    {
        var tenantId = Guid.NewGuid();
        var parent = Department.Create(tenantId, "Finance", Now);

        var child = Department.Create(tenantId, " Treasury ", Now, parent);

        Assert.Equal(tenantId, child.TenantId);
        Assert.Equal("Treasury", child.Name);
        Assert.Equal(parent.Id, child.ParentId);
        Assert.Null(parent.ParentId);
    }

    [Fact]
    public void A_parent_from_another_tenant_is_rejected()
    {
        var parent = Department.Create(Guid.NewGuid(), "Finance", Now);

        Assert.Throws<ArgumentException>(() => Department.Create(Guid.NewGuid(), "Treasury", Now, parent));
    }

    [Fact]
    public void A_tenant_and_a_name_are_required()
    {
        Assert.Throws<ArgumentException>(() => Department.Create(Guid.Empty, "Finance", Now));
        Assert.Throws<ArgumentException>(() => Department.Create(Guid.NewGuid(), " ", Now));
    }
}
