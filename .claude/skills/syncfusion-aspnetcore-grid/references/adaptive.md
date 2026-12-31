# Adaptive Layout — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Adaptive UI](#enable-adaptive-ui)
- [Adaptive Dialog Target](#adaptive-dialog-target)
- [Vertical Row Rendering](#vertical-row-rendering)
- [Adaptive Layout for Small Screens Only](#adaptive-layout-for-small-screens-only)
- [Column Chooser in Adaptive Mode](#column-chooser-in-adaptive-mode)

## When to Use This

- Show the grid on small screens with full-screen filter, sort and edit dialogs
- Render rows vertically on mobile devices
- Apply the adaptive layout only on mobile screens

---

## Enable Adaptive UI

Set `enableAdaptiveUI="true"` to render the filter, sort, column chooser and edit dialogs in full-screen mode. The column menu is supported only when `rowRenderingMode` is `Horizontal`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.AdaptiveDataSource" enableAdaptiveUI="true" height="100%"
          allowPaging="true" allowFiltering="true" allowSorting="true" load="load"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel", "Search" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Dialog"></e-grid-editSettings>
    <e-grid-filterSettings type="Excel"></e-grid-filterSettings>
    <e-grid-columns>
        <e-grid-column field="SNO" headerText="SNO" textAlign="Right" isPrimaryKey="true" width="100"></e-grid-column>
        <e-grid-column field="Model" headerText="Model" editType="dropdownedit" width="200"></e-grid-column>
        <e-grid-column field="Developer" headerText="Developer" width="200"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Adaptive Dialog Target

When the grid sits inside a container such as a mobile frame, set `adaptiveDialogTarget` in the `load` event so the dialogs open inside that container:

```javascript
function load() {
    var grid = document.getElementById("Grid").ej2_instances[0];
    grid.adaptiveDialogTarget = document.getElementsByClassName('e-mobile-content')[0];
}
```

---

## Vertical Row Rendering

Set `rowRenderingMode="Vertical"` to render row elements vertically. The default is `Horizontal`. `rowRenderingMode` only applies when `enableAdaptiveUI` is `true`. You can change it at runtime:

```javascript
grid.rowRenderingMode = 'Vertical';
```

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.AdaptiveDataSource" enableAdaptiveUI="true" rowRenderingMode="Vertical"
          allowPaging="true" allowFiltering="true" allowSorting="true" load="load">
</ejs-grid>
```

Features supported in vertical row rendering:
- Paging, including the page size dropdown
- Sorting
- Filtering
- Selection
- Dialog editing
- Aggregates
- Infinite scroll
- Toolbar: Add, Filter, Sort, Edit, Delete, Search and Toolbar template when their features are enabled. A three-dot icon holds ColumnChooser, Print, PdfExport, ExcelExport and CsvExport when enabled.

The column menu (grouping, sorting, autofit, filter and column chooser) works only in `Horizontal` mode.

---

## Adaptive Layout for Small Screens Only

With `enableAdaptiveUI="true"`, the adaptive layout renders on both mobile and desktop by default. Set `adaptiveUIMode` to control this:

| `adaptiveUIMode` | Behavior |
|---|---|
| `Both` (default) | Adaptive layout on mobile and desktop |
| `Mobile` | Adaptive layout on mobile screen sizes only |

`rowRenderingMode` is applied on the adaptive layout according to `adaptiveUIMode`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.AdaptiveDataSource" enableAdaptiveUI="true" adaptiveUIMode="Mobile"
          allowPaging="true" allowFiltering="true" allowSorting="true" showColumnChooser="true"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel", "Search", "ColumnChooser" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Dialog"></e-grid-editSettings>
    <e-grid-filterSettings type="Excel"></e-grid-filterSettings>
</ejs-grid>
```

---

## Column Chooser in Adaptive Mode

The docs list the column chooser among the dialogs rendered adaptively. Enable it with `showColumnChooser` and the `ColumnChooser` toolbar item:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableAdaptiveUI="true" showColumnChooser="true"
          toolbar="@(new List<string>() { "ColumnChooser" })">
</ejs-grid>
```
