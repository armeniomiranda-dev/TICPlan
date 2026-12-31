# Smart Labels Reference (ASP.NET Core Chart)

This reference covers the settings, placement rules, and examples for Smart Labels.

## Table of Contents

- [How Relocation Works](#how-relocation-works)
- [How Placement Works](#how-placement-works)
- [Chart Setting](#chart-setting)
- [Series Label Settings](#series-label-settings)
- [smartLabelSettings Reference](#smartlabelsettings-reference)
- [Range Series](#range-series)
- [Stacking, Polar and Accumulation Charts](#stacking-polar-and-accumulation-charts)
- [Examples](#examples)

## How Relocation Works

The series type decides which setting relocates its labels.

| Series | Setting that relocates labels | Result |
|--------|-------------------------------|--------|
| `StackingColumn`, `StackingColumn100`, `StackingBar`, `StackingBar100` | `labelIntersectAction` set to `RelocateVertically` or `RelocateHorizontally`. `enableSmartLabels` is not required. | Overlapping labels move in the chosen direction. |
| Other cartesian series | `enableSmartLabels` set to `true` on the chart. | The chart searches for a free position around the point, whatever the `labelIntersectAction` value. |

- On the four stacking types, `enableSmartLabels: true` also relocates overlapping labels. They move horizontally unless `labelIntersectAction` is `RelocateVertically`.
- On other series, `RelocateVertically` and `RelocateHorizontally` do not move labels unless `enableSmartLabels` is `true`.
- `enableSmartLabels` requires version 35.2.12 or later. Relocation on the stacking types requires 35.1.37 or later.

## How Placement Works

These rules apply to series other than the four stacking types when `enableSmartLabels` is `true`.

1. The label draws at its default position when that space is free.
2. If the space is taken, the chart tries the Top, Bottom, Left, Right, Outer, and Inner positions. Each try uses a larger offset.
3. A moved label gets a connector line when the gap to its point is more than 12 px.
4. A label with a background or border colour is drawn as a shape with 4 px of padding.
5. A label with no free position is not drawn.
6. `seriesOverlapAction: Hide` removes any label that overlaps a series element. The column or bar of the label's own point is not counted.

## Chart Setting

| Property | Type | Default | Notes |
|----------|------|---------|-------|
| `enableSmartLabels` | boolean | `false` | Enables collision avoidance for cartesian series labels |

## Series Label Settings

Nest the label tags under the series:

`<e-series>` → `<e-series-marker>` → `<e-series-datalabel>` → `<e-smartlabelsettings>`

| Property | Type | Default | Notes |
|----------|------|---------|-------|
| `visible` | boolean | `false` | Shows the labels |
| `labelIntersectAction` | `DataLabelIntersectAction` | `Hide` | `None`, `Hide`, `Rotate90`, `RelocateVertically`, `RelocateHorizontally` |
| `smartLabelSettings` | object | see below | Smart label styling and behaviour |

## smartLabelSettings Reference

| Property | Type | Default | Notes |
|----------|------|---------|-------|
| `background` | string | `null` | Fill colour of the label shape |
| `border.color` | string | not set | Border colour |
| `border.width` | number | `1` | Border width in px |
| `connectorLineStyle.color` | string | not set | Use `transparent` to hide the connector |
| `connectorLineStyle.width` | number | not set | Use `0` to hide the connector |
| `connectorLineStyle.dashArray` | string | not set | Dash pattern of the connector |
| `pointerShape` | `RelocatePointerShape` | `Arrow` | `Arrow` or `None` |
| `offset` | number | `0.5` | Range 0 to 1. Documented for `RelocateVertically` |
| `seriesOverlapAction` | `SeriesOverlapAction` | `None` | `None` or `Hide` |

## Range Series

These series place the upper label above the range and the lower label below it:

- `RangeArea`
- `SplineRangeArea`
- `RangeStepArea`
- `RangeColumn`

On an inverted axis, above and below swap.

## Stacking, Polar and Accumulation Charts

- `StackingColumn`, `StackingColumn100`, `StackingBar`, `StackingBar100`: use `labelIntersectAction` to relocate their labels. See [How Relocation Works](#how-relocation-works).
- `PolarRadar` charts do not relocate labels.

Accumulation charts (pie, funnel, pyramid) have their own `enableSmartLabels`, which defaults to `true` there. That behaviour is documented in the accumulation chart skill.

## Examples

### Hide labels that overlap other series

```cshtml
<ejs-chart id="overlapChart" enableSmartLabels="true" width="100%" height="420px">
    <e-chart-primaryxaxis valueType="@Syncfusion.EJ2.Charts.ValueType.Category">
    </e-chart-primaryxaxis>
    <e-series-collection>
        <e-series dataSource="@ViewBag.Data" type="@Syncfusion.EJ2.Charts.ChartSeriesType.Line"
                  xName="Month" yName="Revenue">
            <e-series-marker>
                <e-series-datalabel visible="true">
                    <e-smartlabelsettings seriesOverlapAction="@Syncfusion.EJ2.Charts.SeriesOverlapAction.Hide">
                    </e-smartlabelsettings>
                </e-series-datalabel>
            </e-series-marker>
        </e-series>
    </e-series-collection>
</ejs-chart>
```

### Style the label shape and hide the connector

```cshtml
<e-series-marker>
    <e-series-datalabel visible="true">
        <e-smartlabelsettings background="#FFFFFF"
                              pointerShape="@Syncfusion.EJ2.Charts.RelocatePointerShape.None"
                              seriesOverlapAction="@Syncfusion.EJ2.Charts.SeriesOverlapAction.Hide">
            <e-smartlabelsettings-border color="#CCCCCC" width="1"></e-smartlabelsettings-border>
            <e-smartlabelsettings-connectorlinestyle color="transparent" width="0"></e-smartlabelsettings-connectorlinestyle>
        </e-smartlabelsettings>
    </e-series-datalabel>
</e-series-marker>
```
