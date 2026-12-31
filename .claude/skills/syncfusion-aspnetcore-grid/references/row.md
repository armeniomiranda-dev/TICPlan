# Row Features — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Row Template](#row-template)
- [Detail Template](#detail-template)
- [Row Drag and Drop](#row-drag-and-drop)
- [Row Spanning](#row-spanning)
- [Row Pinning (Sticky Rows)](#row-pinning-sticky-rows)
- [Row Height](#row-height)
- [Full-Width Rows](#full-width-rows)
- [Row Styles](#row-styles)
- [Row Hover](#row-hover)
- [Empty Record Mode](#empty-record-mode)
- [Row Number](#row-number)
- [Add a Row Programmatically](#add-a-row-programmatically)
- [Show or Hide a Row](#show-or-hide-a-row)
- [Get Row Data and Elements](#get-row-data-and-elements)

## When to Use This

- Customize row appearance and layout
- Create row detail templates
- Implement row drag and drop
- Span rows across columns
- Pin or sticky rows to top

---

## Row Template

Replace the default row rendering with a custom HTML template using `rowTemplate`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.EmployeeDataSource" height="335" width="auto" rowTemplate="#rowtemplate">
    <e-grid-columns>
        <e-grid-column headerText="Employee Image" width="150" textAlign="Center" field= 'OrderID'> </e-grid-column>
        <e-grid-column headerText="Employee Details" width="300" field="EmployeeID" textAlign="Left"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script id="rowtemplate" type="text/x-template">
    <tr>
        <td class="photo">
            <img src="/images/${EmployeeID}.png" alt="${EmployeeID}" />
        </td>
        <td class="details">
            <table class="cardtable" cellpadding="3" cellspacing="2">
                <colgroup>
                    <col width="50%">
                    <col width="50%">
                </colgroup>
                <tbody>
                    <tr>
                        <td class="cardheader">First Name </td>
                        <td>${FirstName} </td>
                    </tr>
                    <tr>
                        <td class="cardheader">Last Name</td>
                        <td>${LastName} </td>
                    </tr>
                    <tr>
                        <td class="cardheader">Title</td>
                        <td>${Title}</td>
                    </tr>
                </tbody>
            </table>
        </td>
     </tr>
</script>
```

The template receives the row's data object. Access fields with `${OrderID}`, `${CustomerID}`, etc. (using template literals in the script template).

> When using `rowTemplate`, built-in features like sorting, filtering, and editing work only when explicitly handled.

---

## Detail Template

Show expandable child content below each row using `detailTemplate`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.EmployeeDataSource" detailTemplate="#detailtemplate" width='auto'> 
    <e-grid-columns> 
        <e-grid-column field="FirstName" headerText="First Name" width="140"></e-grid-column> 
        <e-grid-column field="LastName" headerText="Last Name" width="140"></e-grid-column>
    </e-grid-columns> 
</ejs-grid>

<script type="text/x-template" id="detailtemplate">
    <table class="detailtable" width="100%">
        <colgroup>
            <col width="35%" />
            <col width="35%" />
        </colgroup>
        <tbody>
            <tr>
                <td rowspan="4" style="text-align: center;">
                    <img class='photo' src="images/${EmployeeID}.png" alt="${EmployeeID}" />
                </td>
                <td>
                    <span style="font-weight: 500;">First Name: </span> ${FirstName}
                </td>
                <td>
                    <span style="font-weight: 500;">Postal Code: </span> ${PostalCode}
                </td>
            </tr>
            <tr>
                <td>
                    <span style="font-weight: 500;">Last Name: </span> ${LastName}
                </td>
                <td>
                    <span style="font-weight: 500;">City: </span> ${City}
                </td>
            </tr>
        </tbody>
    </table>
</script>
```

The detail template receives the row data. Use it to render nested grids, charts, or custom HTML per row.

Control expand/collapse programmatically:
```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.detailRowModule.expand(2);   // expand row at index 2
grid.detailRowModule.collapse(2); // collapse row at index 2
grid.detailRowModule.expandAll();
grid.detailRowModule.collapseAll();
```

---

## Row Drag and Drop

Allow users to reorder rows by dragging. Enable with `allowRowDragAndDrop="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowRowDragAndDrop="true">
    <e-grid-rowdropsettings targetID="DestGrid"></e-grid-rowdropsettings>
    <e-grid-selectionsettings type="Multiple"></e-grid-selectionsettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

To drag rows between two grids, set `targetID` to the destination grid's ID. Listen to `rowDrop` event to handle the result.

---

## Row Spanning

Merge cells vertically across rows using `queryCellInfo` event:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" queryCellInfo="queryCellEvent" gridLines="Both" allowTextWrap="true" width="auto">
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

```javascript
function queryCellInfo(args) {
    // Example: span first column for rows 0-2
    if (args.column.field === 'City') {
        args.rowSpan = 2;
    }
}
```

---

## Row Pinning (Sticky Rows)

Pin the top rows so they stay visible while the grid scrolls vertically. Set the `frozenRows` property on `<ejs-grid>`. The value `2` freezes the first two rows:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" frozenRows="2" height="400">
```

Change it at run time with `grid.frozenRows = 3;`. You can use `frozenRows` together with `frozenColumns`.

Change the frozen row line colour with CSS:

```css
.e-grid .e-frozenrow-border {
    background-color: rgb(5, 114, 47);
}
```

Limitations: frozen rows do not work with autofill. A validation message in a frozen part of the table blocks scrolling until you clear it. For the renamed row and cell methods, see [frozen.md](frozen.md).

---

## Row Height

Set a uniform row height with `rowHeight`. It applies to all rows, including header and footer rows, and not to single cells:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" rowHeight="42">
```

Change it at run time with `grid.rowHeight = 60;`.

### Header and Footer Row Height

Use `headerRowHeight` and `footerRowHeight`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" headerRowHeight="50" footerRowHeight="50" rowHeight="100">
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column field="Freight" type="Sum" footerTemplate="Total Freight: ${Sum}"></e-aggregate-column>
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" textAlign="Right" width="150" format="C2"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Height for a Single Row

Set `args.rowHeight` in the `rowDataBound` event:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" rowDataBound="rowDataBound">
```

```javascript
function rowDataBound(args) {
    if (args.data.OrderID === 10249) {
        args.rowHeight = 90;
    }
}
```

> Different row heights are not supported in virtual scrolling mode.

### Dynamic Row Height

With `enableDomVirtualization="true"`, the `setRowHeight` callback runs for each row rendered in the viewport. It returns the height in pixels and does not change the data source.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableDomVirtualization="true" height="400px" setRowHeight="setRowHeight">
    <e-grid-columns>
        <e-grid-column field="IssueId" headerText="Issue ID" width="130" textAlign="Left"></e-grid-column>
        <e-grid-column field="Priority" headerText="Priority" width="100" textAlign="Center"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function setRowHeight(row) {
        if (row.data.Priority === 'Critical') {
            return 60;
        } else if (row.data.Priority === 'High') {
            return 50;
        }
        return 36;
    }
</script>
```

---

## Full-Width Rows

Set `args.colSpan` in `queryCellInfo` on the first cell to make that record span the grid. This example spans 12 columns for unavailable doctors:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" gridLines="Both" allowTextWrap="true" height="315" queryCellInfo="queryCellInfo">
    <e-grid-columns>
        <e-grid-column field="Name" headerText="Doctor Name" width="170" textAlign="Center"></e-grid-column>
        <!-- 11 time-slot columns follow -->
    </e-grid-columns>
</ejs-grid>

<script>
    function isFullWidthStatus(status) {
        if (!status) {
            return false;
        }
        var normalizedStatus = status.trim().toLowerCase().replace(/[-_]/g, ' ');
        return normalizedStatus === 'not available' || normalizedStatus === 'leave' ||
            normalizedStatus === 'on leave' || normalizedStatus === 'resigned';
    }
    function queryCellInfo(args) {
        if (args.column.field === 'Name' && isFullWidthStatus(args.data.Status)) {
            args.colSpan = 12;
            args.cell.classList.add('full-width-row');
        }
    }
</script>
```

---

## Row Styles

### Using an Event

`rowDataBound` runs for every row. Add a CSS class based on the data:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableHover="false" allowSelection="false" rowDataBound="rowDataBound" height="210">
```

```javascript
function rowDataBound(args) {
    if (args.data['Freight'] < 10) {
        args.row.classList.add('below-10');
    } else if (args.data['Freight'] < 80) {
        args.row.classList.add('below-80');
    } else {
        args.row.classList.add('above-80');
    }
}
```

```css
.below-10 { background-color: aqua; }
.below-80 { background-color: aquamarine; }
.above-80 { background-color: orange; }
```

`queryCellInfo` works the same way for cells.

### Using CSS

```css
.e-grid .e-altrow {
    background-color: #fafafa;
}
.e-grid .e-row .e-selectionbackground {
    background-color: #f9920b;
}
```

`.e-altrow` styles alternate rows. `.e-selectionbackground` styles selected rows.

### Using Methods

Style a row after data binds, with `getRowByIndex` in the `dataBound` event:

```javascript
function dataBound(args) {
    var grid = document.getElementById('Grid').ej2_instances[0];
    grid.getRowByIndex(2).style.background = 'rgb(193, 228, 234)';
}
```

---

## Row Hover

`enableHover` is `true` by default. It applies to the whole grid. Switch it at run time:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.enableHover = false;
```

To read row information under the pointer, call `getRowInfo` with the event target. Use it only inside the `rowDataBound` event handler, as the docs state:

```javascript
function rowDataBound(args) {
    args.row.addEventListener('mouseover', function (e) {
        var grid = document.getElementById('Grid').ej2_instances[0];
        var rowInformation = grid.getRowInfo(e.target);
        console.log(rowInformation.row.className, rowInformation.rowIndex);
    });
}
```

---

## Empty Record Mode

`emptyRecordMode` sets how the empty-record row shows when the grid has no records. `Sticky` keeps it visible while scrolling. `Normal` scrolls it with the content.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" emptyRecordMode="Sticky">
```

Change it at run time with `grid.emptyRecordMode = 'Normal';`.

---

## Row Number

Set `type="RowNumber"` on a column to show the position of each record in the current view. The column is read-only and needs no field. The grid updates the numbers on paging, sorting, filtering and grouping.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true" allowFiltering="true" height="273">
    <e-grid-columns>
        <e-grid-column type="RowNumber" textAlign="Center"></e-grid-column>
        <e-grid-column field="ProductID" headerText="Product ID" width="120" visible="false" textAlign="Right" isPrimaryKey="true" type="number"></e-grid-column>
        <e-grid-column field="ProductName" headerText="Products" width="160"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Add a Row Programmatically

Call `addRecord(data, index)`. Pass `0` as the index to insert at the top. With no index, the row goes at the end. With remote data, you cannot insert between existing rows.

```javascript
document.getElementById('add').onclick = function () {
    var grid = document.getElementById('Grid').ej2_instances[0];
    var newRecord = { OrderID: 10999, CustomerID: 'VINET', ShipCity: 'Lyon', Freight: 32.5, ShipName: 'Que Delícia' };
    grid.addRecord(newRecord, 0);
};
```

The grid needs `<e-grid-editSettings allowAdding="true">` and a column with `isPrimaryKey="true"`.

---

## Show or Hide a Row

Use `getRowsObject` to find rows by data and `getRowByIndex` to set `style.display`. This hides rows where `CustomerID` is `VINET`:

```javascript
var hiddenRows = [];
function onCheckBoxChange(args) {
    var grid = document.getElementById('Grid').ej2_instances[0];
    if (args.checked) {
        for (var i = 0; i < grid.getRowsObject().length; i++) {
            if (grid.getRowsObject()[i].data.CustomerID === 'VINET') {
                var rowIndex = grid.getRowsObject()[i].index;
                grid.getRowByIndex(rowIndex).style.display = 'none';
                hiddenRows.push(rowIndex);
            }
        }
    } else {
        hiddenRows.forEach((rowIndex) => {
            grid.getRowByIndex(rowIndex).style.display = '';
        });
        hiddenRows = [];
    }
}
```

The `change` event of a CheckBox calls `onCheckBoxChange`.

---

## Get Row Data and Elements

| Method | Returns |
|---|---|
| `getRowByIndex(index)` | The row element at the index. |
| `getRowIndexByPrimaryKey(key)` | The row index for a primary key value or row data. |
| `getRowInfo(targetElement)` | Row information for a cell target element. |
| `getRows()` | All row elements. Combine with `getRowInfo` for data. |
| `getSelectedRowIndexes()` | Indexes of the selected rows. |
| `getSelectedRows()` | Elements of the selected rows. |
