namespace PantryTracker.Core.Households;

public enum HouseholdRole
{
    Owner,
    Admin,
    Member
}

public sealed record Household(Guid Id, string Name);
public sealed record HouseholdMembership(Household Household, HouseholdRole Role);
public sealed record StorageLocation(Guid Id, Guid HouseholdId, string Name, string? Icon, string? Color, int SortOrder, bool IsActive);

public interface IHouseholdService
{
    Task<IReadOnlyList<HouseholdMembership>> GetCurrentUserHouseholdsAsync(CancellationToken cancellationToken = default);
    Task<HouseholdMembership> CreateWithDefaultsAsync(string name, CancellationToken cancellationToken = default);
}

public interface IActiveHouseholdStore
{
    ValueTask<Guid?> GetAsync(CancellationToken cancellationToken = default);
    ValueTask SetAsync(Guid householdId, CancellationToken cancellationToken = default);
    ValueTask ClearAsync(CancellationToken cancellationToken = default);
}

public sealed class HouseholdSelectionService(IActiveHouseholdStore store)
{
    public async Task<HouseholdMembership?> SelectAsync(
        IReadOnlyList<HouseholdMembership> memberships,
        CancellationToken cancellationToken = default)
    {
        if (memberships.Count == 0)
        {
            await store.ClearAsync(cancellationToken);
            return null;
        }

        var storedId = await store.GetAsync(cancellationToken);
        var selected = storedId is not null
            ? memberships.FirstOrDefault(item => item.Household.Id == storedId)
            : null;
        selected ??= memberships.Count == 1 ? memberships[0] : memberships[0];
        await store.SetAsync(selected.Household.Id, cancellationToken);
        return selected;
    }
}
