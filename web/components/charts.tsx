"use client";
import { CandlestickSeries, ColorType, createChart, HistogramSeries, LineSeries, type IChartApi, type UTCTimestamp } from "lightweight-charts";
import { useEffect, useRef } from "react";
import type { CandleSet, Point, Segment } from "@/lib/api";

const at = (iso: string) => Math.floor(Date.parse(iso) / 1000) as UTCTimestamp;

function useChart(draw: (chart: IChartApi, color: (name: string) => string) => void, deps: unknown[]) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const el = ref.current!;
    let chart: IChartApi | undefined;
    const render = () => {
      chart?.remove();
      const css = getComputedStyle(document.documentElement);
      const color = (name: string) => css.getPropertyValue(name).trim();
      chart = createChart(el, {
        autoSize: true,
        layout: { background: { type: ColorType.Solid, color: "transparent" }, textColor: color("--muted"), fontFamily: css.getPropertyValue("--font"), fontSize: 12 },
        grid: { vertLines: { visible: false }, horzLines: { color: color("--line") } },
        rightPriceScale: { borderVisible: false }, timeScale: { borderVisible: false, timeVisible: true, minBarSpacing: 0.01 }, // small enough to always fit the whole period
      });
      draw(chart, color);
      chart.timeScale().fitContent();
      const c = chart;
      // Exposes how much is in view, so a test can prove that no history is cut off.
      c.timeScale().subscribeVisibleLogicalRangeChange((range) => { if (range) el.dataset.firstVisibleBar = String(Math.floor(range.from)); });
    };
    render();
    const theme = new MutationObserver(render);
    theme.observe(document.documentElement, { attributeFilter: ["data-theme"] });
    return () => { theme.disconnect(); chart?.remove(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);
  return ref;
}

export function PriceChart({ set, label }: { set: CandleSet; label: string }) {
  const ref = useChart((chart, color) => {
    chart.addSeries(HistogramSeries, { priceScaleId: "vol", color: color("--line"), priceFormat: { type: "volume" }, lastValueVisible: false, priceLineVisible: false })
      .setData(set.candles.map((c) => ({ time: at(c.openTime), value: c.volume })));
    chart.priceScale("vol").applyOptions({ scaleMargins: { top: 0.84, bottom: 0 } });
    chart.addSeries(CandlestickSeries, { upColor: color("--up"), downColor: color("--down"), wickUpColor: color("--up"), wickDownColor: color("--down"), borderVisible: false })
      .setData(set.candles.map((c) => ({ time: at(c.openTime), open: c.open, high: c.high, low: c.low, close: c.close })));
    for (const [key, name] of [["sma20", "--sim"], ["sma50", "--focus"]] as const)
      chart.addSeries(LineSeries, { color: color(name), lineWidth: 2, lastValueVisible: false, priceLineVisible: false, crosshairMarkerVisible: false })
        .setData(set.candles.flatMap((c, i) => (set.indicators[key][i] == null ? [] : [{ time: at(c.openTime), value: set.indicators[key][i]! }])));
  }, [set]);
  return <div className="chart tall" ref={ref} role="group" aria-label={label} />;
}

export function EquityChart({ inSample, outOfSample }: { inSample: Segment; outOfSample: Segment }) {
  const ref = useChart((chart, color) => {
    for (const [segment, name] of [[inSample, "--muted"], [outOfSample, "--sim"]] as const)
      chart.addSeries(LineSeries, { color: color(name), lineWidth: 2, priceLineVisible: false }).setData(segment.equity.map((p) => ({ time: at(p.time), value: p.equity })));
  }, [inSample, outOfSample]);
  return <div className="chart" ref={ref} role="group" aria-label="Simulated account value over time, in-sample then out-of-sample. The figures are in the table on this page." />;
}

export function AccountChart({ points, start }: { points: Point[]; start: number }) {
  const ref = useChart((chart, color) => {
    const line = chart.addSeries(LineSeries, { color: color("--sim"), lineWidth: 2, priceLineVisible: false });
    line.setData(points.map((p) => ({ time: at(p.time), value: p.equity })));
    line.createPriceLine({ price: start, color: color("--muted"), lineWidth: 1, lineStyle: 2, axisLabelVisible: false, title: "Start" });
  }, [points, start]);
  return <div className="chart" ref={ref} role="group" aria-label="Simulated account value over time. The main figures are next to this chart." />;
}

export function ModelChart({ model, hold }: { model: Point[]; hold: Point[] }) {
  const ref = useChart((chart, color) => {
    for (const [points, name] of [[hold, "--muted"], [model, "--sim"]] as const)
      chart.addSeries(LineSeries, { color: color(name), lineWidth: 2, priceLineVisible: false }).setData(points.map((p) => ({ time: at(p.time), value: p.equity })));
  }, [model, hold]);
  return <div className="chart" ref={ref} role="group" aria-label="Simulated account value over the test, for the model and for buy and hold. The figures are in the next table." />;
}
