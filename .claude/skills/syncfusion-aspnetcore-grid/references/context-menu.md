# Context Menu — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Context Menu](#enable-context-menu)
- [Built-in Context Menu Items](#built-in-context-menu-items)
- [Custom Context Menu Items](#custom-context-menu-items)
- [Context Menu Click Event](#context-menu-click-event)
- [Show Context Menu on Left Click](#show-context-menu-on-left-click)
- [Enable or Disable Items](#enable-or-disable-items)
- [Show or Hide Items](#show-or-hide-items)

## When to Use This

- Add right-click context menus to the grid header, content and pager
- Provide quick access to common actions
- Add custom menu items
- Handle context menu clicks
- Enable, disable, show or hide items at runtime

---

## Enable Context Menu

Set `contextMenuItems` to a list of item names. The menu opens on right-click in three areas: header, content and pager. Each item appears only in its own area.

Items depend on other features. The docs example sets `allowPaging`, `allowGrouping`, `allowSorting`, `allowPdfExport` and `allowExcelExport` to `true`, and sets `allowEditing` and `allowDeleting` in `e-grid-editSettings`. Enable the feature behind every item you list.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowGrouping="true" allowSorting="true" allowPaging="true"
          allowExcelExport="true" allowPdfExport="true" height="348px"
          contextMenuItems="@(new List<object>() {"AutoFit","AutoFitAll","SortAscending","SortDescending","Copy","Edit","Delete","Save","Cancel","PdfExport","ExcelExport","CsvExport","FirstPage","PrevPage","LastPage","NextPage","Group","Ungroup"})">
    <e-grid-editSettings allowDeleting="true" allowEditing="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit" textAlign="Right" format="C2" width="120"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## Built-in Context Menu Items

| Item Key | Area | Action |
|---|---|---|
| `AutoFit` | Header | Fit the current column to its content |
| `AutoFitAll` | Header | Fit all columns to their content |
| `Group` | Header | Group by the current column |
| `Ungroup` | Header | Remove grouping for the current column |
| `SortAscending` | Header | Sort the column ascending |
| `SortDescending` | Header | Sort the column descending |
| `Edit` | Content | Edit the selected record |
| `Delete` | Content | Delete the selected record |
| `Save` | Content | Save the edited record |
| `Cancel` | Content | Cancel the edit and revert changes |
| `Copy` | Content | Copy the selected records |
| `PdfExport` | Content | Export to PDF |
| `ExcelExport` | Content | Export to Excel |
| `CsvExport` | Content | Export to CSV |
| `FirstPage` | Pager | Go to the first page |
| `PrevPage` | Pager | Go to the previous page |
| `NextPage` | Pager | Go to the next page |
| `LastPage` | Pager | Go to the last page |

---

## Custom Context Menu Items

Pass custom items as objects in `contextMenuItems`. Set `target` to the area where the item shows, for example `.e-content`. The same `target` property lets you show or hide an item for a specific area. Handle the click in `contextMenuClick`.

This example adds "Copy with headers":

```cshtml
@{
    List<object> ContextMenuitems = new List<object>();
    ContextMenuitems.Add(new { text = "Copy with headers", target = ".e-content", id = "copywithheader" });
}
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowSelection="true" allowPaging="true" height="348px"
          contextMenuItems="ContextMenuitems" contextMenuClick="contextMenuClick">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="125"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" textAlign="Right" width="150"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="170"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function contextMenuClick(args) {
        if (args.item.id === 'copywithheader') {
            var grid = document.getElementById("grid").ej2_instances[0];
            grid.copy(true);
        }
    }
</script>
```

## Context Menu Click Event

`contextMenuClick` fires when the user clicks an item. Check `args.item.id` to find which item was clicked, as in the example above.

---

## Show Context Menu on Left Click

Open the menu on left click by cancelling the right-click open in `created` and calling the menu `open` method from the grid click handler:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" created="created" allowExcelExport="true" allowPdfExport="true"
          allowSorting="true" allowPaging="true"
          contextMenuItems="@(new List<object>() { "SortAscending","SortDescending","FirstPage","PrevPage","LastPage","NextPage","PdfExport","ExcelExport"})">
    <e-grid-pageSettings pageSize="10"></e-grid-pageSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    let values;
    function created() {
        var grid = document.getElementById("grid").ej2_instances[0];
        grid.contextMenuModule.contextMenu.beforeOpen = (args) => {
            if (args.event && args.event.which === 3) args.cancel = true;
            args.event = values;
            grid.contextMenuModule.contextMenuBeforeOpen(args);
        };
    }
    document.getElementById("grid").onclick = (event) => {
        values = event;
        var grid = document.getElementById("grid").ej2_instances[0];
        grid.contextMenuModule.contextMenu.open(
            values.pageY + pageYOffset,
            values.pageX + pageXOffset
        );
    };
</script>
```

---

## Enable or Disable Items

Use the `enableItems` method of the context menu. The second argument is `true` to enable and `false` to disable:

```javascript
var grid = document.getElementById("grid").ej2_instances[0];
grid.contextMenuModule.contextMenu.enableItems(['Copy'], false);
```

## Show or Hide Items

Use `showItems` and `hideItems` with the item text. For the built-in edit and delete items the docs example uses `'Edit Record'` and `'Delete Record'`:

```javascript
var grid = document.getElementById("grid").ej2_instances[0];
grid.contextMenuModule.contextMenu.hideItems(['Edit Record', 'Delete Record']);
grid.contextMenuModule.contextMenu.showItems(['Edit Record', 'Delete Record']);
```

> The context menu docs do not describe a `contextMenuOpen` event. A previous example that used it was removed because it could not be verified.
