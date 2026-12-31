# Status Bar — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Enable the Status Bar](#enable-the-status-bar)
- [Built-in Panels](#built-in-panels)
- [Selected Cell Aggregates](#selected-cell-aggregates)
- [Value Formatting](#value-formatting)
- [Custom Panel](#custom-panel)

## Overview

The Status Bar is an area at the bottom of the Grid that shows live grid information: row counts, the selected row count, and aggregates of selected cells. It also supports custom panels. It updates when data, filtering, or selection changes. Get a rendered panel at run time with `getStatusPanel(key)`.

## Enable the Status Bar

Set `enableStatusBar` to `true` and list the panels in `statusBarSettings.items`. In the ASP.NET Core samples, both are set in the `created` event through the Grid instance.

```cshtml
<ejs-grid id="Grid" dataSource="@(ViewBag.DataSource)" height="320" allowFiltering="true" allowSorting="true" allowSelection="true" created="created">
    <e-grid-filterSettings type="Excel"></e-grid-filterSettings>
    <e-grid-selectionsettings mode="Row" type="Multiple"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column field="BookingID" headerText="Booking ID" width="120" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="CustomerName" headerText="Customer Name" width="160"></e-grid-column>
        <e-grid-column field="PaymentAmount" headerText="Payment Amount" width="140" format="C2" textAlign="Right"></e-grid-column>
        <e-grid-column field="PaymentStatus" headerText="Payment Status" width="140"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function created() {
        var grid = document.getElementById("Grid").ej2_instances[0];
        grid.enableStatusBar = true;
        grid.statusBarSettings = {
            items: [
                { key: "filteredTotalRows", type: "TotalAndFilteredRowCount", position: "Right" },
                { key: "selectedCount", type: "SelectedRowCount", position: "Right" }
            ]
        };
        grid.dataBind();
    }
</script>
```

## Built-in Panels

Each item in `statusBarSettings.items` has these fields:

| Field | Description |
|---|---|
| `key` | Unique name. Use it with `getStatusPanel(key)`. |
| `type` | The panel type (table below), or `Custom`. |
| `position` | `Left`, `Center`, or `Right` section of the bar. |
| `statusPanelParams` | Extra settings: `aggregateFunctions`, `valueFormatter`, or `template`. |

| Type | Shows |
|---|---|
| `TotalRowCount` | Total rows in the Grid |
| `FilteredRowCount` | Rows after filtering |
| `TotalAndFilteredRowCount` | Both total and filtered counts |
| `SelectedRowCount` | Number of selected rows |
| `SelectedCellAggregates` | Aggregates of the selected numeric cells |

## Selected Cell Aggregates

The `SelectedCellAggregates` panel needs cell selection. Use `statusPanelParams.aggregateFunctions` to choose which aggregates to show: `Sum`, `Avg`, `Min`, `Max`, or `Count`. The values update as the selection changes.

```cshtml
<ejs-grid id="Grid" dataSource="@(ViewBag.DataSource)" height="320" allowSelection="true" created="created">
    <e-grid-selectionsettings mode="Cell" type="Multiple" cellSelectionMode="Box"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column field="ProductID" headerText="Product ID" width="120" textAlign="Right" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="PurchasePrice" headerText="Purchase Price" width="140" format="C2" textAlign="Right"></e-grid-column>
        <e-grid-column field="AvailableStock" headerText="Available Stock" width="150" textAlign="Right"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function created() {
        var grid = document.getElementById("Grid").ej2_instances[0];
        grid.enableStatusBar = true;
        grid.statusBarSettings = {
            items: [
                { key: "selectedAgg", type: "SelectedCellAggregates", position: "Center",
                  statusPanelParams: { aggregateFunctions: ["Avg", "Min", "Max"] } },
                { key: "totalRows", type: "TotalRowCount", position: "Right" }
            ]
        };
        grid.dataBind();
    }
</script>
```

## Value Formatting

Use `statusPanelParams.valueFormatter` to change how a panel shows its value, such as a locale string or a suffix. The function receives `params` and reads `params.value`.

```javascript
{
    key: "totalRows",
    type: "TotalRowCount",
    position: "Left",
    statusPanelParams: {
        valueFormatter: function (params) { return params.value.toLocaleString() + ' K'; }
    }
}
```

## Custom Panel

For application-specific information, add an item with `type: "Custom"` and a `statusPanelParams.template` function. The function receives a context object (for example `totalCount` and `selectedCount`) and returns a DOM element.

```javascript
grid.enableStatusBar = true;
grid.statusBarSettings = {
    items: [
        {
            key: "custom",
            type: "Custom",
            position: "Right",
            statusPanelParams: {
                template: function (context) {
                    var panel = document.createElement("div");
                    panel.textContent = "Total Data Count: " + context.totalCount;
                    return panel;
                }
            }
        },
        {
            key: "selectionCount",
            type: "Custom",
            position: "Center",
            statusPanelParams: {
                template: function (context) {
                    var panel = document.createElement("div");
                    panel.textContent = "Selected Rows: " + context.selectedCount;
                    return panel;
                }
            }
        }
    ]
};
grid.dataBind();
```
