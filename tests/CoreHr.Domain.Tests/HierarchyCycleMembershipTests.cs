namespace CoreHr.Domain.Tests;

public class HierarchyCycleMembershipTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Fact]
    public void Every_node_of_a_loop_is_part_of_it_but_not_one_hanging_under_it()
    {
        var parents = new Dictionary<Guid, Guid?> { [A] = B, [B] = A, [C] = A };
        Guid? ParentOf(Guid id) => parents.GetValueOrDefault(id);

        Assert.True(Hierarchy.IsInCycle(A, ParentOf));
        Assert.True(Hierarchy.IsInCycle(B, ParentOf));
        Assert.False(Hierarchy.IsInCycle(C, ParentOf));
    }

    [Fact]
    public void A_node_that_is_its_own_parent_is_a_loop()
    {
        Assert.True(Hierarchy.IsInCycle(A, _ => A));
    }

    [Fact]
    public void A_line_that_ends_in_a_root_has_no_loop()
    {
        var parents = new Dictionary<Guid, Guid?> { [A] = B, [B] = C };

        Assert.False(Hierarchy.IsInCycle(A, id => parents.GetValueOrDefault(id)));
    }
}
