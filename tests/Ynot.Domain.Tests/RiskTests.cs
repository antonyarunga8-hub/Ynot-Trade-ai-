using Ynot.Domain;

public class RiskTests
{
    static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    static readonly Instrument Btc = new("TEST-USD", "TEST", "USD", 0.0001m, 0.01m, 1m, true);
    static readonly Quote Fresh = new("TEST-USD", 99m, 100m, 99.5m, Now.AddSeconds(-1), Now, "fixture", DataStatus.Synthetic);
    static readonly RiskPolicy Policy = new(1_000m, 2_000m, 5_000m, 500m, 10m, 2, 5, 30, false);
    static readonly RiskContext Empty = new(10_000m, 10_000m, 10_000m, 10_000m, 0, 0, 0, 0, 0, 0, 0, 0, true);
    static OrderIntent Buy(decimal q) => new("TEST-USD", Side.Buy, OrderType.Market, q, null);
    static OrderIntent Sell(decimal q) => new("TEST-USD", Side.Sell, OrderType.Market, q, null);

    static string[] Codes(OrderIntent o, RiskContext? ctx = null, RiskPolicy? policy = null, Quote? quote = null, bool noQuote = false, Instrument? instrument = null) =>
        RiskEngine.Evaluate(o, instrument ?? Btc, noQuote ? null : quote ?? Fresh, policy ?? Policy, ctx ?? Empty, CostModel.Paper, Now).Violations.Select(v => v.Code).ToArray();

    [Fact] public void A_normal_order_is_approved() => Assert.Empty(Codes(Buy(5)));
    [Fact] public void Kill_switch_blocks_buys_and_sells()
    {
        var on = Policy with { KillSwitch = true };
        Assert.Contains("KILL_SWITCH", Codes(Buy(1), policy: on));
        Assert.Contains("KILL_SWITCH", Codes(Sell(1), Empty with { HeldQuantity = 5 }, on));
    }
    [Fact] public void Missing_quote_is_rejected() => Assert.Contains("QUOTE_UNAVAILABLE", Codes(Buy(1), noQuote: true));
    [Fact] public void Crossed_quote_is_rejected() => Assert.Contains("QUOTE_UNAVAILABLE", Codes(Buy(1), quote: Fresh with { Bid = 101m }));
    [Fact] public void Quote_for_another_symbol_is_rejected() => Assert.Contains("QUOTE_UNAVAILABLE", Codes(Buy(1), quote: Fresh with { Symbol = "OTHER" }));
    [Theory, InlineData(30, false), InlineData(31, true)]
    public void Stale_quote_is_rejected_past_the_limit(int age, bool rejected) =>
        Assert.Equal(rejected, Codes(Buy(1), quote: Fresh with { AsOf = Now.AddSeconds(-age) }).Contains("QUOTE_STALE"));
    [Fact] public void Future_quote_is_rejected() => Assert.Contains("QUOTE_CLOCK_SKEW", Codes(Buy(1), quote: Fresh with { AsOf = Now.AddMinutes(1) }));
    [Fact] public void Disabled_instrument_is_rejected() => Assert.Contains("INSTRUMENT_DISABLED", Codes(Buy(1), instrument: Btc with { TradingEnabled = false }));
    [Theory, InlineData("0"), InlineData("-1")]
    public void Non_positive_quantity_is_rejected(string q) => Assert.Contains("QUANTITY_INVALID", Codes(Buy(decimal.Parse(q))));
    [Fact] public void Too_precise_quantity_is_rejected() => Assert.Contains("QUANTITY_PRECISION", Codes(Buy(1.00001m)));
    static OrderIntent Stop(decimal q, decimal? at, Side side = Side.Sell) => new("TEST-USD", side, OrderType.Stop, q, null, at);
    static readonly RiskContext Holding = Empty with { HeldQuantity = 5, PositionNotional = 495, GrossExposure = 495, OpenPositions = 1 };

    [Fact] public void A_stop_below_the_bid_is_approved_and_waits()
    {
        Assert.Empty(Codes(Stop(5, 98.99m), Holding));
        Assert.Null(PaperBroker.TryFill(Stop(5, 98.99m), Fresh, Btc, CostModel.Paper));
    }
    [Fact] public void A_stop_is_refused_when_it_makes_no_sense()
    {
        Assert.Equal(["STOP_ABOVE_MARKET"], Codes(Stop(5, 99m), Holding));
        Assert.Contains("STOP_PRICE_INVALID", Codes(Stop(5, null), Holding));
        Assert.Contains("STOP_PRICE_INVALID", Codes(Stop(5, -1), Holding));
        Assert.Contains("PRICE_PRECISION", Codes(Stop(5, 90.001m), Holding));
        Assert.Contains("STOP_SELL_ONLY", Codes(Stop(5, 90, Side.Buy), Holding));
        Assert.Contains("INSUFFICIENT_POSITION", Codes(Stop(6, 90), Holding));
        Assert.Contains("INSUFFICIENT_POSITION", Codes(Stop(3, 90), Holding with { PendingSellQuantity = 3 }));
        Assert.Contains("KILL_SWITCH", Codes(Stop(5, 90), Holding, Policy with { KillSwitch = true }));
    }
    [Fact] public void A_triggered_stop_sells_at_the_market_and_not_at_its_own_price()
    {
        Quote At(decimal bid) => Fresh with { Bid = bid, Ask = bid + 1, Last = bid };
        Assert.Equal(94.98m, PaperBroker.TryFill(Stop(5, 95), At(95), Btc, CostModel.Paper)!.Price);
        // The price jumped past the stop, so the sale is far below it.
        Assert.Equal(79.98m, PaperBroker.TryFill(Stop(5, 95), At(80), Btc, CostModel.Paper)!.Price);
        // The waiting stop is no longer above the market once it triggers, and loss limits do not hold it back.
        Assert.Empty(Codes(Stop(5, 95).Triggered, Holding with { Equity = 5_000 }, quote: At(80)));
    }

