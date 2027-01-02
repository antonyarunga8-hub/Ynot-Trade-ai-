namespace Ynot.Domain;

public enum Side { Buy, Sell }
public enum OrderType { Market, Limit, Stop }

public sealed record RiskPolicy(
    decimal MaxOrderNotional, decimal MaxPositionNotional, decimal MaxGrossExposure,
    decimal MaxDailyLoss, decimal MaxDrawdownPct, int MaxOpenPositions,
    int MaxOrdersPerMinute, int MaxQuoteAgeSeconds, bool KillSwitch)
{
    public static readonly RiskPolicy Default = new(10_000m, 25_000m, 75_000m, 2_500m, 15m, 5, 10, 30, false);

    /// <summary>System-defined boundaries. A customer can tighten limits but cannot switch a control off.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        void Range(string name, decimal value, decimal min, decimal max)
        {
            if (value < min || value > max) errors.Add($"{name} must be between {min:0.##} and {max:0.##}.");
        }
        Range("Maximum order size", MaxOrderNotional, 1, 1_000_000);
        Range("Maximum position size", MaxPositionNotional, 1, 5_000_000);
        Range("Maximum total exposure", MaxGrossExposure, 1, 10_000_000);
        Range("Maximum daily loss", MaxDailyLoss, 1, 1_000_000);
        Range("Maximum drawdown percent", MaxDrawdownPct, 1, 50);
        Range("Maximum open positions", MaxOpenPositions, 1, 50);
        Range("Maximum orders per minute", MaxOrdersPerMinute, 1, 60);
        Range("Maximum quote age in seconds", MaxQuoteAgeSeconds, 1, 120);
        return errors;
    }
}

public sealed record OrderIntent(string Symbol, Side Side, OrderType Type, decimal Quantity, decimal? LimitPrice, decimal? StopPrice = null)
{
    /// <summary>What the risk engine checks when the order is about to fill. A triggered stop is a market order.</summary>
    public OrderIntent Triggered => Type == OrderType.Stop ? this with { Type = OrderType.Market, StopPrice = null } : this;
}

/// <summary>Everything the risk engine may look at, assembled by the server and never by a client, bot or model.</summary>
public sealed record RiskContext(
    decimal Cash, decimal Equity, decimal PeakEquity, decimal DayOpeningEquity,
    decimal HeldQuantity, decimal PendingSellQuantity, decimal PositionNotional,
    decimal GrossExposure, decimal PendingBuyNotional, decimal PendingBuyNotionalForSymbol,
    int OpenPositions, int OrdersInLastMinute, bool AllPositionsPriced);

public sealed record RiskViolation(string Code, string Message);

public sealed record RiskDecision(IReadOnlyList<RiskViolation> Violations)
{
    public bool Approved => Violations.Count == 0;
}

