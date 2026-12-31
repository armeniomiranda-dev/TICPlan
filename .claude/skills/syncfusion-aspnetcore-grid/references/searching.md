# Searching — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Search Toolbar](#enable-search-toolbar)
- [Search Settings](#search-settings)
- [Search by Specific Columns](#search-by-specific-columns)
- [Search Operators](#search-operators)
- [Search Modes](#search-modes)
- [Search Formatted Column Values](#search-formatted-column-values)
- [Search with Multiple Keywords](#search-with-multiple-keywords)
- [Highlight Search Text](#highlight-search-text)
- [Programmatic Search](#programmatic-search)
- [Clear Search](#clear-search)
- [Search Events](#search-events)

## When to Use This

- Enable full-text search across grid data
- Add search toolbar to grid
- Filter by specific columns
- Implement programmatic search
- Handle search events

---

## Enable Search Toolbar

Add `Search` to the toolbar to display a search input box:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          toolbar="@(new List<string>() { "Search" })">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Search Settings

Configure search behavior with `<e-grid-searchsettings>`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          toolbar="@(new List<string>() { "Search" })">
    <e-grid-searchsettings ignoreCase="true" operator="contains"></e-grid-searchsettings>
</ejs-grid>
```

| Property | Type | Description |
|---|---|---|
| `fields` | string[] | Columns to search in (default: all) |
| `operator` | string | `contains` (default), `startswith`, `endswith`, `wildcard`, `like`, `equal`, `notequal` |
| `ignoreCase` | boolean | Case-insensitive search |
| `ignoreAccent` | boolean | Ignore diacritical marks |
| `key` | string | Initial search term on load |
| `mode` | string | `Default` or `Immediate` (see Search Modes) |
| `immediateModeDelay` | number | Delay in milliseconds before search runs in `Immediate` mode |

---

## Search by Specific Columns

Limit search to specific fields using `fields`:

```cshtml
<e-grid-searchsettings fields="@(new string[] { "CustomerID", "ShipCity" })" operator="startswith"></e-grid-searchsettings>
```

---

## Search Operators

`searchSettings.operator` sets how the search key is compared. The default is `contains`.

| Operator | Behavior |
|---|---|
| `startswith` | Value begins with the key |
| `endswith` | Value ends with the key |
| `contains` | Value contains the key |
| `wildcard` | Matches one or more patterns that use the `*` symbol |
| `like` | Matches a single pattern that uses the `%` symbol |
| `equal` | Value equals the key |
| `notequal` | Value does not equal the key |

Change the operator at run time:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.searchSettings.operator = 'wildcard';
```

---

## Search Modes

`searchSettings.mode` controls when the search runs:

- `Default`: runs when the user presses Enter or clicks the search button.
- `Immediate`: runs while the user types, after `immediateModeDelay` milliseconds.

Switch modes at run time:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.searchSettings = {
    mode: 'Immediate',
    immediateModeDelay: 1500
};
```

---

## Search Formatted Column Values

By default, search compares the raw cell data. To search the text users see (for example, a `C2` currency value), cancel the search in `actionBegin`. Convert the search string with `grid.valueFormatterService.fromView` for each column, then build an OR predicate and assign it to `grid.query`:

```html
<ejs-grid id="Search" dataSource="@ViewBag.datasource" toolbar="@(new List<string>() { "Search"})" actionBegin="actionBegin" keyPressed="keyPressed">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="120"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" textAlign="Right" format="C2" width="120"></e-grid-column>
        <e-grid-column field="OrderDate" headerText="Order Date" format="yMd" textAlign="Right" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function actionBegin(args) {
        if (args.requestType == 'searching') {
            var grid = document.getElementById("Search").ej2_instances[0];
            args.cancel = true;
            setTimeout(() => {
                var columns = grid.getColumns();
                var predicate = null;
                for (var i = 0; i < columns.length; i++) {
                    var val = grid.valueFormatterService.fromView(
                        args.searchString, columns[i].getParser(), columns[i].type);
                    if (val) {
                        if (predicate == null) {
                            predicate = new ej.data.Predicate(columns[i].field, 'contains', val, true, true);
                        } else {
                            predicate = predicate.or(columns[i].field, 'contains', val, true, true);
                        }
                    }
                }
                grid.query = new ej.data.Query().where(predicate);
            }, 200);
        }
    }
    function keyPressed(args) {
        // Reset the query when Enter is pressed on an empty search box
        if (args.key == 'Enter' && args.target && args.target.closest('.e-search') && args.target.value == '') {
            args.cancel = true;
            document.getElementById("Search").ej2_instances[0].query = new ej.data.Query();
        }
    }
</script>
```

---

## Search with Multiple Keywords

To match several comma-separated keywords, build a `Predicate` per keyword and column in `actionBegin`, join them with `or`, and assign the result to `grid.query`. The complete working sample, including the `actionComplete` handler that restores the search box text and clears the query, is on the staging docs Searching page. The core of `actionBegin`:

```javascript
function actionBegin(args) {
    if (args.requestType == 'searching') {
        var grid = document.getElementById("Search").ej2_instances[0];
        const keys = args.searchString.split(',');
        var predicate = null;
        if (keys.length > 1 && grid.searchSettings.key !== '') {
            keys.forEach((key) => {
                grid.getColumns().forEach((column) => {
                    var p = new ej.data.Predicate(column.field, 'contains', key, true);
                    predicate = predicate ? predicate.or(p) : p;
                });
            });
            grid.query = new ej.data.Query().where(predicate);
            grid.searchSettings.key = '';
            grid.refresh();
        }
    }
}
```

---

## Highlight Search Text

Store the search string in `actionBegin`, then wrap matches in a styled `span` in `queryCellInfo`:

```html
<ejs-grid id="grid" dataSource="@ViewBag.datasource" toolbar="@(new List<string>() { "Search"})" actionBegin="onActionBegin" queryCellInfo="onQueryCellInfo">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="90"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="100"></e-grid-column>
        <e-grid-column field="ShipName" headerText="Ship Name" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    let key = '';
    function onActionBegin(args) {
        if (args.requestType === 'searching') {
            this.key = args.searchString.toLowerCase();
        }
    }
    function onQueryCellInfo(args) {
        if (this.key !== '') {
            var cellContent = args.data[(args.column).field];
            var parsedContent = cellContent.toString().toLowerCase();
            if (parsedContent.includes(this.key)) {
                var i = 0;
                var searchStr = '';
                while (i < this.key.length) {
                    var index = parsedContent.indexOf(this.key[i]);
                    searchStr = searchStr + cellContent.toString()[index];
                    i++;
                }
                args.cell.innerHTML = args.cell.innerText.replaceAll(
                    searchStr, "<span class='customcss'>" + searchStr + '</span>');
            }
        }
    }
</script>
<style>
    .customcss { background-color: yellow; }
</style>
```

---

## Programmatic Search

Use the `search()` method to trigger search from external input:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.search('London');
```

Example with external text box:
```javascript
document.getElementById('searchBtn').onclick = function() {
    var searchVal = document.getElementById('searchInput').value;
    document.getElementById('Grid').ej2_instances[0].search(searchVal);
};
```

---

## Clear Search

Clear the current search term:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.searchSettings.key = '';
```

Or call:
```javascript
grid.search('');
```

---

## Search Events

Detect search via `actionBegin` / `actionComplete` with `requestType === 'searching'`:

```javascript
function actionBegin(args) {
    if (args.requestType === 'searching') {
        console.log('Search term:', args.searchString);
    }
}

function actionComplete(args) {
    if (args.requestType === 'searching') {
        console.log('Search complete:', args.searchString);
    }
}
```
