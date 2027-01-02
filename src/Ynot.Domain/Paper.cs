namespace Ynot.Domain;

public sealed record CostModel(decimal FeeRate, decimal SlippageRate)
{
    /// <summary>Assumption, not a broker quote: 0.60% fee and 0.02% slippage.</summary>
    public static readonly CostModel Paper = new(0.006m, 0.0002m);
}

public sealed record Fill(decimal Price, decimal Quantity, decimal Fee);

public sealed record PositionState(decimal Quantity, decimal AverageCost);

public static class PaperBroker
{
    /// <summary>
    /// Simulated fill against a real quote. Buys pay the ask plus slippage, sells receive the bid less slippage,
    /// rounded against the trader. A limit order never fills beyond its limit; null means it rests.
    /// A stop rests until the bid is at or below its price. It then sells at that bid, which can be well below the stop.
    /// </summary>
    public static Fill? TryFill(OrderIntent order, Quote quote, Instrument instrument, CostModel costs)
    {
        decimal price;
        if (order.Side == Side.Buy)
        {
            if (order.Type == OrderType.Limit && quote.Ask > order.LimitPrice) return null;
            price = MarketBuyPrice(quote, instrument, costs);
            if (order.Type == OrderType.Limit) price = Math.Min(price, order.LimitPrice!.Value);
        }
        else
        {
            if (order.Type == OrderType.Limit && quote.Bid < order.LimitPrice) return null;
            if (order.Type == OrderType.Stop && quote.Bid > order.StopPrice) return null;
            price = RoundDown(quote.Bid * (1 - costs.SlippageRate), instrument.PriceIncrement);
            if (order.Type == OrderType.Limit) price = Math.Max(price, order.LimitPrice!.Value);
        }
        return new(price, order.Quantity, price * order.Quantity * costs.FeeRate);
    }

    public static decimal MarketBuyPrice(Quote quote, Instrument instrument, CostModel costs) =>
        RoundUp(quote.Ask * (1 + costs.SlippageRate), instrument.PriceIncrement);

    /// <summary>Average-cost accounting. Buy fees are part of cost; sell fees reduce the realized result.</summary>
    public static (PositionState Position, decimal CashDelta, decimal RealizedPnl) Apply(PositionState position, Side side, Fill fill)
    {
        var gross = fill.Price * fill.Quantity;
        if (side == Side.Buy)
        {
            var quantity = position.Quantity + fill.Quantity;
            var cost = position.Quantity * position.AverageCost + gross + fill.Fee;
            return (new(quantity, cost / quantity), -(gross + fill.Fee), 0m);
        }
        if (fill.Quantity > position.Quantity) throw new InvalidOperationException("A sell cannot exceed the held quantity.");
        var left = position.Quantity - fill.Quantity;
        return (new(left, left == 0 ? 0 : position.AverageCost), gross - fill.Fee, gross - fill.Fee - fill.Quantity * position.AverageCost);
    }

    static decimal RoundUp(decimal v, decimal step) => Math.Ceiling(v / step) * step;
    static decimal RoundDown(decimal v, decimal step) => Math.Floor(v / step) * step;
}
