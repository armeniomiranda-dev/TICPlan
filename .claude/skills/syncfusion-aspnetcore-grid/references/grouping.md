# Grouping — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Grouping](#enable-grouping)
- [Initial Grouping](#initial-grouping)
- [Prevent Grouping for a Column](#prevent-grouping-for-a-column)
- [Hide the Drop Area](#hide-the-drop-area)
- [Show the Grouped Column](#show-the-grouped-column)
- [Reorder Grouped Columns](#reorder-grouped-columns)
- [Sort Groups in Descending Order](#sort-groups-in-descending-order)
- [Group with Paging](#group-with-paging)
- [Group by Format](#group-by-format)
- [Group by Column Programmatically](#group-by-column-programmatically)
- [Expand, Collapse and Clear Groups](#expand-collapse-and-clear-groups)
- [Caption Template](#caption-template)
- [Lazy Load Grouping](#lazy-load-grouping)
- [Aggregate Values in Group Rows](#aggregate-values-in-group-rows)
- [Expand Groups by Level](#expand-groups-by-level)
- [Grouping Events](#grouping-events)

## When to Use This

- Group data by one or multiple columns
- Create expandable/collapsible group rows
- Display aggregate values in groups
- Customize group caption templates
- Implement lazy loading for group data

---

## Enable Grouping

Set `allowGrouping="true"`. Users drag a column header to the grouping drop area above the grid:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Initial Grouping

Pre-group columns on load using `<e-grid-groupsettings>`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true">
    <e-grid-groupsettings columns="@(new string[] {"CustomerID","Freight"})"></e-grid-groupsettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

---

## Prevent Grouping for a Column

Set `allowGrouping="false"` on a column to stop users from grouping by it:

```cshtml
<e-grid-column field="CustomerID" headerText="Customer ID" allowGrouping="false" width="150"></e-grid-column>
```

---

## Hide the Drop Area

Set `showDropArea="false"` in `groupSettings` to hide the drop area. Users can then no longer group or ungroup by dragging. Change it at runtime with `grid.groupSettings.showDropArea`.

```cshtml
<e-grid-groupsettings showDropArea="false" columns="@(new string[] {"CustomerID", "ShipCity"})"></e-grid-groupsettings>
```

By default, the drop area appears only when at least one column can still be grouped.

---

## Show the Grouped Column

The grid hides a column once it is grouped. Set `showGroupedColumn="true"` to keep it visible:

```cshtml
<e-grid-groupsettings showGroupedColumn="true" columns="@(new string[] {"CustomerID", "ShipCity"})"></e-grid-groupsettings>
```

Change it at runtime with `grid.groupSettings.showGroupedColumn = true;`.

---

## Reorder Grouped Columns

Set `allowReordering="true"` in `groupSettings`. Users can then drag grouped headers in the drop area to change the grouping order, or drop new columns at a given position:

```cshtml
<e-grid-groupsettings allowReordering="true" columns="@(new string[] {"ShipCity"})"></e-grid-groupsettings>
```

---

## Sort Groups in Descending Order

Groups sort in ascending order by default. To start in descending order, add the column to `sortSettings` with `direction` set to `Descending`:

```cshtml
@{
    List<object> sortOptions = new List<object>();
    sortOptions.Add(new { field = "CustomerID", direction = "Descending" });
}
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true" allowSorting="true">
    <e-grid-groupsettings columns="@(new string[] {"CustomerID"})"></e-grid-groupsettings>
    <e-grid-sortsettings columns="sortOptions"></e-grid-sortsettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

---

## Group with Paging

With paging on, group footers and group caption footers show aggregates and item counts for the current page only. Set `disablePageWiseAggregates="false"` in `groupSettings` to include data from other pages:

```cshtml
<e-grid-groupsettings disablePageWiseAggregates="false" columns="@(new string[] {"CustomerID"})"></e-grid-groupsettings>
```

With remote data, a grouping action sends two requests: one for the grouped data and one for the aggregates and total count.

---

## Group by Format

By default, rows group by the raw cell value. Set `enableGroupByFormat="true"` on a numeric or date column to group by its `format` instead:

```cshtml
<e-grid-groupsettings showDropArea="false" columns="@(new string[] {"OrderDate","Freight"})"></e-grid-groupsettings>
<e-grid-columns>
    <e-grid-column field="OrderDate" headerText="Order Date" format="yMMM" enableGroupByFormat="true" width="150"></e-grid-column>
    <e-grid-column field="Freight" headerText="Freight" format="C2" enableGroupByFormat="true" width="150"></e-grid-column>
</e-grid-columns>
```

---

## Group by Column Programmatically

Use the `groupColumn()` and `ungroupColumn()` methods:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.groupColumn('CustomerID');
grid.ungroupColumn('CustomerID');
```

---

## Expand, Collapse and Clear Groups

Use these grid methods:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.groupCollapseAll();  // collapse every group
grid.groupExpandAll();    // expand every group
grid.clearGrouping();     // remove all grouped columns
```

To start with all groups collapsed, call `groupCollapseAll()` once in the first `dataBound` event:

```javascript
let isFirstDataBound = true;
function dataBound() {
    if (isFirstDataBound) {
        isFirstDataBound = false;
        document.getElementById('Grid').ej2_instances[0].groupCollapseAll();
    }
}
```

Collapsing or expanding every group is slow on large data. Use lazy load grouping for large data sets.

---

## Caption Template

Customize the group caption row using `captionTemplate` in `groupSettings`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true">
    <e-grid-groupsettings captionTemplate="#captiontemplate"></e-grid-groupsettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>

<script id="captiontemplate" type="text/x-template">
    <span class="groupItems">
        ${field} - ${key}: ${count} items
    </span>
</script>
```

Template receives: `field`, `key`, `count`, `headerText`, `foreignKey`, `data`.

---

## Lazy Load Grouping

Load grouped child records on demand (expand) to improve performance with large datasets. Set `enableLazyLoading="true"` in `groupSettings`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true">
    <e-grid-groupsettings enableLazyLoading="true" columns="@(new string[] {"ProductName", "CustomerName"})"></e-grid-groupsettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

---

## Aggregate Values in Group Rows

Show aggregate (sum, count, etc.) in the group caption or footer rows. Define inside `<e-grid-aggregates>`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true">
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column field="Freight" type="Sum" groupFooterTemplate="Sum: ${Sum}"></e-aggregate-column>                        
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
    <e-grid-groupsettings showDropArea="false" columns="@(new string[] {"ShipCountry"})"></e-grid-groupsettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

---

## Expand Groups by Level

When data is grouped by several columns, all groups are expanded by default. Use `e-grid-groupsettings` to control which groups open first.

### defaultExpanded

`defaultExpanded` expands groups down to a level. Levels start at `1` for the first grouped column.

| Value | Result |
|---|---|
| `1`, `2`, ... | Expands all groups down to that level. Groups below stay collapsed. |
| `-1` | Expands all groups. |
| `0` | Collapses all groups. |

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowGrouping="true" height="400px">
    <e-grid-groupsettings columns="@(new string[] {"ShipCountry","ShipCity"})" defaultExpanded="1"></e-grid-groupsettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="140"></e-grid-column>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="140"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

Here the `ShipCountry` groups are expanded and the `ShipCity` groups stay collapsed.

### isGroupOpenByDefault callback

To choose group by group, set `isGroupOpenByDefault`. The grid calls it for each group caption row. Return `true` to expand the group or `false` to keep it collapsed. The argument has `field`, `key` and `level`.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowGrouping="true" height="400px">
    <e-grid-groupsettings columns="@(new string[] {"Category","Region"})" isGroupOpenByDefault="isGroupOpen"></e-grid-groupsettings>
    <e-grid-columns>
        <e-grid-column field="ProductID" headerText="Product ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="Category" headerText="Category" width="140"></e-grid-column>
        <e-grid-column field="Region" headerText="Region" width="130"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function isGroupOpen(args) {
        // Open only the 'Beverages' group at the first level; its child groups stay collapsed.
        return args.level === 1 && args.key === 'Beverages';
    }
</script>
```

### Sticky group caption row

Set `enableSticky="true"` in `e-grid-groupsettings` to keep the caption row of the current group at the top of the content area while the user scrolls through that group.

```cshtml
<e-grid-groupsettings columns="@(new string[] {"state","portfolioType"})" defaultExpanded="1" enableSticky="true"></e-grid-groupsettings>
```

---

## Grouping Events

`actionBegin` and `actionComplete` fire for grouping. `args.requestType` is `grouping` for a grouping action. Set `args.cancel = true` in `actionBegin` to cancel it:

```javascript
function actionBegin(args) {
    if (args.requestType === 'grouping' && args.columnName === 'OrderID') {
        args.cancel = true;
    }
}
```


Grouping does not work with Autofill.
