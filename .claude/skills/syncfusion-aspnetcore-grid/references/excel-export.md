# Excel Export — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Excel Export](#enable-excel-export)
- [Export Options](#export-options)
- [Export with Templates](#export-with-templates)
- [Server-Side Excel Export](#server-side-excel-export)
- [Multiple Grids Export](#multiple-grids-export)
- [Customizing Export Data](#customizing-export-data)
- [CSV Export](#csv-export)
- [Show Spinner While Exporting](#show-spinner-while-exporting)
- [Cell and Row Spanning](#cell-and-row-spanning)
- [Merge Duplicate Cells](#merge-duplicate-cells)
- [Export a Hierarchy Grid](#export-a-hierarchy-grid)

## When to Use This

- Export grid data to Excel format
- Include formatting and styles in exports
- Export templates and calculated columns
- Perform server-side export operations
- Export multiple grids to single file

---

## Enable Excel Export

Add `allowExcelExport="true"` and include `ExcelExport` in the toolbar. Trigger via `toolbarClick`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          allowExcelExport="true"
          toolbar="@(new List<string>() { "ExcelExport" })"
          toolbarClick="toolbarClickFn">
```

```javascript
function toolbarClickFn(args) {
    if (args.item.id === 'Grid_excelexport') {
        document.getElementById('Grid').ej2_instances[0].excelExport();
    }
}
```

## Export Options

Pass an `ExcelExportProperties` object to customize the export:

```javascript
var exportProperties = {
    fileName: 'OrderData.xlsx',
    dataSource: customData,         // export custom data
    includeHiddenColumn: true,      // include hidden columns
    exportType: 'CurrentPage',      // 'CurrentPage' or 'AllPages'
    theme: {
        header: { fontName: 'Segoe UI', fontSize: 12, bold: true, fontColor: '#ffffff', backColor: '#0070c0' },
        record: { fontName: 'Segoe UI', fontSize: 11 },
        caption: { fontName: 'Segoe UI', fontSize: 11, bold: true }
    }
};
grid.excelExport(exportProperties);
```

**Common properties:**
| Property | Type | Description |
|---|---|---|
| `fileName` | string | Output file name |
| `includeHiddenColumn` | boolean | Include hidden columns |
| `exportType` | string | `AllPages` or `CurrentPage` |
| `theme` | object | Header/content/caption cell styles |
| `header` | object | Custom header rows at top |
| `footer` | object | Custom footer rows at bottom |
| `dataSource` | array | Override exported data |

## Export with Templates

Export columns that use templates or custom rendering by handling `excelQueryCellInfo`:

```javascript
function excelQueryCellInfo(args) {
    if (args.column.field === 'EmployeeImage') {
        args.image = { base64: args.data['Base64'], height: 75, width: 75 };
    }
}
```

## Server-Side Excel Export

For large datasets, export on the server using Syncfusion's XlsIO library:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="400px" toolbarClick="toolbarClick" toolbar=@(new List<string>() { "ExcelExport" })>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="100" textAlign="Right"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="CustomerID" width="100"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

```javascript
    function toolbarClick(args) {
        var grid = document.getElementById("grid").ej2_instances[0];
        grid.serverExcelExport("/Home/ExcelExport");
    }
```

Server controller:
```csharp
public IActionResult ExcelExport(string gridModel)
{
    GridExcelExport exp = new GridExcelExport();
    Grid gridProperty = ConvertGridObject(gridModel);
    return exp.ExcelExport<OrdersDetails>(gridProperty, OrdersDetails.GetAllRecords());
}
```

## Multiple Grids Export

List the grid IDs in `exportGrids` on the grid that starts the export. Pass `multipleExport` in the export properties and set the second argument of `excelExport` to `true`:

```cshtml
@{
    string[] exportGrids = { "firstGrid", "secondGrid" };
}
<ejs-grid id="firstGrid" dataSource="@ViewBag.firstGridData" allowExcelExport="true" exportGrids="exportGrids"
          toolbarClick="toolbarClick" toolbar="@(new List<string>() {"ExcelExport"})">
    /* columns */
</ejs-grid>
<ejs-grid id="secondGrid" dataSource="@ViewBag.secondGridData" allowExcelExport="true">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    var firstGrid = document.getElementById("firstGrid").ej2_instances[0];
    if (args.item.id === 'firstGrid_excelexport') {
        let props = { multipleExport: { type: 'NewSheet' } };  // one sheet per grid
        firstGrid.excelExport(props, true);
    }
}
```

To place the grids on one sheet, use `multipleExport: { type: 'AppendToSheet', blankRows: 2 }`. `blankRows` is the number of empty rows between grids and defaults to 5.

> The staging page is inconsistent. Its prose names `AppendToSheet` (same sheet) and `NewPage` (new sheet), but its same-sheet sample uses `AppendToPage` and its new-sheet sample uses `NewSheet`. `AppendToPage` and `NewPage` are the PDF export values (see [pdf-export.md](pdf-export.md)), so they look like copy-paste errors. This file uses `AppendToSheet` and `NewSheet`. Test them against your installed version.

Multiple grid export is not supported with server-side export.

## Customizing Export Data

Override which data gets exported using `dataSource` in export properties:

```javascript
var exportProps = {
    dataSource: customFilteredData
};
grid.excelExport(exportProps);
```


## CSV Export

Use the same `allowExcelExport="true"` setting. Add `CsvExport` to the toolbar and call `csvExport()`:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowExcelExport="true"
          toolbarClick="toolbarClick" toolbar="@(new List<string>() { "ExcelExport", "CsvExport" })">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    var grid = document.getElementById("grid").ej2_instances[0];
    args.item.id === 'grid_excelexport' ? grid.excelExport() : grid.csvExport();
}
```

CSV is plain text. It does not support cell rotation, fonts, colors, column or row spanning, or formulas.

## Show Spinner While Exporting

Call `showSpinner()` in `toolbarClick` before the export. Call `hideSpinner()` in the `excelExportComplete` event:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowExcelExport="true"
          toolbarClick="toolbarClick" excelExportComplete="excelExportComplete"
          toolbar="@(new List<string>() {"ExcelExport"})">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    var grid = document.getElementById("grid").ej2_instances[0];
    if (args.item.id === 'grid_excelexport') {
        grid.showSpinner();
        grid.excelExport();
    }
}
function excelExportComplete(args) {
    document.getElementById("grid").ej2_instances[0].hideSpinner();
}
```

## Cell and Row Spanning

Set `rowSpan` and `colSpan` in `queryCellInfo` for the grid view. Repeat them in `excelQueryCellInfo` for the export. In the export event, `rowSpan` goes on `args.cell`, while `colSpan` goes on `args`:

```javascript
function queryCellInfo(args) {
    if (args.data.OrderID === 10248 && args.column.field === 'CustomerID') args.rowSpan = 2;
    if (args.data.OrderID === 10250 && args.column.field === 'CustomerID') args.colSpan = 2;
}
function excelQueryCellInfo(args) {
    if (args.data.OrderID === 10248 && args.column.field === 'CustomerID') args.cell.rowSpan = 2;
    if (args.data.OrderID === 10250 && args.column.field === 'CustomerID') args.colSpan = 2;
}
```

Wire both with `queryCellInfo="queryCellInfo" excelQueryCellInfo="excelQueryCellInfo"` on `<ejs-grid>`. The `updateCell` method does not support spanning.

## Merge Duplicate Cells

To merge equal values in a column in the export, track the first cell of each run in `excelQueryCellInfo` and set its `rowSpan` when the value changes. Reset the counters in `excelExportComplete`. This example merges `OrderID`:

```javascript
var gridcells, currentOrderID = null, rowspanCount = 1;
function excelQueryCellInfo(args) {
    if (args.column.field !== 'OrderID') return;
    if (!currentOrderID) {
        currentOrderID = args.data["OrderID"];
        gridcells = args.cell;
    } else if (currentOrderID == args.data["OrderID"]) {
        rowspanCount++;
    } else {
        gridcells.rowSpan = rowspanCount;
        currentOrderID = args.data["OrderID"];
        gridcells = args.cell;
        rowspanCount = 1;
    }
}
function excelExportComplete(args) {
    currentOrderID = null; gridcells = null; rowspanCount = 1;
}
```

To merge the same cells in the grid view, the docs use the `dataBound` event to hide repeated cells (`e-hide`) and set the `rowSpan` attribute on the first cell. See the Excel exporting page for the full `dataBound` code.

## Export a Hierarchy Grid

Set `hierarchyExportMode` in the export properties:

| Mode | Behavior |
|---|---|
| `Expanded` | Exports the parent grid with expanded child grids. |
| `All` | Exports the parent grid with all child grids. |
| `None` | Exports only the parent grid. |

```cshtml
@{
    var ChildGrid = new Syncfusion.EJ2.Grids.Grid() {
        DataSource = (IEnumerable<object>)ViewBag.DataSource,
        QueryString = "EmployeeID",
        Columns = new List<Syncfusion.EJ2.Grids.GridColumn> {
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="OrderID", HeaderText="Order ID", Width="120" },
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="ShipCity", HeaderText="Ship City", Width="120" }
        }
    };
}
<ejs-grid id="hierarchyExport" dataSource="@ViewBag.employeeDataSource" allowExcelExport="true" childGrid="ChildGrid"
          toolbar="@(new List<string>() {"ExcelExport"})" toolbarClick="toolbarClick">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    var grid = document.getElementById("hierarchyExport").ej2_instances[0];
    if (args.item.id === 'hierarchyExport_excelexport') {
        grid.excelExport({ hierarchyExportMode: "All" });
    }
}
```

To format child grid columns before export, handle `exportDetailDataBound`. For example, `args.childGrid.columns[2].format = { type: 'date', format: 'dd\\/MM\\/yyyy' };`.

Excel allows seven nested outline levels. Deeper grids export without the outline.
