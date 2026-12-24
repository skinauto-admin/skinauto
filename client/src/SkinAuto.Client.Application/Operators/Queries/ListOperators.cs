namespace SkinAuto.Client.Application.Operators.Queries;

public sealed class ListOperatorsHandler(IOperatorRegistry operators, GetOperatorHandler detail)
{
    public async Task<IReadOnlyList<OperatorView>> HandleAsync(CancellationToken cancellationToken = default)
    {
        var views = new List<OperatorView>();
        foreach (var venue in operators.All)
        {
            views.Add(await detail.HandleAsync(venue, cancellationToken));
        }

        return views;
    }
}