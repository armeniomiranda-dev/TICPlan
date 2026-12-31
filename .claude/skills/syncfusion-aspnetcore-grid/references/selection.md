# Selection — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Row Selection](#row-selection)
- [Multi-Row Selection](#multi-row-selection)
- [Cell Selection](#cell-selection)
- [Column Selection](#column-selection)
- [Checkbox Selection](#checkbox-selection)
- [Selection Mode and Type](#selection-mode-and-type)
- [Touch Interaction](#touch-interaction)
- [Toggle Selection](#toggle-selection)
- [Persist Selection](#persist-selection)
- [Programmatic Selection](#programmatic-selection)
- [Prevent Row Deselection](#prevent-row-deselection)
- [Clear Selection](#clear-selection)
- [Selection Events](#selection-events)

## When to Use This

- Enable row, cell, or column selection
- Implement multi-select with checkboxes
- Handle selection events
- Support keyboard shortcuts for selection
- Implement bulk operations on selected data

---

## Overview

Selection allows users to highlight rows, cells, or columns. Configure with `<e-grid-selectionsettings>`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-selectionsettings mode="Row" type="Single"></e-grid-selectionsettings>
</ejs-grid>
```

---

## Row Selection

Click a row to select it. Single row selection is the default. Set `allowSelection="false"` on the grid to disable selection.

Select multiple rows by holding **Ctrl** and clicking, or **Shift** for a range.

---

## Multi-Row Selection

Enable multi-row selection with `type="Multiple"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-selectionsettings mode="Row" type="Multiple"></e-grid-selectionsettings>
</ejs-grid>
```

---

## Cell Selection

Switch to cell-level selection with `mode="Cell"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-selectionsettings mode="Cell" type="Multiple" cellSelectionMode="Box"></e-grid-selectionsettings>
</ejs-grid>
```

`cellSelectionMode` options: `Flow`, `Box`, `BoxWithBorder`.

---

## Column Selection

Enable column-level selection with `allowColumnSelection="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-selectionsettings allowColumnSelection="true" mode="Cell" type="Multiple"></e-grid-selectionsettings>
</ejs-grid>
```

---

## Checkbox Selection

Add a checkbox column for selection with `type="checkbox"` on a column:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-selectionsettings type="Multiple"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column type="checkbox" width="50"></e-grid-column>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

> A header checkbox selects/deselects all rows. When `type="checkbox"` is defined, `selectionSettings.type` defaults to `Multiple`.

---

## Selection Mode and Type

| Property | Values | Description |
|---|---|---|
| `mode` | `Row`, `Cell`, `Both` | What can be selected |
| `type` | `Single`, `Multiple` | How many items can be selected |
| `cellSelectionMode` | `Flow`, `Box`, `BoxWithBorder` | Cell selection shape |
| `enableToggle` | `true/false` | Click selected row again to deselect |
| `persistSelection` | `true/false` | Keep selection across pages |

---

## Touch Interaction

On touch devices, tapping a row selects it. To select several rows or cells, tap a row to show a popup, tap the popup, then tap the other rows or cells. Multi-selection needs `type="Multiple"`.

---

## Toggle Selection

Set `enableToggle="true"` to let a click on a selected row, cell or column unselect it:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-selectionsettings type="Multiple" enableToggle="true"></e-grid-selectionsettings>
</ejs-grid>
```

With multiple selection, the first click on a selected row (without Ctrl) clears the multi-selection. A second click on the same row unselects it. When `checkboxOnly` is `true`, clicking a row or cell does not select or deselect it.

---

## Persist Selection

Set `persistSelection="true"` to keep selected items after paging, sorting or refreshing:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-selectionsettings mode="Both" allowColumnSelection="true" type="Multiple" persistSelection="true"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column type="checkbox" width="50"></e-grid-column>
        <e-grid-column field="OrderID" headerText="Order ID" width="120" isPrimaryKey="true" textAlign="Right"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

- At least one column must have `isPrimaryKey="true"`.
- It is not supported for cell selection.
- It works only with `type="Multiple"`.

---

## Programmatic Selection

Use JavaScript methods to select/deselect rows:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];

// Select row by index
grid.selectRow(2);

// Select multiple rows
grid.selectRows([0, 2, 4]);

// Select a cell
grid.selectCell({ rowIndex: 1, cellIndex: 2 });

// Deselect all
grid.clearSelection();

// Get selected records
var selected = grid.getSelectedRecords();
```

### Deselect Rows

Use the selection module to deselect rows by index without clearing the rest:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.selectionModule.deselectRow(1);          // one row
grid.selectionModule.deselectRows([0, 2, 4]); // several rows
```

---

## Prevent Row Deselection

Assign a callback to `selectionModule.isRowNonDeselectable`. It receives the row data. Return `true` to keep the row selected, or `false` for normal deselection. This example locks rows shipped to France:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="348px" allowPaging="true" selectedRowIndex="0">
    <e-grid-selectionsettings type="Multiple" mode="Row"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column type="checkbox" width="50"></e-grid-column>
        <e-grid-column field="OrderID" headerText="Order ID" width="120" textAlign="Right"></e-grid-column>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    var grid = document.getElementById("grid").ej2_instances[0];
    grid.selectionModule.isRowNonDeselectable = function (data) {
        return data.ShipCountry == 'France';
    };
</script>
```

---

## Clear Selection

`clearSelection()` removes all selected rows, cells and columns. To clear one kind only, use `clearRowSelection()`, `clearCellSelection()` or `clearColumnSelection()`:

```javascript
document.getElementById('buttons').onclick = function () {
    var grid = document.getElementById('Grid').ej2_instances[0];
    grid.clearSelection();
};
```

In `Both` mode, the call order decides which selection clears first. For example, calling `clearCellSelection` and then `clearRowSelection` clears cells first, then rows.

---

## Selection Events

```javascript
function rowSelected(args) {
    console.log('Selected row data:', args.data);
}

function rowDeselected(args) {
    console.log('Deselected row index:', args.rowIndex);
}
```

Available events: `rowSelecting`, `rowSelected`, `rowDeselecting`, `rowDeselected`, `cellSelecting`, `cellSelected`.
