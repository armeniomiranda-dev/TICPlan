# PDF Export — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable PDF Export](#enable-pdf-export)
- [Export Options](#export-options)
- [Adding Header and Footer](#adding-header-and-footer)
- [Export with Templates](#export-with-templates)
- [Server-Side PDF Export](#server-side-pdf-export)
- [Multiple Grids Export](#multiple-grids-export)
- [Show Spinner While Exporting](#show-spinner-while-exporting)
- [Custom Aggregates](#custom-aggregates)
- [Cell and Row Spanning](#cell-and-row-spanning)
- [Merge Duplicate Cells](#merge-duplicate-cells)
- [Export a Hierarchy Grid](#export-a-hierarchy-grid)

## When to Use This

- Export grid to PDF format
- Add custom headers and footers
- Include templates in PDF export
- Generate professional PDF reports
- Export multiple grids to single document

---

## Enable PDF Export

Add `allowPdfExport="true"` and include `PdfExport` in the toolbar. Trigger via `toolbarClick`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
    allowPdfExport="true"
    toolbar="@(new List<string>() { "PdfExport" })"
    toolbarClick="toolbarClickFn">
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

```javascript
function toolbarClickFn(args) {
    if (args.item.id === 'Grid_pdfexport') {
        document.getElementById('Grid').ej2_instances[0].pdfExport();
    }
}
```

---

## Export Options

Pass a `PdfExportProperties` object to customize the export:

```javascript
var exportProps = {
    fileName: 'Orders.pdf',
    pageSize: 'Letter',         // 'Letter', 'A3', 'A4', 'A5', 'Legal', etc.
    pageOrientation: 'Landscape', // 'Portrait' or 'Landscape'
    includeHiddenColumn: true,
    exportType: 'CurrentPage'
};
grid.pdfExport(exportProps);
```

**Common properties:**
| Property | Type | Description |
|---|---|---|
| `fileName` | string | Output file name |
| `pageSize` | string | Paper size (A4, Letter, Legal…) |
| `pageOrientation` | string | `Portrait` or `Landscape` |
| `includeHiddenColumn` | boolean | Include hidden columns |
| `exportType` | string | `AllPages` or `CurrentPage` |
| `theme` | object | Font styles for header/content/caption |
| `header` | object | Custom header section |
| `footer` | object | Custom footer section |
| `dataSource` | array | Override exported data |

---

## Adding Header and Footer

Add custom header and footer content to the PDF using `header` and `footer` properties:

```javascript
var exportProps = {
    header: {
        fromTop: 0,
        height: 130,
        contents: [
            { type: 'Text', value: 'Order Report', position: { x: 0, y: 50 }, style: { textBrushColor: '#000000', fontSize: 20 } },
            { type: 'Image', src: imageBase64, position: { x: 40, y: 10 }, size: { height: 100, width: 250 } }
        ]
    },
    footer: {
        fromBottom: 160,
        height: 150,
        contents: [
            { type: 'PageNumber', pageNumberType: 'Arabic', format: 'Page {$current} of {$total}', position: { x: 0, y: 25 }, style: { textBrushColor: '#02007a', fontSize: 15 } }
        ]
    }
};
grid.pdfExport(exportProps);
```

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPdfExport="true" toolbarClick="toolbarClick" toolbar="@(new List<string>() {"PdfExport"})" allowPaging="true" height="220px">
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

---

## Export with Templates

Export columns with custom templates or images by handling `pdfQueryCellInfo`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPdfExport="true" toolbar="@(new List<string>() {"PdfExport"})"
    toolbarClick="toolbarClick" pdfQueryCellInfo="pdfQueryCellInfo"> 
    <e-grid-columns>
        <e-grid-column headerText="Employee Image" textAlign="Center" template="#imageTemplate" width="150"></e-grid-column>  
    </e-grid-columns> 
</ejs-grid>

<script type="text/x-template" id="imageTemplate">
    <div class="image">
        <img src="data:image/jpeg;base64,${EmployeeImage}" alt="${EmployeeID}" />
    </div>
</script>
```

```javascript
function pdfQueryCellInfo(args) {
    if (args.column.field === 'EmployeeImage') {
        args.image = { base64: args.data['Base64'], height: 75, width: 75 };
    }
}
function toolbarClick(args) {
    if (args['item'].id === 'Grid_pdfexport') {
        this.pdfExport();
    }
}
```

---

## Server-Side PDF Export

For large datasets, export on the server using Syncfusion's PDF library:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="400" toolbarClick="toolbarClick" toolbar=@(new List<string>() { "PdfExport" })>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    var grid = document.getElementById("Grid").ej2_instances[0];
    grid.serverPdfExport("/Home/PdfExport");
}
```

Server controller:
```csharp
public IActionResult PdfExport(string gridModel)
{
    GridPdfExport exp = new GridPdfExport();
    Grid gridProperty = ConvertGridObject(gridModel);
    return exp.PdfExport<OrdersDetails>(gridProperty, OrdersDetails.GetAllRecords());
}
```

---

## Multiple Grids Export

List the grid IDs in `exportGrids` on the grid that starts the export. Pass `multipleExport` in the export properties and set the second argument of `pdfExport` to `true`:

```cshtml
@{
    string[] exportGrids = { "FirstGrid", "SecondGrid" };
}
<ejs-grid id="FirstGrid" dataSource="@ViewBag.FirstGridData" allowPdfExport="true" exportGrids="exportGrids"
          toolbarClick="toolbarClick" toolbar="@(new List<string>() {"PdfExport"})">
    /* columns */
</ejs-grid>
<ejs-grid id="SecondGrid" dataSource="@ViewBag.SecondGridData" allowPdfExport="true">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    var firstGrid = document.getElementById("FirstGrid").ej2_instances[0];
    if (args.item.id === 'FirstGrid_pdfexport') {
        // same page: { type: 'AppendToPage', blankSpace: 10 }; separate pages: { type: 'NewPage' }
        firstGrid.pdfExport({ multipleExport: { type: 'AppendToPage', blankSpace: 10 } }, true);
    }
}
```

`blankSpace` sets the gap between grids on the same page. Multiple grid export is not supported with server-side export.

---

## Show Spinner While Exporting

Call `showSpinner()` in `toolbarClick` before the export. Call `hideSpinner()` in the `pdfExportComplete` event:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPdfExport="true"
          toolbarClick="toolbarClick" pdfExportComplete="pdfExportComplete"
          toolbar="@(new List<string>() {"PdfExport"})">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    let grid = document.getElementById("Grid").ej2_instances[0];
    if (args.item.id === 'Grid_pdfexport') {
        grid.showSpinner();
        grid.pdfExport();
    }
}
function pdfExportComplete(args) {
    document.getElementById("Grid").ej2_instances[0].hideSpinner();
}
```

---

## Custom Aggregates

Set the aggregate `type` to `Custom` and name a function in `customAggregate`. The footer shows the result through `${Custom}`. The function receives the data, which may carry a `result` property:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPdfExport="true"
          toolbarClick="toolbarClick" toolbar="@(new List<string> { "PdfExport" })">
    <e-grid-columns>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="100"></e-grid-column>
    </e-grid-columns>
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column columnName="ShipCountry" type="Custom"
                    footerTemplate="Brazil Count:${Custom}" customAggregate="@("customAggregateFn")"></e-aggregate-column>
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
</ejs-grid>
```

```javascript
function customAggregateFn(data) {
    let rows = data.result ? data.result : data;
    return rows.filter(item => item['ShipCountry'] === 'Brazil').length;
}
```

---

## Cell and Row Spanning

Set `rowSpan` and `colSpan` in `queryCellInfo` for the grid view. Repeat them in `pdfQueryCellInfo` for the export. In the export event, `rowSpan` goes on `args.cell`, while `colSpan` goes on `args`:

```javascript
function queryCellInfo(args) {
    if (args.data.OrderID === 10248 && args.column.field === 'CustomerID') args.rowSpan = 2;
    if (args.data.OrderID === 10250 && args.column.field === 'CustomerID') args.colSpan = 2;
}
function pdfQueryCellInfo(args) {
    if (args.data.OrderID === 10248 && args.column.field === 'CustomerID') args.cell.rowSpan = 2;
    if (args.data.OrderID === 10250 && args.column.field === 'CustomerID') args.colSpan = 2;
}
```

Wire both with `queryCellInfo="queryCellInfo" pdfQueryCellInfo="pdfQueryCellInfo"` on `<ejs-grid>`. The `updateCell` method does not support spanning.

---

## Merge Duplicate Cells

To merge equal values in a column in the export, track the first cell of each run in `pdfQueryCellInfo` and set its `rowSpan` when the value changes. Reset the counters in `pdfExportComplete`. This example merges `OrderID`:

```javascript
let currentCell, currentOrderID = null, cellIndexCount = 1;
function pdfQueryCellInfo(args) {
    if (args.column.field !== 'OrderID') return;
    if (!currentOrderID) {
        currentOrderID = args.data["OrderID"];
        currentCell = args.cell;
    } else if (currentOrderID == args.data["OrderID"]) {
        cellIndexCount++;
    } else {
        currentCell.rowSpan = cellIndexCount;
        currentOrderID = args.data["OrderID"];
        currentCell = args.cell;
        cellIndexCount = 1;
    }
}
function pdfExportComplete(args) {
    currentOrderID = null; currentCell = null; cellIndexCount = 1;
}
```

To merge the same cells in the grid view, the docs use the `dataBound` event to hide repeated cells (`e-hide`) and set the `rowSpan` attribute on the first cell. See the PDF export page for the full `dataBound` code.

---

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
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="OrderID", HeaderText="Order ID", Width="90" },
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="ShipCity", HeaderText="Ship City", Width="100" }
        }
    };
}
<ejs-grid id="HierarchyExport" dataSource="@ViewBag.EmpDataSource" allowPdfExport="true" childGrid="ChildGrid"
          toolbar="@(new List<string>() {"PdfExport"})" toolbarClick="toolbarClick">
    /* columns */
</ejs-grid>
```

```javascript
function toolbarClick(args) {
    if (args.item.id === 'HierarchyExport_pdfexport') {
        let grid = document.getElementById("HierarchyExport").ej2_instances[0];
        grid.pdfExport({ hierarchyExportMode: "All" });
    }
}
```

To format child grid columns before export, handle `exportDetailDataBound`. For example, `args.childGrid.columns[2].format = { type: 'date', format: 'dd\\/MM\\/yyyy' };`.
