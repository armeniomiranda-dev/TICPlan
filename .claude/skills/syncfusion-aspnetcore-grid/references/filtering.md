# Filtering — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Filtering](#enable-filtering)
- [Filter Bar (Default)](#filter-bar-default)
- [Filter Menu](#filter-menu)
- [Excel-Like Filter](#excel-like-filter)
- [Initial Filter](#initial-filter)
- [Filter by Column Programmatically](#filter-by-column-programmatically)
- [Custom Filter Operators](#custom-filter-operators)
- [Diacritics (Accent) Filtering](#diacritics-accent-filtering)
- [Case Sensitivity](#case-sensitivity)
- [Filter an Enum Column](#filter-an-enum-column)
- [Get Filtered Records](#get-filtered-records)
- [Prevent Filtering for a Column](#prevent-filtering-for-a-column)
- [Date Range Filtering in the Filter Menu](#date-range-filtering-in-the-filter-menu)
- [Advanced Filtering](#advanced-filtering)
- [Filtering Events](#filtering-events)

## When to Use This

- Enable filter bar for column filtering
- Use filter menu or Excel-like filter dialogs
- Apply initial filters on grid load
- Filter data programmatically
- Create custom filter operators
- Handle filter-related events

---

## Enable Filtering

Set `allowFiltering="true"`. Configure behavior with `<e-grid-filtersettings>`:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowFiltering="true" height='273px'>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="100"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="120"></e-grid-column>       
        <e-grid-column field="Freight" headerText="Freight" format="C2" textAlign="Right" width="100"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

> To disable filtering for a specific column, set `allowFiltering="false"` on `<e-grid-column>`.

## Filter Bar (Default)

The default filter type is `FilterBar` — a row of input boxes appears below column headers:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowFiltering="true">
    <e-grid-filtersettings type="FilterBar"></e-grid-filtersettings>
</ejs-grid>
```

## Filter Menu

Displays a dropdown/popup filter menu on column header click. Set `type="Menu"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowFiltering="true">
    <e-grid-filtersettings type="Menu"></e-grid-filtersettings>
</ejs-grid>
```

## Excel-Like Filter

Renders a checkbox list and condition builder, similar to Excel's filter. Set `type="Excel"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowFiltering="true">
    <e-grid-filtersettings type="Excel"></e-grid-filtersettings>
</ejs-grid>
```

## Initial Filter

Apply filters on initial render using `<e-filter-columns>` inside `<e-grid-filtersettings>`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowFiltering="true">
    <e-grid-filtersettings>
        <e-filter-columns>
            <e-filter-column field="ShipCity" matchCase="false" operator="startswith" predicate="and" value="reims"></e-filter-column>
        </e-filter-columns>
    </e-grid-filtersettings>
</ejs-grid>
```

### Multiple Values for the Same Column

Add several entries for one field with `predicate = "or"`. The grid shows rows that match any of them:

```cshtml
@{
    List<object> filterColumns = new List<object>();
    filterColumns.Add(new { field = "CustomerID", matchCase = false, @operator = "startswith", predicate = "or", value = "VINET" });
    filterColumns.Add(new { field = "CustomerID", matchCase = false, @operator = "startswith", predicate = "or", value = "HANAR" });
}
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowFiltering="true" height="273px">
    <e-grid-filterSettings type="Excel" columns="filterColumns"></e-grid-filterSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="100"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

The same approach works across different columns: add entries for each field (for example `OrderID` with `lessThan` and `notEqual`) to the same `filterColumns` list.

## Filter by Column Programmatically

Use `filterByColumn()` and `clearFiltering()` JavaScript methods:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];

// Apply filter
grid.filterByColumn('CustomerID', 'startswith', 'A');

// Clear all filters
grid.clearFiltering();

// Clear filter on specific column
grid.clearFiltering(['CustomerID']);
```

## Custom Filter Operators

Override the default filter operator per column using `filterSettings.operators`:

```cshtml
var booleanOperator = new[] {
    new { value = "equal", text = "Equal" },
    new { value = "notEqual", text = "Not Equal" }
};
<e-grid-filterSettings type="Menu" operators="@(new { booleanOperator = booleanOperator })"></e-grid-filterSettings>
```

Available operators: `startswith`, `endswith`, `contains`, `equal`, `notequal`, `greaterthan`, `greaterthanorequal`, `lessthan`, `lessthanorequal`.

## Diacritics (Accent) Filtering

Set `ignoreAccent="true"` in `filterSettings` to control how accented characters are matched:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowFiltering="true" height="273">
    <e-grid-filterSettings ignoreAccent="true"></e-grid-filterSettings>
    <e-grid-columns>
        <e-grid-column field="Name" headerText="Name" width="100"></e-grid-column>
        <e-grid-column field="ShipName" headerText="Ship Name" width="100"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## Case Sensitivity

`filterSettings.enableCaseSensitivity` turns case-sensitive matching on or off. You can change it at runtime:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowFiltering="true" height="273px">
    <e-grid-filterSettings enableCaseSensitivity="false"></e-grid-filterSettings>
</ejs-grid>
<script>
    function onToggleCaseSensitive(args) {
        var grid = document.getElementById("grid").ej2_instances[0];
        grid.filterSettings.enableCaseSensitivity = args.checked;
    }
</script>
```

## Filter an Enum Column

Expose the enum as a string property, render a `DropDownList` in the column's `filterBarTemplate`, and call `filterByColumn` from its `change` event.

```csharp
public FileType Type { get; set; }
public string TypeText => Type.ToString();
```

```cshtml
@{
    var filterBarTemplate = new { create = "dropDownCreate", write = "dropDownWrite" };
}
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowFiltering="true" height="273px">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="100"></e-grid-column>
        <e-grid-column field="TypeText" headerText="File Type" width="170" filterBarTemplate=filterBarTemplate></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    var dropDown;
    var filterDropData = ['All', 'Base', 'Replace', 'Delta'];
    function dropDownCreate() {
        dropDown = document.createElement('select');
        dropDown.id = 'TypeFilter';
        filterDropData.forEach(function (type) {
            var option = document.createElement('option');
            option.value = type;
            option.innerText = type;
            dropDown.appendChild(option);
        });
        return dropDown;
    }
    function dropDownWrite() {
        var dropDownList = new ej.dropdowns.DropDownList({
            change: function (args) {
                var grid = document.getElementById("grid").ej2_instances[0];
                if (args.value !== 'All') {
                    grid.filterByColumn('TypeText', 'equal', args.value);
                } else {
                    grid.removeFilteredColsByField('TypeText');
                }
            }
        });
        dropDownList.appendTo(dropDown);
    }
</script>
```

## Get Filtered Records

`getFilteredRecords()` returns the records that match the current filters:

```javascript
var grid = document.getElementById("grid").ej2_instances[0];
var filteredData = grid.getFilteredRecords();
```

In `actionComplete`, the event arguments also carry `columns` (filtered columns), `currentFilterObject` and `currentFilteringColumn`.

## Prevent Filtering for a Column

Set `allowFiltering="false"` on the specific `<e-grid-column>`:

```cshtml
<e-grid-column field="OrderID" headerText="Order ID" allowFiltering="false" width="120"></e-grid-column>
```

## Date Range Filtering in the Filter Menu

Set `dateRanges` in the `filter` object of a date or datetime column to let users filter by a range in the filter menu dialog. This needs `<e-grid-filterSettings type="Menu">`.

| Property | Description |
|---|---|
| `enablePresets` | Shows preset ranges such as Today, This Month and Last Month in the dialog. |
| `presetMode` | Which presets to show when `enablePresets` is on: `Default` (built-in presets), `Custom` (only `customPresetRanges`) or `Both`. |
| `customPresetRanges` | Array of `{ label, start, end }` objects. Each preset needs all three. |

```cshtml
@{
    var dateFilter = new
    {
        dateRanges = new
        {
            enablePresets = true,
            presetMode = "Default",
            customPresetRanges = new object[] { }
        }
    };
}
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" allowPaging="true" allowFiltering="true">
    <e-grid-filterSettings type="Menu"></e-grid-filterSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="OrderDate" headerText="Order Date" width="150" type="date" format="yMd" filter="dateFilter"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

To change the settings at run time, assign a new `filter` object to the column and call `refreshColumns()`:

```javascript
var grid = document.getElementById('grid').ej2_instances[0];
var column = grid.getColumnByField('OrderDate');
column.filter = {
    dateRanges: {
        enablePresets: true,
        presetMode: 'Custom',
        customPresetRanges: [
            { label: 'Today', start: new Date(), end: new Date() }
        ]
    }
};
grid.refreshColumns();
```

---

## Advanced Filtering

Advanced filtering opens a Query Builder dialog where users combine several conditions with `and` / `or`. Set `allowAdvancedFiltering="true"` and add the `AdvancedFilter` toolbar item, which shows a **Filter** button. The docs say to inject the `AdvancedFilter` module.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="400px" allowAdvancedFiltering="true"
          toolbar="@(new List<string>() { "AdvancedFilter" })">
    <e-grid-columns>
        <e-grid-column field="TicketID" headerText="Ticket ID" textAlign="Right" width="120" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="Priority" headerText="Priority" width="130"></e-grid-column>
        <e-grid-column field="Status" headerText="Status" width="130"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Initial Advanced Filter

Define a rule, store it in `advancedFilterSettings.queryBuilderSettings.rule`, then apply it. This example shows only High priority tickets that are not Done:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.dataSource" height="400px" load="load" allowAdvancedFiltering="true"
          toolbar="@(new List<string>() { "AdvancedFilter" })">
    <e-grid-columns>
        <e-grid-column field="TicketID" headerText="Ticket ID" width="120" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="Priority" headerText="Priority" width="130"></e-grid-column>
        <e-grid-column field="Status" headerText="Status" width="130"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    var rule = {
        condition: 'and',
        rules: [
            { field: 'Status', label: 'Status', type: 'string', operator: 'notequal', value: 'Done' },
            { field: 'Priority', label: 'Priority', type: 'string', operator: 'equal', value: 'High' }
        ]
    };
    function load() {
        setTimeout(function () {
            var grid = document.getElementById('grid').ej2_instances[0];
            grid.setProperties({ advancedFilterSettings: { queryBuilderSettings: { rule: rule } } });
            grid.applyAdvancedFilter(rule);
        });
    }
</script>
```

### Advanced Filter Methods

| Method | Purpose |
|---|---|
| `openAdvancedFilterDialog()` | Opens the dialog. |
| `closeAdvancedFilterDialog()` | Closes the dialog. |
| `applyAdvancedFilter(rule)` | Applies a rule to the grid. |
| `clearAdvancedFilter()` | Clears the filter and restores the original data. |
| `getAdvancedFilter()` | Returns the current rule. |
| `setAdvancedFilter(rule)` | Sets a rule in the Query Builder without applying it. |

### Advanced Filter Events

| Event | Fires | Cancel behavior |
|---|---|---|
| `advancedFilterOpen` | The dialog opens. Arguments give the dialog and Query Builder. | None. |
| `advancedFilterClose` | The dialog closes. | `args.cancel = true` keeps it open. |
| `advancedFilterActionBegin` | Before a filter is applied or cleared. Arguments include the rule. | `args.cancel = true` stops the action. |
| `advancedFilterActionComplete` | After a filter is applied or cleared. | `args.cancel = true` keeps the dialog open. |

---

## Filtering Events

`actionBegin` and `actionComplete` fire before/after filtering. Detect with `args.requestType === 'filtering'`:

```javascript
function actionBegin(args) {
    if (args.requestType === 'filtering') {
        console.log('Filtering started for:', args.currentFilterObject);
    }
}

function actionComplete(args) {
    if (args.requestType === 'filtering') {
        console.log('Filtering done. Filtered rows:', args.rows.length);
    }
}
```

Assign events on `<ejs-grid>`:
```cshtml
<ejs-grid id="Grid" actionBegin="actionBegin" actionComplete="actionComplete">
```
