# Clipboard — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Copy Selected Rows or Cells](#copy-selected-rows-or-cells)
- [Copy with Column Headers](#copy-with-column-headers)
- [Copy with External Buttons](#copy-with-external-buttons)
- [AutoFill](#autofill)
- [Paste](#paste)
- [Keyboard Shortcuts](#keyboard-shortcuts)

## When to Use This

- Enable users to copy grid data to the clipboard
- Copy with or without column headers
- Trigger copy from buttons
- Fill or paste data between cells in Batch edit mode

---

## Copy Selected Rows or Cells

Copy works on the selected rows or cells. Enable selection and press **Ctrl+C**:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSelection="true" height="272">
    <e-grid-selectionsettings type="Multiple"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="90"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="100"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

Select at least one row or cell before copying. The context menu also has a `Copy` item (see [context-menu.md](context-menu.md)).

---

## Copy with Column Headers

Press **Ctrl+Shift+H** to copy the selection with its headers, or call `copy(true)` (see below).

---

## Copy with External Buttons

Call the grid `copy` method from your own buttons:

```cshtml
<ejs-button id="copy" content="Copy" cssClass="e-outline"></ejs-button>
<ejs-button id="copyHeader" content="Copy Header" cssClass="e-outline"></ejs-button>

<script>
    document.getElementById("copy").addEventListener("click", function () {
        var grid = document.getElementById("Grid").ej2_instances[0];
        grid.copy();       // without headers
    });
    document.getElementById("copyHeader").addEventListener("click", function () {
        var grid = document.getElementById("Grid").ej2_instances[0];
        grid.copy(true);   // with headers
    });
</script>
```

---

## AutoFill

AutoFill copies the data of selected cells to other cells when the user drags the autofill icon. Set `enableAutoFill="true"`.

Steps for the user:
1. Select the source cells.
2. Hover over the bottom-right corner of the selection to show the autofill icon.
3. Drag the icon over the target cells and release.

Requirements: selection `mode` is `Cell`, `cellSelectionMode` is `Box`, and the edit `mode` is `Batch`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="273" enableAutoFill="true" allowSelection="true"
          toolbar="@(new List<string>() { "Add", "Update", "Cancel" })">
    <e-grid-selectionsettings cellSelectionMode="Box" mode="Cell" type="Multiple"></e-grid-selectionsettings>
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Batch"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" visible="false" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

Limitations:
- It does not convert string values to number or date types. Dragging strings onto number cells shows `NaN`. Dragging strings onto date cells shows an empty cell.
- It copies the selected range only. It does not generate non-linear or sequential series.
- With virtual scrolling, infinite scrolling or column virtualization, it works only on cells in the viewport.

---

## Paste

Copy cells, select the target cells, and press **Ctrl+V**. Paste needs selection `mode="Cell"`, `cellSelectionMode="Box"` and Batch editing:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="273" allowSelection="true"
          toolbar="@(new List<string>() { "Add", "Update", "Cancel" })">
    <e-grid-selectionsettings cellSelectionMode="Box" mode="Cell" type="Multiple"></e-grid-selectionsettings>
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Batch"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" visible="false" textAlign="Right" width="90"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="100"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="100"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

Paste does not convert string values to number or date types. The same `NaN` and empty-cell results as AutoFill apply, so keep data types compatible.

---

## Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| **Ctrl+C** | Copy selected rows or cells |
| **Ctrl+Shift+H** | Copy selected rows or cells with headers |
| **Ctrl+V** | Paste copied cells (Cell selection, Box mode, Batch edit) |

> The clipboard docs page does not document `clipboardSettings`, `copyHierarchyMode`, a copy separator or a `Copy`/`CopyWithHeader` toolbar item. They were removed from this file because they could not be verified.
