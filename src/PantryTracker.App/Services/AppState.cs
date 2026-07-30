using PantryTracker.Core.Households;

namespace PantryTracker.App.Services;

public sealed class AppState
{
    public IReadOnlyList<HouseholdMembership> Memberships { get; private set; } = [];
    public HouseholdMembership? ActiveMembership { get; private set; }
    public bool IsOnline { get; private set; } = true;
    public bool IsLoading { get; private set; }
    public string? Error { get; private set; }
    public event EventHandler? Changed;
    public event EventHandler<Guid>? InventoryRefreshRequested;
    public event EventHandler? ShoppingRefreshRequested;

    public void StartLoading() { IsLoading = true; Error = null; Notify(); }
    public void SetMemberships(IReadOnlyList<HouseholdMembership> memberships, HouseholdMembership? active) { Memberships = memberships; ActiveMembership = active; IsLoading = false; Error = null; Notify(); }
    public void Select(HouseholdMembership membership) { ActiveMembership = membership; Notify(); }
    public void SetError(string message) { IsLoading = false; Error = message; Notify(); }
    public void SetOnline(bool online) { IsOnline = online; Notify(); }
    public void RequestInventoryRefresh(Guid productId) => InventoryRefreshRequested?.Invoke(this, productId);
    public void RequestShoppingRefresh() => ShoppingRefreshRequested?.Invoke(this, EventArgs.Empty);
    public void Clear() { Memberships = []; ActiveMembership = null; Error = null; IsLoading = false; Notify(); }
    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);
}

public sealed class HouseholdBootstrapper(IHouseholdService service, HouseholdSelectionService selection, IActiveHouseholdStore store, AppState state)
{
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        state.StartLoading();
        try
        {
            var memberships = await service.GetCurrentUserHouseholdsAsync(cancellationToken);
            var active = await selection.SelectAsync(memberships, cancellationToken);
            state.SetMemberships(memberships, active);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            state.SetError("Domácnosti se nepodařilo načíst. Zkontrolujte připojení a zkuste to znovu.");
        }
    }

    public async Task SelectAsync(HouseholdMembership membership, CancellationToken cancellationToken = default)
    {
        await store.SetAsync(membership.Household.Id, cancellationToken);
        state.Select(membership);
    }
}

public sealed class ToastService
{
    public event EventHandler<ToastMessage>? Raised;
    public void Success(string message) => Raised?.Invoke(this, new ToastMessage(message, false));
    public void Error(string message) => Raised?.Invoke(this, new ToastMessage(message, true));
}

public sealed record ToastMessage(string Text, bool IsError);
