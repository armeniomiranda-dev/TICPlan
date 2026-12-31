# Axis Break in ASP.NET Core Charts

Axis breaks collapse an unused or large empty range on an axis into a small visual gap. Use them when a few values are much larger than the rest, so smaller values stay readable on the same chart.

## Table of Contents

- [Tag Helpers and Properties](#tag-helpers-and-properties)
- [Basic Configuration](#basic-configuration)
- [Break Line Types](#break-line-types)
- [Appearance Customization](#appearance-customization)
- [Repeating Axis Breaks](#repeating-axis-breaks)
- [Best Practices](#best-practices)
- [Common Issues](#common-issues)

## Tag Helpers and Properties

Add an axis-break collection inside the axis tag:

| Axis | Collection tag | Item tag |
|---|---|---|
| Primary Y axis (`e-chart-primaryyaxis`) | `e-primaryyaxis-axisbreaks` | `e-primaryyaxis-axisbreak` |
| Primary X axis (`e-chart-primaryxaxis`) | `e-primaryxaxis-axisbreaks` | `e-primaryxaxis-axisbreak` |
| Secondary axis (`e-chart-axis`) | `e-axisbreaks` | `e-axisbreak` |

Each break item supports:

| Property | Type | Default | Description |
|---|---|---|---|
| `enable` | bool | `false` | Enables the break. When `false`, the range stays on the axis. |
| `start` | value | `null` | Start of the hidden range. |
| `end` | value | `null` | End of the hidden range. Must be greater than `start`. |
| `gap` | double | `10` | Width in pixels of the gap between the two axis segments. `0` joins the segments with only the marker lines. |
| `lineType` | `AxisBreakLineType` | `Wave` | Shape of the marker lines: `Wave`, `ZigZag`, `Curve`, or `None`. |
| `amplitude` | double | `4` | Height in pixels of a wave or zigzag. |
| `frequency` | double | `null` | Number of waves or zigzag peaks across the plot area. When `null`, one cycle per 20 px is used. |
| `fill` | string | `null` | Fill color of the gap, as a hex or rgba CSS color string. `null` or transparent removes the gap; when set, the fill is drawn above the series at `opacity`. |
| `opacity` | double | `0.9` | Opacity of the gap fill. Applies only when `fill` is set. |
| `border` | `ChartBorder` | `null` | Color and width of the marker lines. |
| `isRepeat` | bool | `false` | Repeats the break at a fixed interval. |
| `repeatEvery` | value | `null` | Interval between repeats in axis units. |
| `repeatUntil` | value | `null` | Value up to which the break repeats. |

Set `lineType` with the enum, for example `lineType="@Syncfusion.EJ2.Charts.AxisBreakLineType.Wave"`.

## Basic Configuration

Set `enable`, `start`, `end`, and `gap`.

**Index.cshtml**

```cshtml
<ejs-chart id="container" title="Axis Break">
    <e-chart-primaryxaxis valueType="Category" title="Month"></e-chart-primaryxaxis>
    <e-chart-primaryyaxis title="Sales" minimum="0" maximum="150" interval="20">
        <e-primaryyaxis-axisbreaks>
            <e-primaryyaxis-axisbreak enable="true" start="40" end="80" gap="12"></e-primaryyaxis-axisbreak>
        </e-primaryyaxis-axisbreaks>
    </e-chart-primaryyaxis>
    <e-chart-legendsettings visible="false"></e-chart-legendsettings>
    <e-chart-tooltipsettings enable="true"></e-chart-tooltipsettings>
    <e-series-collection>
        <e-series dataSource="ViewBag.dataSource" xName="month" yName="sales" name="Sales" fill="#4F46E5" type="@Syncfusion.EJ2.Charts.ChartSeriesType.Column"></e-series>
    </e-series-collection>
</ejs-chart>
```

**HomeController.cs**

```csharp
public IActionResult Index()
{
    List<SalesData> chartData = new List<SalesData>
    {
        new SalesData { month = "Jan", sales = 20 },
        new SalesData { month = "Feb", sales = 35 },
        new SalesData { month = "Mar", sales = 90 },
        new SalesData { month = "Apr", sales = 110 },
        new SalesData { month = "May", sales = 130 },
        new SalesData { month = "Jun", sales = 145 }
    };
    ViewBag.dataSource = chartData;
    return View();
}
public class SalesData
{
    public string month;
    public double sales;
}
```

The remaining examples show only the changed `e-chart-primaryyaxis` markup or controller code; the rest of the view and `SalesData` stay the same.

## Break Line Types

Use `lineType`, `amplitude`, and `frequency` to shape the marker lines.

```cshtml
<e-chart-primaryyaxis title="Sales" minimum="0" maximum="150" interval="20">
    <e-primaryyaxis-axisbreaks>
        <e-primaryyaxis-axisbreak enable="true" start="40" end="80" gap="12" lineType="@Syncfusion.EJ2.Charts.AxisBreakLineType.ZigZag" amplitude="6" frequency="10"></e-primaryyaxis-axisbreak>
    </e-primaryyaxis-axisbreaks>
</e-chart-primaryyaxis>
```

## Appearance Customization

Use `fill`, `opacity`, and `border`. `border` is a `ChartBorder` passed from the controller through `ViewBag`.

**Index.cshtml**

```cshtml
<e-chart-primaryyaxis title="Sales" minimum="0" maximum="150" interval="20">
    <e-primaryyaxis-axisbreaks>
        <e-primaryyaxis-axisbreak enable="true" start="40" end="80" gap="12" lineType="@Syncfusion.EJ2.Charts.AxisBreakLineType.Wave" fill="#FCE7F3" opacity="0.9" border="ViewBag.border"></e-primaryyaxis-axisbreak>
    </e-primaryyaxis-axisbreaks>
</e-chart-primaryyaxis>
```

**HomeController.cs** (add after `ViewBag.dataSource = chartData;`)

```csharp
ChartBorder border = new ChartBorder();
border.Color = "#FF4081";
border.Width = 2;
ViewBag.border = border;
```

## Repeating Axis Breaks

Use `isRepeat`, `repeatEvery`, and `repeatUntil` to repeat a break at a fixed interval. The example hides 30–40, 70–80, 110–120, and so on up to `repeatUntil`.

```cshtml
<e-chart-primaryyaxis title="Sales" minimum="0" maximum="150" interval="20">
    <e-primaryyaxis-axisbreaks>
        <e-primaryyaxis-axisbreak enable="true" start="30" end="40" gap="8" isRepeat="true" repeatEvery="40" repeatUntil="120"></e-primaryyaxis-axisbreak>
    </e-primaryyaxis-axisbreaks>
</e-chart-primaryyaxis>
```

## Best Practices

- Always set `enable="true"`; the default is `false`.
- Keep `end` greater than `start`, and keep the range inside the axis `minimum` and `maximum`.
- Set `fill` when readers should still see the content behind the gap; leave it unset to cut the range out cleanly.
- Pass a `ChartBorder` with an explicit `Color` when the theme's axis line color has low contrast with the `fill`.
- Break only ranges that hold no data points, so no values are hidden.

## Common Issues

| Symptom | Cause | Fix |
|---|---|---|
| No break appears | `enable` is `false`, or `start`/`end` is not set | Set `enable="true"` with `start` and `end`. |
| Break is ignored | `end` is not greater than `start` | Correct the values. |
| Border is not applied | `ViewBag.border` is not set in the controller | Create a `ChartBorder` and assign it to `ViewBag.border`. |
| Repeats do not appear | `isRepeat` is `false` or `repeatEvery` is not set | Set both. |

## See Also

- [Axes Configuration](axes-configuration.md)
