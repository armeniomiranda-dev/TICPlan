# Empty Points

This guide is the single reference for empty points in Syncfusion ASP.NET Core Charts (Cartesian charts). It covers `mode` (including category removal with `Drop`) and the EJ2 36.1.1 properties `xValueMode` and `xValueText` for points whose x value is null.

## Table of Contents

- [Where the Settings Live](#where-the-settings-live)
- [Property Table](#property-table)
- [mode: Points with an Empty y Value](#mode-points-with-an-empty-y-value)
- [Drop Mode on Category Axes](#drop-mode-on-category-axes)
- [xValueMode: Points with a Null x Value](#xvaluemode-points-with-a-null-x-value)
- [Complete Sample (Mode Only)](#complete-sample-mode-only)
- [Variant with xValueMode and xValueText](#variant-with-xvaluemode-and-xvaluetext)
- [Expected Output](#expected-output)
- [Changing or Removing the Settings](#changing-or-removing-the-settings)
- [Common Mistakes](#common-mistakes)
- [API Links](#api-links)

## Where the Settings Live

Empty point settings belong to each series: `<e-series-emptypointsettings>` inside `<e-series>`. They are not set on the axis or on the chart.

ASP.NET Core availability:

- `mode` (all values, including `EmptyPointMode.Drop`), `fill` and `border` are listed on the published `ChartEmptyPointSettings` API page. Use them freely.
- `xValueMode` and `xValueText` are EJ2 36.1.1 properties. The published ASP.NET Core API page does not list them yet. They work only if your installed `Syncfusion.EJ2.AspNet.Core` package exposes them. Check with IntelliSense or the API reference before using them.

## Property Table

| Property | Type | Default | Values / Notes |
|----------|------|---------|----------------|
| `mode` | `EmptyPointMode` | `Gap` | `Gap`, `Zero`, `Drop`, `Average`. Applies to points whose **y** value is null, undefined or NaN. |
| `xValueMode` | `EmptyXValueMode` | `Gap` | `Gap`, `Drop`, `Show`. Applies to points whose **x** value is null or undefined. Category axis only. EJ2 36.1.1, verify against your package version. |
| `xValueText` | `string` | `""` | Axis label for null-x points. Used only when `xValueMode` is `Show`. EJ2 36.1.1, verify against your package version. |
| `fill` | `string` | `""` | Fill color of empty points. |
| `border` | `BorderModel` | color `""`, width `0` | Border of empty points (`<e-emptypointsettings-border>`). |

## mode: Points with an Empty y Value

| Value | Behaviour |
|-------|-----------|
| `Gap` (default) | The point is not drawn. The series breaks at that point. |
| `Zero` | The point is drawn with y = 0. |
| `Average` | The point is drawn with the average of the previous and next points. |
| `Drop` | The point is hidden and not joined to its neighbours. On a Category or DateTimeCategory axis the category can also be removed (see below). |

## Drop Mode on Category Axes

On a `Category` or `DateTimeCategory` x axis, `mode: Drop` works like this:

- The empty-y point is hidden and is not joined to its neighbours.
- A category is **removed** from the axis only when **every** visible series with `mode: Drop` on that axis is empty at that category. If one of those series has a valid value there, the category stays.
- After removal the remaining categories close up. No blank slot is left.
- Side-by-side Column, Bar, RangeColumn, StackingColumn and StackingBar: the remaining columns in a category close the gap and are centred on the category.
- A series that uses `Gap`, `Zero` or `Average` keeps its slot in the category.
- Category removal is not applied when the axis has `isIndexed="true"`, in Polar or Radar series, or in StockChart.
- Setting `mode` back to `Gap` and calling `dataBind()` restores the categories.

## xValueMode: Points with a Null x Value

> EJ2 36.1.1 property. Available only if your installed `Syncfusion.EJ2.AspNet.Core` package exposes it. Verify with IntelliSense or the API reference.

`xValueMode` works **only** when `primaryXAxis` has `valueType="@Syncfusion.EJ2.Charts.ValueType.Category"`.

| Value | Behaviour |
|-------|-----------|
| `Gap` (default) | One blank category slot is shared by all null-x points. The series breaks there and those points are not drawn. Same as earlier versions. |
| `Drop` | Null-x points are removed. No category slot is created. |
| `Show` | Null-x points are drawn with their y value in ONE category labelled with `xValueText`. All null-x points of the axis share it. |

Details for `Show`:

- An empty `xValueText` gives a blank axis label.
- The tooltip shows `xValueText` as the x value. A shared tooltip lists every null-x point in that category.
- The point aria-label and `${point.x}` in `accessibilityDescriptionFormat` use `xValueText`. If `xValueText` is empty they show `null`/`undefined`.

Interaction with `mode`:

- In `Gap` and `Drop`, `mode` does not apply to null-x points.
- In `Show`, a null-x point whose y is also empty follows `mode`. Its `xValueText` category is kept even with `mode: Drop`.

Other axes and chart types:

- On Double, DateTime, DateTimeCategory and Logarithmic axes, `xValueMode` and `xValueText` are ignored. The null-x point is skipped and the line stays continuous.
- Not supported in Polar, Radar, 3D Chart, AccumulationChart or StockChart, and not on technical indicators.
- No extra module is needed beyond the series type and the Category axis (both included with the tag helpers).

## Complete Sample (Mode Only)

This sample uses only `mode`, `fill` and `border`, which are on the published API page, so it compiles with current packages.

```csharp
// Pages/EmptyPoints.cshtml.cs
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc.RazorPages;

public class SalesInfo
{
    public string Month { get; set; }
    public double? Sales { get; set; }
}

public class EmptyPointsModel : PageModel
{
    public List<SalesInfo> SalesData { get; set; }

    public void OnGet()
    {
        SalesData = new List<SalesInfo>
        {
            new SalesInfo { Month = "Jan", Sales = 35 },
            new SalesInfo { Month = null,  Sales = 28 },
            new SalesInfo { Month = "Mar", Sales = 34 },
            new SalesInfo { Month = "Apr", Sales = null },
            new SalesInfo { Month = "May", Sales = 40 }
        };
    }
}
```

```cshtml
@page
@model EmptyPointsModel
@addTagHelper *, Syncfusion.EJ2

<ejs-chart id="emptyPointChart" title="Monthly Sales">
    <e-chart-primaryxaxis valueType="@Syncfusion.EJ2.Charts.ValueType.Category"></e-chart-primaryxaxis>
    <e-series-collection>
        <e-series dataSource="@Model.SalesData"
                  xName="Month"
                  yName="Sales"
                  name="Sales"
                  type="@Syncfusion.EJ2.Charts.ChartSeriesType.Column">
            <e-series-emptypointsettings mode="@Syncfusion.EJ2.Charts.EmptyPointMode.Drop" fill="#e6e6e6">
                <e-emptypointsettings-border color="#999999" width="1"></e-emptypointsettings-border>
            </e-series-emptypointsettings>
        </e-series>
    </e-series-collection>
</ejs-chart>

<ejs-scripts></ejs-scripts>
```

With an MVC controller, assign the same list to `ViewBag.SalesData` and use `dataSource="@ViewBag.SalesData"`.

## Variant with xValueMode and xValueText

> EJ2 36.1.1 property — available only if your installed Syncfusion.EJ2.AspNet.Core package exposes it; verify with IntelliSense/API reference.

Same PageModel as above. Only the settings tag changes:

```cshtml
@page
@model EmptyPointsModel
@addTagHelper *, Syncfusion.EJ2

<ejs-chart id="nullXChart" title="Monthly Sales">
    <e-chart-primaryxaxis valueType="@Syncfusion.EJ2.Charts.ValueType.Category"></e-chart-primaryxaxis>
    <e-chart-tooltipsettings enable="true"></e-chart-tooltipsettings>
    <e-series-collection>
        <e-series dataSource="@Model.SalesData"
                  xName="Month"
                  yName="Sales"
                  name="Sales"
                  type="@Syncfusion.EJ2.Charts.ChartSeriesType.Column">
            <e-series-emptypointsettings mode="@Syncfusion.EJ2.Charts.EmptyPointMode.Drop"
                                         xValueMode="@Syncfusion.EJ2.Charts.EmptyXValueMode.Show"
                                         xValueText="Unknown">
            </e-series-emptypointsettings>
        </e-series>
    </e-series-collection>
</ejs-chart>

<ejs-scripts></ejs-scripts>
```

If the build reports that `xValueMode` or `EmptyXValueMode` does not exist, your package does not expose these properties yet. Remove the two attributes and use the Mode-only sample.

For ASP.NET MVC (same caveat):

```csharp
.EmptyPointSettings(e => e.Mode(Syncfusion.EJ2.Charts.EmptyPointMode.Drop).XValueMode(Syncfusion.EJ2.Charts.EmptyXValueMode.Show).XValueText("Unknown"))
```

## Expected Output

Column series, Category axis, the sample data above:

| mode | xValueMode | xValueText | Axis labels | Columns |
|------|------------|------------|-------------|---------|
| Gap | Gap | – | Jan, (blank), Mar, Apr, May | Jan, Mar, May |
| Gap | Show | Unknown | Jan, Unknown, Mar, Apr, May | Jan, Unknown (28), Mar, May |
| Gap | Drop | – | Jan, Mar, Apr, May | Jan, Mar, May |
| Drop | Show | Unknown | Jan, Unknown, Mar, May | Jan, Unknown (28), Mar, May |

In the last row, `Apr` is removed because the only `Drop` series is empty there.

## Changing or Removing the Settings

- To change at runtime, update the series and call `dataBind()`. Categories are rebuilt:

```cshtml
<button id="dropBtn">Drop null x</button>
<script>
    document.getElementById('dropBtn').onclick = function () {
        var chart = document.getElementById('nullXChart').ej2_instances[0];
        chart.series[0].emptyPointSettings.xValueMode = 'Drop';
        chart.dataBind();
    };
</script>
```

- To restore removed categories, set `chart.series[0].emptyPointSettings.mode = 'Gap'` and call `chart.dataBind()`.
- To return to default behaviour, remove the `<e-series-emptypointsettings>` tag (mode `Gap`, xValueMode `Gap`).
- `addPoint` and `removePoint` work with null-x points.

## Common Mistakes

| Mistake | Fix |
|---------|-----|
| Putting `xValueMode` on the axis or on `<e-series>` | Put it on `<e-series-emptypointsettings>`. |
| Using `xValueMode` on a Double or DateTime axis | It only works with `ValueType.Category`. |
| Setting `xValueText` without `xValueMode` `Show` | `xValueText` is used only with `Show`. |
| Expecting `Drop` to remove a category while another `Drop` series has a value there | A category is removed only when every visible `Drop` series is empty there. |
| Expecting `Drop` category removal with `isIndexed="true"` | Not applied for indexed axes. |
| Using a non-nullable `double` for the y field | Use `double?` so `null` can be stored. |
| Using `xValueMode` in an accumulation chart | Not supported there. |

## API Links

- [ChartEmptyPointSettings (ASP.NET Core)](https://help.syncfusion.com/cr/aspnetcore-js2/Syncfusion.EJ2.Charts.ChartEmptyPointSettings.html)
- [EmptyPointMode (ASP.NET Core)](https://help.syncfusion.com/cr/aspnetcore-js2/Syncfusion.EJ2.Charts.EmptyPointMode.html)
- [emptyPointSettings model (EJ2)](https://ej2.syncfusion.com/documentation/api/chart/emptyPointSettingsModel/)
- [EmptyPointMode (EJ2)](https://ej2.syncfusion.com/documentation/api/chart/emptyPointMode/)
- [series emptyPointSettings (EJ2)](https://ej2.syncfusion.com/documentation/api/chart/seriesModel/#emptypointsettings)
- [axis valueType (EJ2)](https://ej2.syncfusion.com/documentation/api/chart/axisModel/#valuetype)
