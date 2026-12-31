# Highlight Changes (Flash Cell) — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Flashing Cells](#enable-flashing-cells)
- [Customize Flash Settings](#customize-flash-settings)
- [Flash Cells Programmatically](#flash-cells-programmatically)
- [Customize Highlight Appearance](#customize-highlight-appearance)
- [Related APIs](#related-apis)

## When to Use This

- Show users which cell values just changed
- Real-time dashboards, financial apps, and monitoring screens with frequent updates

## Enable Flashing Cells

Set `enableHighlightOnDataChange="true"` to flash a cell briefly when its value changes. The grid flashes the cell after `setCellValue`, `setRowData`, and edit saves. The default is `false`. The `Highlight` module loads with the Grid, so no extra registration is needed.

The grid needs a primary key to find the row. Set `isPrimaryKey="true"` on one column.

```cshtml
<button class="e-btn" id="updatePrices">Update prices</button>
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableHighlightOnDataChange="true" height="300">
    <e-grid-columns>
        <e-grid-column field="Symbol" headerText="Symbol" width="110" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="Company" headerText="Company" width="180"></e-grid-column>
        <e-grid-column field="Price" headerText="Price" width="120" format="C2" textAlign="Right"></e-grid-column>
        <e-grid-column field="Volume" headerText="Volume" width="140" format="N0" textAlign="Right"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    document.getElementById('updatePrices').addEventListener('click', function () {
        var grid = document.getElementById('Grid').ej2_instances[0];
        ['AAPL', 'NVDA', 'TSLA'].forEach(function (symbol) {
            grid.setCellValue(symbol, 'Price', +(100 + Math.random() * 150).toFixed(2));
        });
    });
</script>
```

To skip flashing for one column, set `enableHighlightOnDataChange="false"` on that column.

## Customize Flash Settings

Use `e-grid-highlightsettings` to control how the flash looks.

| Property | Description |
|---|---|
| `color` | Highlight color. An empty value uses the theme color. |
| `flashDuration` | Milliseconds the highlight stays visible before it fades. Default `500`. |
| `fadeDuration` | Milliseconds the highlight takes to fade out. Default `1000`. |

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableHighlightOnDataChange="true" height="300">
    <e-grid-highlightsettings color="#ffb347" flashDuration="500" fadeDuration="1000"></e-grid-highlightsettings>
    <e-grid-columns>
        <e-grid-column field="Symbol" headerText="Symbol" width="110" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="Price" headerText="Price" width="120" format="C2" textAlign="Right"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

You can change the values at run time, for example `grid.highlightSettings.color = '#ff0000';`.

## Flash Cells Programmatically

Call `flashCells` to flash cells without a data change. It works even when `enableHighlightOnDataChange` is `false`. Options:

- `rowNodes`: row indexes, row elements, row objects, or row data. Omit it to flash all rows.
- `columns`: field names of the columns to flash. Omit it to flash all columns.
- `highlightSettings`: flash settings for this call only. They override the grid settings.

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.flashCells({ rowNodes: grid.getSelectedRowIndexes() });          // selected rows
grid.flashCells({ columns: ['Exposure'] });                          // one column
grid.flashCells({ rowNodes: [0, 2], columns: ['Rating', 'Exposure'] }); // specific cells
```

## Customize Highlight Appearance

The grid adds the `e-grid-cell-changed` class to a flashed cell and `e-grid-row-changed` to a flashed row. It also sets CSS variables on the cell. Override them in CSS.

| CSS variable | Description |
|---|---|
| `--e-grid-change-highlight-color` | Highlight color of the changed cell |
| `--e-grid-highlight-flash-duration` | Time the highlight stays visible before fading |
| `--e-grid-highlight-fade-duration` | Time the highlight takes to fade out |

```html
<style>
    #Grid {
        --e-grid-change-highlight-color: #0b6e4f;
        --e-grid-highlight-flash-duration: 800ms;
        --e-grid-highlight-fade-duration: 1500ms;
    }
    #Grid td.e-grid-cell-changed { font-weight: 600; }
</style>
```

## Related APIs

| API | Description |
|---|---|
| `enableHighlightOnDataChange` | Grid or column property that turns flashing on. Default `false` on the grid. |
| `highlightSettings` | Color, flash duration, and fade duration. |
| `isPrimaryKey` | Column the grid uses to find the changed row. |
| `flashCells` | Flashes rows, columns, or cells without a data change. |
| `setCellValue` | Updates one cell by primary key value and field name. The cell flashes. |
| `setRowData` | Updates a row by primary key value. Changed cells flash. |
