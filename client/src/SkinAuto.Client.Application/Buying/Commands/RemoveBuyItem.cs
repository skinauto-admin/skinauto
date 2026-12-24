namespace SkinAuto.Client.Application.Buying.Commands;

public sealed class RemoveBuyItemHandler(IBuyItemStore store)
{
    public Task HandleAsync(Guid id, CancellationToken cancellationToken = default) => store.RemoveAsync(id, cancellationToken);
}