/// <summary>
/// Pure, deterministic pre-trade check. It takes no dependency on strategies or models, so no signal can influence it.
/// Every rule is evaluated so the caller sees all reasons. Missing or unreliable inputs reject the order.
/// </summary>
public static class RiskEngine
{
    public static RiskDecision Evaluate(
        OrderIntent order, Instrument instrument, Quote? quote, RiskPolicy policy, RiskContext ctx,
        CostModel costs, DateTimeOffset now)
    {
        var v = new List<RiskViolation>();
        void Reject(string code, string message) => v.Add(new(code, message));

        if (policy.KillSwitch) Reject("KILL_SWITCH", "The emergency kill switch is on. No orders are accepted.");
        if (!instrument.TradingEnabled) Reject("INSTRUMENT_DISABLED", $"{instrument.Symbol} is not tradable at the provider right now.");
        if (order.Quantity <= 0) Reject("QUANTITY_INVALID", "Quantity must be greater than zero.");
        else if (order.Quantity % instrument.QuantityIncrement != 0)
            Reject("QUANTITY_PRECISION", $"Quantity must be a multiple of {instrument.QuantityIncrement}.");
        if (order.Type == OrderType.Limit)
        {
            if (order.LimitPrice is not > 0) Reject("LIMIT_PRICE_INVALID", "A limit order needs a price greater than zero.");
            else if (order.LimitPrice.Value % instrument.PriceIncrement != 0)
                Reject("PRICE_PRECISION", $"Limit price must be a multiple of {instrument.PriceIncrement}.");
        }
        if (order.Type == OrderType.Stop)
        {
            if (order.Side != Side.Sell) Reject("STOP_SELL_ONLY", "A stop order can only sell something you hold.");
            if (order.StopPrice is not > 0) Reject("STOP_PRICE_INVALID", "A stop order needs a stop price greater than zero.");
            else if (order.StopPrice.Value % instrument.PriceIncrement != 0)
                Reject("PRICE_PRECISION", $"Stop price must be a multiple of {instrument.PriceIncrement}.");
        }
        if (ctx.OrdersInLastMinute >= policy.MaxOrdersPerMinute)
            Reject("ORDER_FREQUENCY", $"Limit of {policy.MaxOrdersPerMinute} orders per minute reached.");

        if (quote is null || !quote.IsWellFormed || quote.Symbol != instrument.Symbol)
        {
            Reject("QUOTE_UNAVAILABLE", "No reliable market price is available.");
            return new(v);
        }
        var age = quote.Age(now);
        if (age > TimeSpan.FromSeconds(policy.MaxQuoteAgeSeconds))
            Reject("QUOTE_STALE", $"The latest price is {age.TotalSeconds:0} seconds old. The limit is {policy.MaxQuoteAgeSeconds}.");
        else if (age < TimeSpan.FromSeconds(-10))
            Reject("QUOTE_CLOCK_SKEW", "The price is timestamped in the future. Check the server clock.");
        if (order.Quantity <= 0) return new(v);

        if (order.Side == Side.Sell)
        {
            // Selling only ever reduces exposure here (no shorting), so loss limits do not trap the holder in a position.
            if (order.Quantity > ctx.HeldQuantity - ctx.PendingSellQuantity)
                Reject("INSUFFICIENT_POSITION", ctx.PendingSellQuantity > 0 && order.Quantity <= ctx.HeldQuantity
                    ? "Open sell or stop orders already cover part of this position. Cancel one of them first."
                    : "You cannot sell more than you hold. Short selling is not supported.");
            if (order.Type == OrderType.Stop && order.StopPrice >= quote.Bid)
                Reject("STOP_ABOVE_MARKET", $"The stop price must be below the current bid of {quote.Bid:N2}. Otherwise it would sell at once.");
            if (order.Quantity * quote.Bid < instrument.MinNotional)
                Reject("BELOW_MINIMUM", $"Order value is below the {instrument.MinNotional:0.##} minimum.");
            return new(v);
        }

        // The worst price the order can pay, from the same function that prices the fill.
        var price = order.Type == OrderType.Limit && order.LimitPrice is > 0
            ? order.LimitPrice.Value
            : PaperBroker.MarketBuyPrice(quote, instrument, costs);
        var notional = order.Quantity * price;
        if (notional < instrument.MinNotional) Reject("BELOW_MINIMUM", $"Order value is below the {instrument.MinNotional:0.##} minimum.");
        if (notional > policy.MaxOrderNotional)
            Reject("MAX_ORDER_SIZE", $"Order value {notional:N2} is above the {policy.MaxOrderNotional:N2} limit.");
        if (ctx.PositionNotional + ctx.PendingBuyNotionalForSymbol + notional > policy.MaxPositionNotional)
            Reject("MAX_POSITION_SIZE", $"This would take the position above the {policy.MaxPositionNotional:N2} limit.");
        if (ctx.GrossExposure + ctx.PendingBuyNotional + notional > policy.MaxGrossExposure)
            Reject("MAX_EXPOSURE", $"This would take total exposure above the {policy.MaxGrossExposure:N2} limit.");
        if (ctx.HeldQuantity == 0 && ctx.PendingBuyNotionalForSymbol == 0 && ctx.OpenPositions >= policy.MaxOpenPositions)
            Reject("MAX_OPEN_POSITIONS", $"Limit of {policy.MaxOpenPositions} open positions reached.");
        if ((ctx.PendingBuyNotional + notional) * (1 + costs.FeeRate) > ctx.Cash)
            Reject("INSUFFICIENT_CASH", "Not enough available cash, including fees and open buy orders. Leverage is not supported.");

        if (!ctx.AllPositionsPriced)
            Reject("VALUATION_UNRELIABLE", "Some positions cannot be priced, so loss limits cannot be checked.");
        else
        {
            if (ctx.DayOpeningEquity - ctx.Equity >= policy.MaxDailyLoss)
                Reject("MAX_DAILY_LOSS", $"Today's loss has reached the {policy.MaxDailyLoss:N2} limit. Only closing orders are accepted.");
            if (ctx.PeakEquity > 0 && (ctx.PeakEquity - ctx.Equity) / ctx.PeakEquity * 100 >= policy.MaxDrawdownPct)
                Reject("MAX_DRAWDOWN", $"Drawdown has reached the {policy.MaxDrawdownPct:0.##}% limit. Only closing orders are accepted.");
        }
        return new(v);
    }
}
