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

    [Fact]
    public void A_name_of_up_to_100_characters_is_accepted_and_a_longer_one_is_not()
    {
        var tenantId = Guid.NewGuid();

        var department = Department.Create(tenantId, new string('a', 100), Now);

        Assert.Equal(100, department.Name.Length);
        Assert.Throws<ArgumentException>(() => Department.Create(tenantId, new string('a', 101), Now));
    }

    [Fact]
    public void Renaming_trims_the_name_and_rejects_a_blank_or_long_one()
    {
        var department = Department.Create(Guid.NewGuid(), "Finance", Now);

        department.Rename("  Accounting ");

        Assert.Equal("Accounting", department.Name);
        Assert.Throws<ArgumentException>(() => department.Rename(" "));
        Assert.Throws<ArgumentException>(() => department.Rename(new string('a', 101)));
        Assert.Equal("Accounting", department.Name);
    }

    [Fact]
    public void A_department_moves_to_another_parent_and_to_the_top()
    {
        var tenantId = Guid.NewGuid();
        var finance = Department.Create(tenantId, "Finance", Now);
        var sales = Department.Create(tenantId, "Sales", Now);
        var treasury = Department.Create(tenantId, "Treasury", Now, finance);

        treasury.MoveTo(sales.Id, id => id == treasury.Id ? finance.Id : null);
        Assert.Equal(sales.Id, treasury.ParentId);

        treasury.MoveTo(null, id => id == treasury.Id ? sales.Id : null);
        Assert.Null(treasury.ParentId);
    }

    [Fact]
    public void A_department_cannot_move_under_itself_or_a_descendant_and_keeps_its_parent()
    {
        var tenantId = Guid.NewGuid();
        var finance = Department.Create(tenantId, "Finance", Now);
        var treasury = Department.Create(tenantId, "Treasury", Now, finance);
        Guid? ParentOf(Guid id) => id == treasury.Id ? finance.Id : null;

        Assert.Throws<InvalidOperationException>(() => finance.MoveTo(finance.Id, ParentOf));
        Assert.Throws<InvalidOperationException>(() => finance.MoveTo(treasury.Id, ParentOf));
        Assert.Null(finance.ParentId);
    }

    [Fact]
    public void The_path_of_a_department_names_its_parents_from_the_top()
    {
        var now = DateTimeOffset.UtcNow;
        var tenant = Guid.NewGuid();
        var operations = Department.Create(tenant, "Operations", now);
        var warehouse = Department.Create(tenant, "Warehouse", now, operations);
        var night = Department.Create(tenant, "Night", now, warehouse);
        var all = new[] { night, operations, warehouse }.ToDictionary(department => department.Id);

        Assert.Equal("Operations / Warehouse / Night", Department.PathOf(night.Id, all));
        Assert.Equal("Operations", Department.PathOf(operations.Id, all));
    }
}
