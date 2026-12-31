# Tool Panel — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Enable the Tool Panel](#enable-the-tool-panel)
- [Columns and Filters Panels](#columns-and-filters-panels)
- [Edit Panel](#edit-panel)
- [Custom Panel](#custom-panel)

## Overview

The tool panel is a collapsible side bar at the left or right edge of the Grid. It brings column management, filtering, record editing, and custom content into one workspace, without separate dialogs or menus.

Each panel appears as a tab button on the side bar. Clicking a button opens or switches to that panel. Clicking the active button collapses the side bar.

| Panel | Purpose |
|---|---|
| `Columns` | Show/hide columns, reorder them, and use the Row Groups and Values drop areas for grouping and aggregates |
| `Filters` | Column-level filtering for all filterable columns in one place |
| `Edit` | Edit one or many selected records from the side bar |
| `Custom` | Show your own content through a `template` |

## Enable the Tool Panel

Set `enableToolPanel="true"` and list the panels in `e-grid-toolpanelsettings`. Each `e-toolpanel` needs a `type`. For built-in panels, `id` and `headerText` are optional. A `Custom` panel also needs `template`.

The side bar needs the `SideBar` module, plus the modules of each enabled panel. The ASP.NET Core helper injects them automatically.

| Panel | Required modules |
|---|---|
| `Columns` | `SideBar`, `ColumnChooser` (add `Reorder` for reordering, `Group` and `Aggregate` for the drop areas) |
| `Filters` | `SideBar`, `Filter` |
| `Edit` | `SideBar`, `Edit`, `Selection` |
| `Custom` | `SideBar` |

### Tool panel settings

| Property | Description |
|---|---|
| `toolPanels` | Panels shown in the side bar, in order |
| `position` | `Left` or `Right` |
| `type` | `Push` opens the side bar beside the Grid and shrinks the Grid content. `Over` opens it on top of the Grid content. |
| `width` | Side bar width in pixels |

## Columns and Filters Panels

The Columns panel provides column visibility, reordering, grouping, and aggregation in one place. The Filters panel lists all filterable columns, so you can view, apply, and change filters without opening each column's filter menu.

- **Reorder columns:** drag a column to a new position in the Columns panel. The Grid updates to match. Enable `allowReordering` on the Grid and on `e-grid-columnchoosersettings`.
- **Group by drag and drop:** drop a column on **Row Groups** to group by it. Remove it to ungroup. Needs `allowGrouping="true"`.
- **Aggregate by drag and drop:** drop a column on **Values** to show a summary such as Sum or Average.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="320px" enableToolPanel="true"
          allowFiltering="true" allowGrouping="true" allowReordering="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="140" textAlign="Right"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="140"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="140"></e-grid-column>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="140"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" width="140" textAlign="Right" format="C2"></e-grid-column>
    </e-grid-columns>
    <e-grid-toolpanelsettings position="Right" width="300">
        <e-toolpanels>
            <e-toolpanel type="Columns"></e-toolpanel>
            <e-toolpanel type="Filters"></e-toolpanel>
        </e-toolpanels>
    </e-grid-toolpanelsettings>
    <e-grid-columnchoosersettings allowReordering="true"></e-grid-columnchoosersettings>
</ejs-grid>
```

## Edit Panel

The Edit panel changes records from the side bar. Select one or more rows, change a value in the panel, and the new value is applied to all selected rows. Use it to update many records at once. It needs `e-grid-editSettings` with `allowEditing="true"`, a primary key column, and multiple selection.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="320px" enableToolPanel="true">
    <e-grid-editSettings allowEditing="true" mode="Normal"></e-grid-editSettings>
    <e-grid-selectionsettings type="Multiple"></e-grid-selectionsettings>
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" width="140" textAlign="Right" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="Name" headerText="Name" width="140"></e-grid-column>
        <e-grid-column field="Title" headerText="Title" width="140"></e-grid-column>
        <e-grid-column field="Country" headerText="Country" width="140"></e-grid-column>
        <e-grid-column field="Salary" headerText="Salary" width="140" textAlign="Right" format="C0"></e-grid-column>
    </e-grid-columns>
    <e-grid-toolpanelsettings position="Right" width="300">
        <e-toolpanels>
            <e-toolpanel type="Edit"></e-toolpanel>
            <e-toolpanel type="Columns"></e-toolpanel>
        </e-toolpanels>
    </e-grid-toolpanelsettings>
</ejs-grid>
```

## Custom Panel

A `Custom` panel shows content defined by the application, such as a summary, notes, or links. Set `type="Custom"` and point `template` at a script template.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="320px" enableToolPanel="true">
    <e-grid-columns>
        <e-grid-column field="ProductID" headerText="Product ID" width="140" textAlign="Right"></e-grid-column>
        <e-grid-column field="ProductName" headerText="Product Name" width="140"></e-grid-column>
        <e-grid-column field="UnitPrice" headerText="Unit Price" width="140" textAlign="Right" format="C2"></e-grid-column>
    </e-grid-columns>
    <e-grid-toolpanelsettings position="Left" width="300">
        <e-toolpanels>
            <e-toolpanel type="Columns"></e-toolpanel>
            <e-toolpanel type="Custom" template="#customPanelTemplate"></e-toolpanel>
        </e-toolpanels>
    </e-grid-toolpanelsettings>
</ejs-grid>

<script id="customPanelTemplate" type="text/x-template">
    <div class="custom-panel"><h4>Product Summary</h4><p>Select a row to review the product here.</p></div>
</script>
```
