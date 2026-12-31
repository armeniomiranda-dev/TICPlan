# Columns — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Column Types](#column-types)
- [Column Width](#column-width)
- [Column Visibility](#column-visibility)
- [Column Format](#column-format)
- [Column Template](#column-template)
- [Column Headers and Stacked Headers](#column-headers-and-stacked-headers)
- [Column Reorder](#column-reorder)
- [Text Alignment](#text-alignment)
- [Render Boolean Values as Checkbox](#render-boolean-values-as-checkbox)
- [AutoFit Columns](#autofit-columns)
- [Locked Columns](#locked-columns)
- [Show or Hide Columns](#show-or-hide-columns)
- [Control Grid Actions per Column](#control-grid-actions-per-column)
- [Customize Column Styles](#customize-column-styles)
- [Manipulate Columns](#manipulate-columns)
- [Responsive Columns](#responsive-columns)

## When to Use This

- Define and configure grid columns
- Set column widths and visibility
- Apply data formatting (numbers, dates)
- Create custom column templates
- Reorder, resize, or span columns
- [Column Resizing](#column-resizing)
- [Column Chooser](#column-chooser)
- [Column Spanning](#column-spanning)
- [Foreign Key Column](#foreign-key-column)
- [Column Rendering](#column-rendering)

---

## Column Types

Specify with `type` property on `<e-grid-column>`. Supported values: `string`, `number`, `boolean`, `date`, `datetime`, `checkbox`.

> If `type` is not defined, it is inferred from the first data record. Define `type` explicitly when the first record has null/blank values.

**Boolean vs Checkbox:**
- `boolean` — binds boolean data from the data source and edits boolean values. Add `displayAsCheckBox="true"` to show checkboxes instead of true/false text.
- `checkbox` — renders a checkbox per row to select or deselect the whole row. The grid `selectionSettings` type becomes multiple by default.
- With more than one `checkbox` column, selecting one column's checkbox also checks the others.

---

## Column Width

Set `width` in pixels or percentage on each `<e-grid-column>`:

```cshtml
<e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
<e-grid-column field="CustomerID" headerText="Customer" width="25%"></e-grid-column>
```

- Unspecified-width columns share remaining space equally
- If total column width > grid width, a horizontal scrollbar appears
- Minimum width defaults to 10px
- Percentage widths follow the size of the grid container
- `width="auto"` sizes the column to its content. Content wider than the column is truncated with an ellipsis.

```cshtml
<e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="auto"></e-grid-column>
```

---

## Column Visibility

Hide a column by setting `visible="false"`:

```cshtml
<e-grid-column field="EmployeeID" headerText="Employee ID" visible="false" width="120"></e-grid-column>
```

Toggle visibility programmatically:
```javascript
grid.columns[1].visible = false;
grid.refreshColumns();
```

---

## Column Format

Use `format` to display number and date values in a readable form:

```cshtml
<e-grid-column field="Freight" headerText="Freight" format="C2" textAlign="Right" width="120"></e-grid-column>
<e-grid-column field="OrderDate" headerText="Order Date" format="yMd" width="150"></e-grid-column>
```

Common formats: `C2` (currency), `N2` (number), `P2` (percent), `yMd` (short date), `yMMMd` (medium date).

### Localized Date Format

Set the grid `locale` and a date `format`. The grid formats dates with the Internationalization library, which uses the `en-US` culture by default. Load the CLDR data for the culture (`ca-gregorian.json`, `numberingSystems.json`, `currencies.json`, `timeZoneNames.json`), then call `ej.base.setCulture` and `ej.base.setCurrencyCode`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" locale="es-AR">
    <e-grid-columns>
        <e-grid-column field="Freight" headerText="Freight" textAlign="Right" width="150" format="C2"></e-grid-column>
        <e-grid-column field="OrderDate" headerText="Order Date" textAlign="Right" width="150" format="yyyy-MMM-dd"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    // After loading the es-AR CLDR files with ej.base.loadCldr:
    ej.base.setCulture('es-AR');
    ej.base.setCurrencyCode('ARS');
</script>
```

The staging docs load the CLDR files with `ej.base.Fetch` from a `cldr-data` folder served by the app. See the Syncfusion localization topic for the full loader.

---

## Text Alignment

`textAlign` (`Left`, `Center`, `Right`, `Justify`) aligns only the cell content. Use `headerTextAlign` to align the header text:

```cshtml
<e-grid-column field="OrderDate" headerText="Order Date" type="date" format="yMd" textAlign="Center" headerTextAlign="Center" width="140"></e-grid-column>
```

---

## Render Boolean Values as Checkbox

Set `displayAsCheckBox="true"` on a boolean column:

```cshtml
<e-grid-column field="Verified" headerText="Verified" displayAsCheckBox="true" width="150"></e-grid-column>
```

### Prevent the Checkbox in a Blank Row

A blank row still renders a checkbox. In `rowDataBound`, clear the checkbox cells when every value in the row is empty:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" rowDataBound="rowDataBound">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="100"></e-grid-column>
        <e-grid-column field="Verified" headerText="Verified" displayAsCheckBox="true" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function rowDataBound(args) {
        var grid = document.getElementById('Grid').ej2_instances[0];
        var keys = Object.keys(args.data);
        var empty = keys.filter(function (k) { return args.data[k] == null || args.data[k] === ''; }).length;
        if (empty === keys.length) {
            grid.columns.forEach(function (col, i) {
                if (col.displayAsCheckBox) { args.row.children[i].innerHTML = ''; }
            });
        }
    }
</script>
```

---

## AutoFit Columns

Double-clicking a header resizer fits the column to its widest content. This needs `allowResizing="true"`.

Call `autoFitColumns` in `dataBound` to fit columns at load. Pass field names, or no arguments to fit all columns:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" dataBound="dataBound" allowResizing="true">
```

```javascript
function dataBound() {
    this.autoFitColumns(['ShipName', 'ShipAddress']);
}
```

**Specific rows:** pass a start and end row index as the second and third arguments. The width comes from the widest cell in that range or from the header text.

```javascript
this.autoFitColumns(['Inventor', 'NumberOfPatentFamilies'], 1, 3);
```

**Empty space:** set `autoFit="true"` on the grid to keep each column at its defined width, even when the total is narrower than the grid. A column without a width still fills the remaining space.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowResizing="true" width="850" autoFit="true">
```

**Column chooser:** call `autoFitColumns` in `actionComplete` when `requestType` is `columnstate`:

```javascript
grid.actionComplete = function (args) {
    if (args.requestType === 'columnstate') { grid.autoFitColumns(); }
};
```

---

## Locked Columns

Set `lockColumn="true"` to move a column to the first position and block it from being reordered:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowReordering="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="100"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="100" lockColumn="true"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Show or Hide Columns

At least one column must stay visible. Besides the `visible` property (see Column Visibility), use `showColumns` and `hideColumns` with a field name or header text:

```javascript
grid.hideColumns('CustomerID', 'field');
grid.showColumns('Customer ID', 'headerText');
```

Hiding a column changes only the display. Its data stays in the data source, and its width no longer counts toward the grid width.

---

## Control Grid Actions per Column

Turn off an action for one column with `allowEditing`, `allowFiltering`, `allowGrouping`, `allowSorting`, `allowReordering`, `allowResizing` or `allowSearching`:

```cshtml
<e-grid-column field="OrderID" headerText="Order ID" width="120" allowGrouping="false" allowResizing="false"></e-grid-column>
```

---

## Customize Column Styles

Style a column with the `customAttributes` property (a CSS class), grid events such as `queryCellInfo`, CSS, or methods. See the cell reference ([cell.md](cell.md)) for cell styling.

```cshtml
<e-grid-column field="ShipCity" headerText="Ship City" width="100" customAttributes=@(new{@class="custom-css"})></e-grid-column>
```

---

## Manipulate Columns

Access columns with `getColumns()`, `getColumnByField('ShipCity')`, `getColumnByUid(uid)`, `getVisibleColumns()`, `getForeignKeyColumns()` and `getColumnFieldNames()`.

Change a column definition, add a column or remove one, then call `refreshColumns()` to apply it:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.columns[0].textAlign = 'Center';
grid.columns[0].width = '100';
grid.columns.push({ field: 'EmployeeID', headerText: 'Employee ID', width: 120 }); // Add a column.
grid.columns.pop();                                                                 // Remove the last column.
grid.refreshColumns();
```

Use `splice` to remove a column other than the last.

---

## Responsive Columns

`hideAtMedia` takes a CSS media query. The column shows only while the query matches:

```cshtml
<e-grid-column field="OrderID" headerText="Order ID" hideAtMedia="(min-width: 700px)" width="120"></e-grid-column>
<e-grid-column field="CustomerID" headerText="Customer ID" hideAtMedia="(max-width: 700px)" width="140"></e-grid-column>
```

---

## Column Template

Use `<ng-template>` / `template` to render custom HTML in cells:

---

## Column Headers and Stacked Headers

Change header text with `headerText`. Create multi-level stacked headers using `<e-grid-column>` nesting:

---

## Column Reorder

Enable drag-and-drop column reordering with `allowReordering="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowReordering="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Column Resizing

Enable column width resizing by dragging header borders with `allowResizing="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowResizing="true">
```

Set `minWidth` and `maxWidth` per column to limit resize range:
```cshtml
<e-grid-column field="OrderID" minWidth="100" maxWidth="300" width="150"></e-grid-column>
```

---

## Column Chooser

Let users show/hide columns via a popup with `showColumnChooser="true"` and toolbar item `ColumnChooser`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          showColumnChooser="true"
          toolbar="@(new List<string>() { "ColumnChooser" })">
```

---

## Column Spanning

Span a column across multiple columns using `colspan` in `queryCellInfo` or header spans:

---

## Foreign Key Column

Display values from a related/foreign data source using `dataSource`, `foreignKeyField`, and `foreignKeyValue`:


Key properties:
- `dataSource` — the foreign data collection
- `foreignKeyField` — key field in the foreign data
- `foreignKeyValue` — display field from the foreign data

---

## Column Rendering

Control how columns are rendered with:
- `isPrimaryKey` — marks the primary key column (required for editing)
- `isIdentity` — marks auto-increment columns (read-only in edit)
- `allowEditing` — allow/prevent editing per column
- `allowFiltering` — enable/disable filter per column
- `allowSorting` — enable/disable sort per column
- `clipMode` — `Clip`, `Ellipsis`, `EllipsisWithTooltip` for overflow text
