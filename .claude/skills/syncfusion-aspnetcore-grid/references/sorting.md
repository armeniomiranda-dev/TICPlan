# Sorting in ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Enable Sorting](#enable-sorting)
- [Multi-Column Sorting](#multi-column-sorting)
- [Initial Sorting](#initial-sorting)
- [Prevent Sorting](#prevent-sorting)
- [Sort Order](#sort-order)
- [Touch Interaction](#touch-interaction)
- [Custom Sort Comparer](#custom-sort-comparer)
- [Sort Null Values](#sort-null-values)
- [Foreign Key Column Sorting](#foreign-key-column-sorting)
- [Culture-Based Sorting](#culture-based-sorting)
- [Customize Sort Icon](#customize-sort-icon)
- [Sort Columns Externally](#sort-columns-externally)
- [Sorting Events](#sorting-events)

## When to Use This

- Enable sorting by clicking column headers
- Implement multi-column sorting
- Set initial sort order
- Create custom sort comparers
- Handle sort events

## Overview

Sorting enables users to arrange data in ascending or descending order by clicking column headers. It supports single-column and multi-column sorting with custom sort logic.

## Enable Sorting

Set `allowSorting="true"` on the grid. Click a column header to sort it. See Sort Order for the click cycle:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" format="C2" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

> To disable sorting for a specific column, set `allowSorting="false"` on `<e-grid-column>`.

## Multi-Column Sorting

Set `allowSorting="true"` and `allowMultiSorting="true"`, then hold **Ctrl** and click multiple column headers:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true" allowMultiSorting="true">
    <e-grid-columns>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="150"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" format="C2" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

> Clear multi-column sort on a single column: **Shift + left click** the column header.

## Initial Sorting

Apply sorting on first render by passing a list of `field` and `direction` pairs to `<e-grid-sortsettings columns>`:

```cshtml
@{
    List<object> sortOptions = new List<object>();
    sortOptions.Add(new { field = "OrderDate", direction = "Descending" });
    sortOptions.Add(new { field = "CustomerID", direction = "Ascending" });
}
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true" allowMultiSorting="true">
    <e-grid-sortsettings columns="sortOptions"></e-grid-sortsettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="OrderDate" headerText="Order Date" format="yMd" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" format="C2" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## Prevent Sorting

To prevent sorting for a specific column, set `allowSorting="false"`:

```cshtml
<e-grid-column field="OrderID" headerText="Order ID" allowSorting="false" width="120"></e-grid-column>
```

## Sort Order

The click cycle is ascending, then descending, then none. The first click sorts ascending, the second sorts descending, and the third clears the sort.

---

## Touch Interaction

On touch devices, tapping a column header sorts that column and shows a popup for multi-column sorting. Tap the popup, then tap the other headers to add them to the sort. The popup appears only when both `allowSorting` and `allowMultiSorting` are `true`.

---

## Custom Sort Comparer

Set `sortComparer` on a column to the name of a JavaScript function. It works like an `Array.sort` comparer: return a negative number, `0` or a positive number. In Razor, pass the name through an `Object` variable:

```cshtml
@{
    Object sortComparer = "sortComparer";
}
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true">
    <e-grid-columns>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150" sortComparer=sortComparer></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function sortComparer(reference, comparer) {
        if (reference < comparer) return -1;
        if (reference > comparer) return 1;
        return 0;
    }
</script>
```

---

## Sort Null Values

By default, null values appear at the top in descending order and at the bottom in ascending order. To keep them at the bottom in both directions, record the direction in `actionBegin` and use it in `sortComparer`:

```cshtml
@{
    Object sortComparer = "sortComparer";
}
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true" actionBegin="actionBegin">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="100"></e-grid-column>
        <e-grid-column field="OrderDate" headerText="Order Date" format="yMd" sortComparer=sortComparer width="130"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    var action;
    function actionBegin(args) {
        if (args.requestType == "sorting") {
            action = args.direction;
        }
    }
    function sortComparer(reference, comparer) {
        var sortAsc = action === "Ascending";
        if (sortAsc && reference === null) return 1;
        else if (sortAsc && comparer === null) return -1;
        else if (!sortAsc && reference === null) return -1;
        else if (!sortAsc && comparer === null) return 1;
        else return reference - comparer;
    }
</script>
```

---

## Foreign Key Column Sorting

Enable a foreign key column with `dataSource`, `foreignKeyField` and `foreignKeyValue` on the column.

- **Local data:** the grid sorts by the text of the `foreignKeyValue` field.
- **Remote data:** the grid sends the `foreignKeyField` name to the server in the sort request. The server must sort and return the data.

Local data example. `CustomerID` shows `ContactName` from the foreign data and sorts by that text:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.dataSource" allowSorting="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" foreignKeyValue="ContactName" foreignKeyField="CustomerID" dataSource="@ViewBag.customerData" width="150"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

For the remote case, handle `request.Sorted` in your `UrlAdaptor` action (see the staging docs Sorting page for the full server code).

---

## Culture-Based Sorting

Set the grid `locale` and give each column a `sortComparer` that uses `Intl.Collator` for strings. The comparer receives the sort order as a third argument:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.dataSource" allowSorting="true" locale="ar">
    <e-grid-columns>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150" sortComparer=sortComparer></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function sortComparer(reference, comparer, sortOrder) {
        const referenceDate = new Date(reference);
        const comparerDate = new Date(comparer);
        if (typeof reference === 'number' && typeof comparer === 'number') {
            return sortOrder === 'Ascending' ? comparer - reference : reference - comparer;
        } else if (!isNaN(referenceDate.getTime()) && !isNaN(comparerDate.getTime())) {
            return sortOrder === 'Ascending' ? comparerDate.getTime() - referenceDate.getTime() : referenceDate.getTime() - comparerDate.getTime();
        } else {
            const stringComparator = new Intl.Collator(undefined, { sensitivity: 'variant', usage: 'sort' });
            const comparisonResult = stringComparator.compare(String(reference), String(comparer));
            return sortOrder === 'Ascending' ? -comparisonResult : comparisonResult;
        }
    }
</script>
```

> The docs sample also calls `ej.base.setCulture('ar')`, `setCurrencyCode('QAR')` and loads the CLDR JSON files before the grid renders. Load the CLDR data your locale needs.

---

## Customize Sort Icon

Override `.e-icon-ascending` and `.e-icon-descending` with your own `content`:

```css
.e-grid .e-icon-ascending::before {
    content: '\e822';
}
.e-grid .e-icon-descending::before {
    content: '\e7fe';
}
```

---

## Sort Columns Externally

Use grid methods to control sorting from your own UI:

```html
<button onclick="addSort()">Sort by OrderID</button>
<button onclick="removeSort()">Remove OrderID sort</button>
<button onclick="clearAll()">Clear all sorting</button>
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true"></ejs-grid>

<script>
    var grid = document.getElementById('Grid').ej2_instances[0];

    function addSort() {
        grid.sortColumn('OrderID', 'Ascending', true);  // columnName, direction, isMultiSort
    }

    function removeSort() {
        grid.removeSortColumn('OrderID');  // removes the sort on one column
    }

    function clearAll() {
        grid.clearSorting();  // removes the sort on every column
    }
</script>
```

---

## Sorting Events

`actionBegin` fires before sorting and `actionComplete` fires after. Check `args.requestType === 'sorting'`. Set `args.cancel = true` in `actionBegin` to stop the sort:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true" actionBegin="actionBegin" actionComplete="actionComplete">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function actionBegin(args) {
        if (args.requestType === 'sorting' && args.columnName === 'OrderID') {
            args.cancel = true;  // block sorting on OrderID
        }
    }

    function actionComplete(args) {
        if (args.requestType === 'sorting' && args.columnName !== undefined) {
            console.log('Sorted column:', args.columnName);
        }
    }
</script>
```
