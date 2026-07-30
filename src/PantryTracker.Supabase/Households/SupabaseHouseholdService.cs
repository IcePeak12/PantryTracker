using System.Text.Json.Serialization;
using PantryTracker.Core.Authentication;
using PantryTracker.Core.Households;
using PantryTracker.Supabase.Database;

namespace PantryTracker.Supabase.Households;

public sealed class SupabaseHouseholdService(ISupabaseRestClient restClient, IUserSessionAccessor session) : IHouseholdService
{
    public async Task<IReadOnlyList<HouseholdMembership>> GetCurrentUserHouseholdsAsync(CancellationToken cancellationToken = default)
    {
        var userId = session.CurrentUser?.Id ?? throw new InvalidOperationException("Uživatel není přihlášený.");
        var path = $"rest/v1/household_members?select=role,households!inner(id,name)&user_id=eq.{userId:D}&order=created_at";
        var rows = await restClient.GetAsync<MembershipRow[]>(path, cancellationToken) ?? [];
        return rows.Select(row => new HouseholdMembership(
            new Household(row.Household.Id, row.Household.Name),
            ParseRole(row.Role))).ToArray();
    }

    public async Task<HouseholdMembership> CreateWithDefaultsAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Název domácnosti je povinný.", nameof(name));
        }
        var row = await restClient.RpcAsync<HouseholdRow>("create_household_with_defaults", new { p_name = name.Trim() }, cancellationToken)
            ?? throw new InvalidOperationException("Supabase nevrátil vytvořenou domácnost.");
        return new HouseholdMembership(new Household(row.Id, row.Name), HouseholdRole.Owner);
    }

    private static HouseholdRole ParseRole(string role) => role switch
    {
        "owner" => HouseholdRole.Owner,
        "admin" => HouseholdRole.Admin,
        _ => HouseholdRole.Member
    };

    private sealed record MembershipRow(string Role, [property: JsonPropertyName("households")] HouseholdRow Household);
    private sealed record HouseholdRow(Guid Id, string Name);
}