    [Fact] public void Limit_without_price_is_rejected() => Assert.Contains("LIMIT_PRICE_INVALID", Codes(new("TEST-USD", Side.Buy, OrderType.Limit, 1, null)));
    [Fact] public void Order_size_limit() => Assert.Contains("MAX_ORDER_SIZE", Codes(Buy(10.1m)));
    [Fact] public void Position_limit_counts_pending_orders() => Assert.Contains("MAX_POSITION_SIZE", Codes(Buy(5), Empty with { HeldQuantity = 10, PositionNotional = 1_000, PendingBuyNotionalForSymbol = 600, PendingBuyNotional = 600 }));
    [Fact] public void Exposure_limit_counts_other_positions() => Assert.Contains("MAX_EXPOSURE", Codes(Buy(5), Empty with { GrossExposure = 4_600 }));
    [Fact] public void Open_position_limit_applies_to_new_symbols_only()
    {
        Assert.Contains("MAX_OPEN_POSITIONS", Codes(Buy(1), Empty with { OpenPositions = 2 }));
        Assert.DoesNotContain("MAX_OPEN_POSITIONS", Codes(Buy(1), Empty with { OpenPositions = 2, HeldQuantity = 1, PositionNotional = 99 }));
    }
    [Fact] public void Order_frequency_limit() => Assert.Contains("ORDER_FREQUENCY", Codes(Buy(1), Empty with { OrdersInLastMinute = 5 }));
    [Fact] public void Cash_must_cover_fees_too() => Assert.Contains("INSUFFICIENT_CASH", Codes(Buy(1), Empty with { Cash = 100.5m }));
    [Fact] public void Daily_loss_blocks_buys_but_allows_exit()
    {
        var hurt = Empty with { Equity = 9_500m, HeldQuantity = 5 };
        Assert.Contains("MAX_DAILY_LOSS", Codes(Buy(1), hurt));
        Assert.Empty(Codes(Sell(5), hurt));
    }
    [Fact] public void Drawdown_blocks_buys() => Assert.Contains("MAX_DRAWDOWN", Codes(Buy(1), Empty with { Equity = 9_000m, DayOpeningEquity = 9_000m }));
    [Fact] public void Unpriced_positions_block_buys() => Assert.Contains("VALUATION_UNRELIABLE", Codes(Buy(1), Empty with { AllPositionsPriced = false }));
    [Fact] public void Cannot_sell_more_than_held_less_pending_sells() => Assert.Contains("INSUFFICIENT_POSITION", Codes(Sell(4), Empty with { HeldQuantity = 5, PendingSellQuantity = 2 }));
    [Fact] public void Policy_cannot_be_loosened_past_system_bounds()
    {
        Assert.Empty(RiskPolicy.Default.Validate());
        Assert.NotEmpty((Policy with { MaxDrawdownPct = 100 }).Validate());
        Assert.NotEmpty((Policy with { MaxQuoteAgeSeconds = 100_000 }).Validate());
        Assert.NotEmpty((Policy with { MaxOrderNotional = 0 }).Validate());
    }
}

public class PaperBrokerTests
{
    static readonly Instrument I = new("TEST-USD", "TEST", "USD", 0.0001m, 0.01m, 1m, true);
    static readonly Quote Q = new("TEST-USD", 99m, 100m, 99.5m, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "fixture", DataStatus.Synthetic);
    static readonly CostModel C = new(0.01m, 0.001m);

    [Fact] public void Buy_pays_ask_plus_slippage_and_fee() =>
        Assert.Equal(new Fill(100.10m, 2, 2.002m), PaperBroker.TryFill(new("TEST-USD", Side.Buy, OrderType.Market, 2, null), Q, I, C));
    [Fact] public void Sell_gets_bid_less_slippage_rounded_down() =>
        Assert.Equal(98.90m, PaperBroker.TryFill(new("TEST-USD", Side.Sell, OrderType.Market, 1, null), Q, I, C)!.Price);
    [Fact] public void Limits_rest_or_fill_but_never_beyond_the_limit()
    {
        Assert.Null(PaperBroker.TryFill(new("TEST-USD", Side.Buy, OrderType.Limit, 1, 99.99m), Q, I, C));
        Assert.Equal(100m, PaperBroker.TryFill(new("TEST-USD", Side.Buy, OrderType.Limit, 1, 100m), Q, I, C)!.Price);
        Assert.Null(PaperBroker.TryFill(new("TEST-USD", Side.Sell, OrderType.Limit, 1, 99.01m), Q, I, C));
        Assert.Equal(99m, PaperBroker.TryFill(new("TEST-USD", Side.Sell, OrderType.Limit, 1, 99m), Q, I, C)!.Price);
    }
    [Fact] public void Round_trip_realized_result_equals_cash_change()
    {
        var (p1, d1, r1) = PaperBroker.Apply(new(0, 0), Side.Buy, new(100, 2, 1));
        Assert.Equal((new PositionState(2, 100.5m), -201m, 0m), (p1, d1, r1));
        var (p2, d2, r2) = PaperBroker.Apply(p1, Side.Sell, new(110, 2, 1));
        Assert.Equal((new PositionState(0, 0), 219m, 18m), (p2, d2, r2));
        Assert.Equal(d1 + d2, r2);
    }
}
