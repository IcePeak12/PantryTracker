using PantryTracker.Core.Households;

namespace PantryTracker.Tests;

public sealed class HouseholdSelectionTests
{
    [Fact]
    public async Task SelectAsync_AutomaticallySelectsOnlyHousehold()
    {
        var store = new FakeActiveHouseholdStore();
        var membership = Membership("Domov", HouseholdRole.Owner);
        var selected = await new HouseholdSelectionService(store).SelectAsync([membership]);
        Assert.Equal(membership, selected);
        Assert.Equal(membership.Household.Id, store.Value);
    }

    [Fact]
    public async Task SelectAsync_RestoresSelectionAmongMultipleHouseholds()
    {
        var first = Membership("První", HouseholdRole.Member);
        var second = Membership("Druhá", HouseholdRole.Admin);
        var store = new FakeActiveHouseholdStore { Value = second.Household.Id };
        var selected = await new HouseholdSelectionService(store).SelectAsync([first, second]);
        Assert.Equal(second, selected);
    }

    [Fact]
    public async Task SelectAsync_ClearsStoreForUserWithoutHousehold()
    {
        var store = new FakeActiveHouseholdStore { Value = Guid.NewGuid() };
        Assert.Null(await new HouseholdSelectionService(store).SelectAsync([]));
        Assert.Null(store.Value);
    }

    internal static HouseholdMembership Membership(string name, HouseholdRole role) => new(new Household(Guid.NewGuid(), name), role);
}

internal sealed class FakeActiveHouseholdStore : IActiveHouseholdStore
{
    public Guid? Value { get; set; }
    public ValueTask<Guid?> GetAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(Value);
    public ValueTask SetAsync(Guid householdId, CancellationToken cancellationToken = default) { Value = householdId; return ValueTask.CompletedTask; }
    public ValueTask ClearAsync(CancellationToken cancellationToken = default) { Value = null; return ValueTask.CompletedTask; }
}
