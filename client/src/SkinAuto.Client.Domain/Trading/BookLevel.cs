namespace SkinAuto.Client.Domain.Trading;

// One price level of an order book: the price and how many orders rest at it.
public sealed record BookLevel(decimal Price, int Quantity);