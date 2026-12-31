# Hierarchy Grid — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Rules](#rules)
- [Overview](#overview)
- [Basic Hierarchy Grid Setup](#basic-hierarchy-grid-setup)
- [Expand and Collapse Programmatically](#expand-and-collapse-programmatically)
- [Lazy Loading Child Data](#lazy-loading-child-data)
- [Bind with Different Field Names](#bind-with-different-field-names)
- [Expand a Child Grid Initially](#expand-a-child-grid-initially)
- [Add a Record in the Child Grid](#add-a-record-in-the-child-grid)
- [Template Column in the Child Grid](#template-column-in-the-child-grid)
- [Aggregates in the Child Grid](#aggregates-in-the-child-grid)
- [Get Parent Details in the Child Grid](#get-parent-details-in-the-child-grid)
- [Expand All with an External Button](#expand-all-with-an-external-button)
- [Hide the Expand Icon When There Are No Child Records](#hide-the-expand-icon-when-there-are-no-child-records)
- [Detail Row Events](#detail-row-events)
- [Hierarchy Grid with Paging](#hierarchy-grid-with-paging)

## Rules

> ⚠️ Use either `childGrid` or `detailTemplate` — not both at the same time.

## When to Use This

- Display hierarchical data with nested grids
- Show expandable parent-child relationships
- Load child data on demand (lazy loading)
- Implement multi-level data structures
- Combine hierarchy with paging and sorting

---

## Overview

A hierarchy grid renders a child grid for each parent row. Click the expand icon on a row to reveal child records related to that parent. This is ideal for master-detail data relationships.

---

## Basic Hierarchy Grid Setup

Define the parent grid and a `childGrid` configuration using C# in the controller/page model:

```cshtml
var ChildGrid = new Syncfusion.EJ2.Grids.Grid()
{
    DataSource = ViewBag.DataSource,
    QueryString = "EmployeeID",
    Columns = new List<Syncfusion.EJ2.Grids.GridColumn> {
        new Syncfusion.EJ2.Grids.GridColumn(){ Field="OrderID", HeaderText="Order ID", Width="120" },
        new Syncfusion.EJ2.Grids.GridColumn(){ Field="CustomerID", HeaderText="Customer ID", Width="150" },
        new Syncfusion.EJ2.Grids.GridColumn(){ Field="ShipCity", HeaderText="Ship City", Width="120" },
        new Syncfusion.EJ2.Grids.GridColumn(){ Field="ShipName", HeaderText="Ship Name", Width="130" },
    },
};

<ejs-grid id="Grid" dataSource="@ViewBag.dataSource" childGrid="@ViewBag.childGrid">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Expand and Collapse Programmatically

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];

// Expand row at index 2
grid.detailRowModule.expand(2);

// Collapse row at index 2
grid.detailRowModule.collapse(2);

// Expand all rows
grid.detailRowModule.expandAll();

// Collapse all rows
grid.detailRowModule.collapseAll();
```

---

## Lazy Loading Child Data

Bind child data from the parent row with the `detailDataBound` event. It fires when a row expands, and you filter the orders by the parent's `EmployeeID` and assign the result to the child grid:

```csharp
<ejs-grid id="Grid" dataSource="@ViewBag.EmployeeDataSource" childGrid="@ChildGrid" detailDataBound="detailDataBound" height="250">
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" textAlign="Right" width="80"></e-grid-column>
        <e-grid-column field="FirstName" headerText="Name" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

```javascript
function detailDataBound(args) {
    var ordersDataSource = @Html.Raw(JsonConvert.SerializeObject(ViewBag.DataSource));
    var employeeIdValue = args.data['EmployeeID'];
    var childGridData = new ej.data.DataManager(ordersDataSource).executeLocal(
        new ej.data.Query().where('EmployeeID', 'equal', employeeIdValue, true)
    );
    args.childGrid.query = new ej.data.Query();
    args.childGrid.dataSource = childGridData;        
}
```

To assign the whole child data source once instead, set `this.childGrid.dataSource` in the parent grid's `load` event, and keep `QueryString` on the child grid.

---

## Bind with Different Field Names

When the parent and child key fields differ, set the child's `QueryString` to the child field and set `parentKeyFieldValue` in the child `Load` event:

```cshtml
@{
    var ChildGrid = new Syncfusion.EJ2.Grids.Grid()
    {
        DataSource = ViewBag.DataSource,
        QueryString = "ID",
        Load = "load",
        Columns = new List<Syncfusion.EJ2.Grids.GridColumn> {
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="OrderID", HeaderText="Order ID", Width="120" },
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="CustomerID", HeaderText="Customer ID", Width="150" },
        },
    };
}
<ejs-grid id="Grid" dataSource="@ViewBag.EmployeeDataSource" childGrid="@ChildGrid" height="250">
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" textAlign="Right" width="80"></e-grid-column>
        <e-grid-column field="FirstName" headerText="Name" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function load() {
        this.parentDetails.parentKeyFieldValue = this.parentDetails.parentRowData['EmployeeID'];
    }
</script>
```

---

## Expand a Child Grid Initially

Call `expand` with a zero-based row index in the `dataBound` event:

```javascript
function dataBound() {
    this.detailRowModule.expand(2); // expands the third row
}
```

Set it with `dataBound="dataBound"` on `<ejs-grid>`.

---

## Add a Record in the Child Grid

Give the child grid a toolbar and edit settings. In its `ActionBegin` event, copy the parent key (`parentKeyFieldValue`) into the new record so it stays linked to the parent:

```cshtml
@{
    var ChildGrid = new Syncfusion.EJ2.Grids.Grid()
    {
        DataSource = ViewBag.DataSource,
        QueryString = "EmployeeID",
        Toolbar = new List<string> { "Add", "Edit", "Delete", "Update", "Cancel" },
        EditSettings = new Syncfusion.EJ2.Grids.GridEditSettings{ AllowAdding = true, AllowEditing = true, AllowDeleting = true },
        ActionBegin = "actionBegin",
        Columns = new List<Syncfusion.EJ2.Grids.GridColumn> {
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="OrderID", HeaderText="Order ID", Width="120", IsPrimaryKey=true },
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="EmployeeID", HeaderText="Employee ID", AllowEditing=false, Width="150" },
            new Syncfusion.EJ2.Grids.GridColumn(){ Field="ShipCity", HeaderText="Ship City", Width="120" },
        },
    };
}
<script>
    function actionBegin(args) {
        if (args.requestType === 'add') {
            var parentFieldValue = this.parentDetails?.parentKeyFieldValue;
            if (typeof parentFieldValue === 'number') {
                args.data.EmployeeID = parentFieldValue;
            }
        }
    }
</script>
```

---

## Template Column in the Child Grid

Set `Template` on a child `GridColumn` to render custom HTML:

```cshtml
new Syncfusion.EJ2.Grids.GridColumn(){ HeaderText="Employee Image", Template="#template", Width="120" },
```

```html
<script id="template" type="text/x-template">
    <div class="image">
        <img src="https://ej2.syncfusion.com/demos/src/grid/images/${EmployeeID}.png" alt="employee"/>
    </div>
</script>
```

---

## Aggregates in the Child Grid

Set `Aggregates` on the child grid to show footer values:

```cshtml
Aggregates = new List<Syncfusion.EJ2.Grids.GridAggregate>
{
    new Syncfusion.EJ2.Grids.GridAggregate
    {
        Columns = new List<Syncfusion.EJ2.Grids.GridAggregateColumn>
        {
            new Syncfusion.EJ2.Grids.GridAggregateColumn
            {
                Field = "Freight",
                Type = "Sum",
                Format = "C2",
                FooterTemplate = "Sum: ${Sum}"
            }
        }
    }
},
```

The child grid also needs a `Freight` column.

---

## Get Parent Details in the Child Grid

In the child grid `Created` event, `this` is the child grid. Read the parent row from `this.parentDetails.parentRowData`:

```javascript
function created() {
    var parentRowData = this.parentDetails.parentRowData;
    document.getElementById('message').innerHTML =
        `EmployeeID: ${parentRowData.EmployeeID}, FirstName: ${parentRowData.FirstName}, Title: ${parentRowData.Title}`;
}
```

Set `Created = "created"` on the child `Grid` object.

---

## Expand All with an External Button

```cshtml
<ejs-button id="expand" content="Expand All"></ejs-button>
<ejs-button id="collapse" content="Collapse All"></ejs-button>
```

```javascript
document.getElementById('expand').addEventListener('click', function () {
    document.getElementById("Grid").ej2_instances[0].detailRowModule.expandAll();
});
document.getElementById('collapse').addEventListener('click', function () {
    document.getElementById("Grid").ej2_instances[0].detailRowModule.collapseAll();
});
```

> Avoid `expandAll` and `collapseAll` on large data sets. The UI takes a long time to update.

---

## Hide the Expand Icon When There Are No Child Records

In the parent `rowDataBound` event, find the child records. If there are none, clear the first cell and give it a custom class:

```javascript
function rowDataBound(args) {
    var ordersDataSource = @Html.Raw(JsonConvert.SerializeObject(ViewBag.DataSource));
    var parentData = (args.data)['EmployeeID'];
    var childRecord = new ej.data.DataManager(ordersDataSource).executeLocal(new ej.data.Query().where('EmployeeID', 'equal', parentData, true));
    if (childRecord.length === 0) {
        var cellElement = args.row.querySelector('td');
        cellElement.innerHTML = ' ';
        cellElement.className = 'e-customizedexpandcell';
    }
}
```

```css
.e-row[aria-selected="true"] .e-customizedexpandcell {
    background-color: #e0e0e0;
}
.e-grid.e-gridhover tr[role='row']:hover {
    background-color: #eee;
}
```

The page needs `@using Newtonsoft.Json;`.

---

## Detail Row Events

`detailExpand` and `detailCollapse` fire before a row expands or collapses. Set `args.cancel = true` to stop the action:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.EmployeeDataSource" childGrid="@ChildGrid" detailExpand="detailExpand" detailCollapse="detailCollapse">
```

```javascript
function detailExpand(args) {
    if (args.rowData.FirstName === 'Nancy') {
        args.cancel = true;
    }
}
function detailCollapse(args) {
    if (args.rowData.FirstName === 'Andrew') {
        args.cancel = true;
    }
}
```

---

## Hierarchy Grid with Paging

Enable paging on both parent and child grids independently:

```csharp
<ejs-grid id="Grid" dataSource="@ViewBag.EmployeeDataSource" childGrid="@ChildGrid" height="250">
    <e-grid-pagesettings pageSize=5>
    </e-grid-pagesettings>
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" textAlign="Right" width="80"></e-grid-column>
        <e-grid-column field="FirstName" headerText="Name" width="120"></e-grid-column>        
    </e-grid-columns>
</ejs-grid>
```

> Each expanded child grid has its own pager and state. Collapsing a row resets the child grid's state.
