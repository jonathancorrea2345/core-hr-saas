using CoreHr.Domain;

namespace CoreHr.Domain.Tests;

public class HierarchyTests
{
    // Departments and reporting lines alike: root -> a -> b -> c, and root -> d
    private static readonly Guid Root = Guid.NewGuid();
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();
    private static readonly Guid D = Guid.NewGuid();

    private static Guid? ParentOf(Guid id) =>
        id == A ? Root : id == B ? A : id == C ? B : id == D ? Root : null;

    [Fact]
    public void A_node_under_itself_is_a_cycle()
    {
        Assert.True(Hierarchy.WouldCreateCycle(B, B, ParentOf));
    }

    [Theory]
    [MemberData(nameof(Descendants))]
    public void A_node_under_one_of_its_descendants_is_a_cycle(Guid node, Guid newParent)
    {
        Assert.True(Hierarchy.WouldCreateCycle(node, newParent, ParentOf));
    }

    public static TheoryData<Guid, Guid> Descendants => new() { { A, B }, { A, C }, { Root, C } };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void Moving_to_a_sibling_an_ancestor_or_the_top_is_not_a_cycle(Guid node, Guid? newParent)
    {
        Assert.False(Hierarchy.WouldCreateCycle(node, newParent, ParentOf));
    }

    public static TheoryData<Guid, Guid?> Allowed => new()
    {
        { B, D },       // to a sibling branch
        { C, Root },    // to an ancestor
        { C, A },       // to a grandparent
        { B, null },    // to the top
        { D, A },       // to another branch
    };

    [Fact]
    public void A_walk_that_loops_by_itself_ends_instead_of_hanging()
    {
        // Corrupt data: x -> y -> x. The check must stop and say it is a cycle.
        var x = Guid.NewGuid();
        var y = Guid.NewGuid();
        Guid? Loop(Guid id) => id == x ? y : id == y ? x : null;

        Assert.True(Hierarchy.WouldCreateCycle(Guid.NewGuid(), x, Loop));
    }
}
