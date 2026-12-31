# WebGL Boost Reference (ASP.NET Core Chart)

This reference covers the boost settings, thresholds, events, and limits.

> WebGL Boost requires version 36.1.28 or later of the Syncfusion ASP.NET Core packages and client scripts.

## Table of Contents

- [Quick Start](#quick-start)
- [How Boost Decides](#how-boost-decides)
- [Chart Settings](#chart-settings)
- [Series Setting](#series-setting)
- [Events](#events)
- [Boostable Series Types](#boostable-series-types)
- [Features That Stay on SVG](#features-that-stay-on-svg)
- [Interaction and Export](#interaction-and-export)
- [Level of Detail](#level-of-detail)

## Quick Start

Set `enable` on `<e-chart-boostsettings>`. It defaults to `false`, so the chart stays on SVG without it.

```cshtml
<script>
    ej.charts.Chart.Inject(ej.charts.Boost);

    function onBoostFallback(args) {
        console.warn(args.reason, args.message);
    }
</script>

<ejs-chart id="bigChart" width="100%" height="480px" boostFallback="onBoostFallback">
    <e-chart-boostsettings enable="true"></e-chart-boostsettings>
    <e-chart-primaryxaxis valueType="@Syncfusion.EJ2.Charts.ValueType.Double">
    </e-chart-primaryxaxis>
    <e-series-collection>
        <e-series dataSource="@ViewBag.Points"
                  type="@Syncfusion.EJ2.Charts.ChartSeriesType.Line"
                  xName="x"
                  yName="y"
                  boostThreshold="5000">
        </e-series>
    </e-series-collection>
</ejs-chart>
```

## How Boost Decides

1. When `boostSettings.enable` is `false`, every series uses SVG. The reason is `Disabled`.
2. When a series is not in the boostable list, it stays on SVG. The reason is `UnsupportedFeature`.
3. When the series point count is below its `boostThreshold`, it stays on SVG. The reason is `BelowThreshold`.
4. When the series point count reaches its `boostThreshold`, it boosts. The reason is `Threshold`.
5. When the number of boostable series reaches `seriesThreshold`, every boostable series boosts. The reason is `SeriesThreshold`.
6. When WebGL is missing, the chart uses SVG. The reason is `NoWebGL`, and `boostFallback` fires.

## Chart Settings

Set these on `<e-chart-boostsettings>` inside `<ejs-chart>`.

| Property | Type | Default | Notes |
|----------|------|---------|-------|
| `enable` | boolean | `false` | Must be `true` to use WebGL |
| `seriesThreshold` | number | `50` | Boosts all boostable series when this many are present |
| `useGPUTranslation` | boolean | `true` | Fast path for Line and Scatter. Not used when the axis is inverted or markers are visible |
| `chunkSize` | number | `3000` | Points processed per frame when the hover index is built. Zero or less uses `3000` |
| `pixelRatio` | number | `null` | `null` uses `window.devicePixelRatio` |

## Series Setting

Set this on `<e-series>`.

| Property | Type | Default | Notes |
|----------|------|---------|-------|
| `boostThreshold` | number | `5000` | Point count that boosts the series. `0` keeps this series on SVG |

## Events

Set both events on `<ejs-chart>` to the name of a JavaScript function.

### boostStateChanged

Fires when a series moves between boosted and SVG rendering.

| Argument | Meaning |
|----------|---------|
| `series` | The series whose state changed |
| `isBoosted` | `true` when the series is now boosted |
| `reason` | One of `Disabled`, `UnsupportedFeature`, `BelowThreshold`, `Threshold`, `SeriesThreshold`, `NoWebGL`, `ContextLost`, `GPUMemory` |

### boostFallback

Fires when the chart falls back to SVG, or when it draws fewer points to stay within the GPU memory budget.

| Argument | Meaning |
|----------|---------|
| `reason` | One of `NoWebGL`, `ContextLost`, `GPUMemory` |
| `message` | Text that describes the failure |

The chart stays usable in every case. After `NoWebGL` or `ContextLost` it draws with SVG. After `GPUMemory` it stays on WebGL with fewer points.

## Boostable Series Types

- Line, StepLine, Spline
- Scatter, Bubble
- Column, Bar
- Area, StepArea, SplineArea
- RangeColumn, RangeArea, RangeStepArea, SplineRangeArea
- Hilo, HiloOpenClose, Candle
- Histogram, Waterfall, Pareto
- StackingColumn, StackingColumn100, StackingBar, StackingBar100
- StackingArea, StackingArea100, StackingStepArea
- StackingLine, StackingLine100
- MultiColoredLine, MultiColoredArea

## Features That Stay on SVG

- Trendlines and technical indicators
- Stock charts
- `enableCanvas`
- PolarRadar charts
- `pointColorMapping`
- Visible marker data labels
- `showNormalDistribution`
- Category, datetime-category, and logarithmic x-axes
- Y-axes that are not Double
- Some drag and error-bar cases

## Interaction and Export

Hover, tooltip, crosshair, selection, highlight, legend selection, and point drag work on boosted series. Export and print include the WebGL snapshot.

## Level of Detail

Level of detail applies only to Line series that meet all of these:

- Sorted by x
- No gaps in the data
- At least 20000 rows
