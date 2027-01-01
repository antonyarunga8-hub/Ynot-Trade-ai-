namespace Ynot.Domain;

/// <summary>Where a price came from. Anything that is not <see cref="Live"/> must never be shown as live.</summary>
public enum DataStatus { Live, Historical, Synthetic }

public sealed record Instrument(
    string Symbol, string BaseCurrency, string QuoteCurrency,
    decimal QuantityIncrement, decimal PriceIncrement, decimal MinNotional, bool TradingEnabled);

public sealed record Quote(
    string Symbol, decimal Bid, decimal Ask, decimal Last,
    DateTimeOffset AsOf, DateTimeOffset RetrievedAt, string Source, DataStatus Status)
{
    public decimal Mid => (Bid + Ask) / 2m;
    public bool IsWellFormed => Bid > 0 && Ask >= Bid && Last > 0;
    public TimeSpan Age(DateTimeOffset now) => now - AsOf;
}

public sealed record Candle(
    DateTimeOffset OpenTime, decimal Open, decimal High, decimal Low, decimal Close, decimal Volume)
{
    public bool IsWellFormed =>
        Low > 0 && High >= Low && Open >= Low && Open <= High && Close >= Low && Close <= High && Volume >= 0;
}
