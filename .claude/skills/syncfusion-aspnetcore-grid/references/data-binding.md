# Data Binding — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Local Data Binding](#local-data-binding)
- [DataTable Binding](#datatable-binding)
- [Remote Data Binding](#remote-data-binding)
- [OData Adaptor](#odata-adaptor)
- [WebAPI Adaptor](#webapi-adaptor)
- [URL Adaptor](#url-adaptor)
- [Loading Indicator](#loading-indicator)
- [Refresh Data Programmatically](#refresh-data-programmatically)
- [Change Data Source or Columns Dynamically](#change-data-source-or-columns-dynamically)
- [DataTable With On-Demand Actions](#datatable-with-on-demand-actions)
- [DataTable With CRUD Operations](#datatable-with-crud-operations)
- [Prevent Local Time Zone Conversion for Date Columns](#prevent-local-time-zone-conversion-for-date-columns)
- [Custom Headers With a Custom Adaptor](#custom-headers-with-a-custom-adaptor)
- [Troubleshooting: Rows Render Without Data](#troubleshooting-rows-render-without-data)

## When to Use This

- Bind grid to local arrays or collections
- Connect to remote APIs and Web services
- Use OData or URL adaptors
- Implement DataManager for data operations
- Display loading indicators during data fetch
- Refresh grid data programmatically

## ⚠️ Data Source Selection Rule — Choose the Right Approach

**Always default to local data (IEnumerable/List<T>) unless the requirement explicitly mentions a remote API, REST endpoint, or server-side data source.**

| Scenario | Use | How |
|----------|-----|-----|
| Data is provided inline, hardcoded, or from a local source (database query in controller) | **Local IEnumerable** | `dataSource="@ViewBag.Data"` or strongly-typed model property |
| Requirement explicitly mentions REST API, remote URL, OData endpoint, or server-side data source | **DataManager** | `<e-datamanager url="..." adaptor="..." />` |

- ✅ **Local IEnumerable/List<T>**: Used when data is queried from the database in the controller and passed to the view. No remote HTTP calls needed.
- ✅ **DataManager**: Used **only** when the requirement explicitly mentions connecting to a REST API, remote URL, OData service, or external data source.
- ❌ **Never** use `DataManager` with a remote URL when the requirement asks for local/static data — it will cause data loading errors if the URL does not exist or the endpoint is not accessible.

## Overview

The Grid binds data using the `dataSource` property, which accepts:
- An `IEnumerable` / `List<T>` for local data (recommended for most scenarios)
- A `DataManager` instance for remote data (REST APIs, OData services, only when required)

## Local Data Binding

Assign a C# collection directly to `dataSource` via `ViewBag` or strongly-typed model:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

```csharp
// Controller or PageModel
ViewBag.DataSource = OrdersDetails.GetAllRecords();
```

## DataTable Binding

Bind a `DataTable` from server-side by serializing it:

```cshtml
<ejs-grid id="grid" dataSource=((System.Data.DataTable)ViewBag.DataSource) allowPaging="true">      
  <e-grid-columns>
    <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
    <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
  </e-grid-columns>
</ejs-grid>
```

```csharp
public void OnGet()
{
    DataTable ordersTable = new DataTable("Orders");
    ordersTable.Columns.AddRange(new DataColumn[5]
    {
        new DataColumn("OrderID", typeof(long)),
        new DataColumn("CustomerID", typeof(string)),
    });
    ordersTable.Rows.Add(10001, "ALFKI");
    ordersTable.Rows.Add(10002, "ANATR");
    ViewData["DataSource"] = ordersTable
}
```

## Remote Data Binding

Use `<e-data-manager>` tag helper inside `<ejs-grid>` to connect to a remote service:

```cshtml
<ejs-grid id="Grid" allowPaging="true">
    <e-data-manager url="/Home/UrlDatasource" adaptor="UrlAdaptor"></e-data-manager>
    <e-grid-pagesettings pageSize="10"></e-grid-pagesettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## OData Adaptor

Connect to an OData v4 endpoint:

```cshtml
<ejs-grid id="Grid" allowPaging="true">
    <e-data-manager url="url"
                    adaptor="ODataV4Adaptor" crossDomain="true"></e-data-manager>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## WebAPI Adaptor

Connect to a Web API controller:

```cshtml
<ejs-grid id="Grid" allowPaging="true">
    <e-data-manager url="/api/Orders" adaptor="WebApiAdaptor"></e-data-manager>
    <e-grid-pagesettings pageSize="10"></e-grid-pagesettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

Server-side controller must return `DataResult` with `result` and `count`:

```csharp
public IActionResult Get([FromQuery] DataManagerRequest dm)
{
    var data = OrdersDetails.GetAllRecords();
    IEnumerable<OrdersDetails> DataSource = data;
    DataOperations operation = new DataOperations();
    if (dm.Search != null && dm.Search.Count > 0) DataSource = operation.PerformSearching(DataSource, dm.Search);
    if (dm.Sorted != null && dm.Sorted.Count > 0) DataSource = operation.PerformSorting(DataSource, dm.Sorted);
    if (dm.Where != null && dm.Where.Count > 0) DataSource = operation.PerformFiltering(DataSource, dm.Where, dm.Where[0].Operator);
    int count = DataSource.Cast<OrdersDetails>().Count();
    if (dm.Skip != 0) DataSource = operation.PerformSkip(DataSource, dm.Skip);
    if (dm.Take != 0) DataSource = operation.PerformTake(DataSource, dm.Take);
    return dm.RequiresCounts ? Json(new { result = DataSource, count }) : Json(DataSource);
}
```

## URL Adaptor

Use for custom endpoints that accept DataManager query parameters:

```cshtml
<e-data-manager url="/Home/UrlDatasource" adaptor="UrlAdaptor"></e-data-manager>
```

## Loading Indicator

Show a loading animation while data fetches. Supports `Spinner` (default) or `Shimmer`:

Set via tag helper:
```cshtml
<ejs-grid id="Grid">
    <e-grid-loadingindicator indicatorType="Shimmer"></e-grid-loadingindicator>
</ejs-grid>
```

## Refresh Data Programmatically

To update the grid's data at runtime, reassign the `dataSource` property and call `refresh()`:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.dataSource = newDataArray;
grid.refresh();
```

To add or delete records in the current `dataSource` array, change the array and then call `setProperties`:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.dataSource.unshift(newRecord);      // Add a record.
grid.dataSource.splice(selectedRow, 1);  // Delete a record.
grid.setProperties({ dataSource: grid.dataSource });
```

## Change Data Source or Columns Dynamically

`changeDataSource(data, columns)` replaces the data source, the columns, or both. Both arguments are optional. Existing sorting, filtering, grouping, aggregates and search are reset.

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
var newColumns = [
    { field: 'OrderID', headerText: 'Order ID', textAlign: 'Right', width: 125 },
    { field: 'CustomerID', headerText: 'Customer ID', width: 125 }
];
grid.changeDataSource(newData, newColumns); // Change data and columns.
grid.changeDataSource(null, newColumns);    // Change columns only.
grid.changeDataSource(newData);             // Change data only; columns are generated from the data.
```

To pass server data from a view, serialize it with `@Html.Raw(JsonConvert.SerializeObject(ViewBag.DataSource))` (add `@using Newtonsoft.Json`). A column whose field is missing from the data renders empty cells. Grid state persistence does not support `changeDataSource`.

## DataTable With On-Demand Actions

Bind the grid to a `UrlAdaptor` data manager so sorting, filtering, searching and paging run on the server:

1. Convert the `DataTable` to an `IEnumerable` with `AsEnumerable().Select(...)`.
2. Apply `DataOperations` methods (`PerformSearching`, `PerformSorting`, `PerformFiltering`, `PerformSkip`, `PerformTake`) to the `DataManagerRequest`.
3. Return `new { result, count }` when `RequiresCounts` is true.

```cshtml
@{
    string fullUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}{Request.Path}";
}
@Html.AntiForgeryToken()
<ejs-grid id="grid" allowPaging="true" allowSorting="true" allowFiltering="true" load="gridLoad">
    <e-data-manager url="@fullUrl?handler=UrlDatasource" adaptor="UrlAdaptor"></e-data-manager>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function gridLoad() {
        this.dataSource.dataSource.headers = [{ 'XSRF-TOKEN': document.querySelector('input[type="hidden"][name="__RequestVerificationToken"]').value }];
    }
</script>
```

```csharp
public ActionResult OnPostUrlDatasource([FromBody] DataManagerRequest dm)
{
    IEnumerable DataSource = ordersTable.AsEnumerable().Select(row => new
    {
        OrderID = row.Field<long>("OrderID"),
        CustomerID = row.Field<string>("CustomerID")
    });
    DataOperations operation = new DataOperations();
    if (dm.Search != null && dm.Search.Count > 0) DataSource = operation.PerformSearching(DataSource, dm.Search);
    if (dm.Sorted != null && dm.Sorted.Count > 0) DataSource = operation.PerformSorting(DataSource, dm.Sorted);
    if (dm.Where != null && dm.Where.Count > 0) DataSource = operation.PerformFiltering(DataSource, dm.Where, dm.Where[0].Operator);
    int count = DataSource.Cast<object>().Count();
    if (dm.Skip != 0) DataSource = operation.PerformSkip(DataSource, dm.Skip);
    if (dm.Take != 0) DataSource = operation.PerformTake(DataSource, dm.Take);
    return dm.RequiresCounts ? new JsonResult(new { result = DataSource, count }) : new JsonResult(DataSource);
}
```

## DataTable With CRUD Operations

Set `insertUrl`, `updateUrl` and `removeUrl` on `<e-data-manager>` and enable editing. Use `ExpandoObject` as the parameter type for insert and update, because the payload is dynamic. Mark one column with `isPrimaryKey="true"`.

```cshtml
<ejs-grid id="grid" allowPaging="true" load="gridLoad" toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-data-manager url="@fullUrl?handler=UrlDatasource" insertUrl="@fullUrl?handler=Insert" updateUrl="@fullUrl?handler=Update" removeUrl="@fullUrl?handler=Delete" adaptor="UrlAdaptor"></e-data-manager>
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="140"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="140"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

```csharp
public JsonResult OnPostInsert([FromBody] ExpandoObject value) { /* read value["value"] as JsonElement and add a DataRow */ return new JsonResult(value); }
public JsonResult OnPostUpdate([FromBody] ExpandoObject value) { /* find the row by OrderID and update its columns */ return new JsonResult(value); }
public JsonResult OnPostDelete([FromBody] CRUDModel key) { /* remove the row where OrderID == key.key */ return new JsonResult(key); }

public class CRUDModel
{
    public string? action { get; set; }
    public string? keyColumn { get; set; }
    public int? key { get; set; }
    public IDictionary<string, object>? @params { get; set; }
}
```

## Prevent Local Time Zone Conversion for Date Columns

By default the grid converts date values to the client's local time zone. To show dates exactly as the server sent them, set `ej.data.DataUtil.serverTimezoneOffset` to `0` before the data loads (for example in the grid `load` event), then reassign the data manager and refresh when you change it at runtime:

```javascript
function load() {
    ej.data.DataUtil.serverTimezoneOffset = 0;
}
```

## Custom Headers With a Custom Adaptor

Extend `WebApiAdaptor` and set headers in `beforeSend`:

```cshtml
<ejs-grid id="CustomAdaptor" allowPaging="true" created="created">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="150" textAlign="Right"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function created() {
        class CustomAdaptor extends ej.data.WebApiAdaptor {
            beforeSend(args, xhr, settings) {
                xhr.withCredentials = true;
                super.beforeSend(args, xhr, settings);
                xhr.headers.set('Syncfusion', true); // Add custom headers here.
            }
        }
        var grid = document.querySelector('#CustomAdaptor').ej2_instances[0];
        grid.dataSource = new ej.data.DataManager({
            url: 'https://services.syncfusion.com/js/production/api/orders',
            adaptor: new CustomAdaptor()
        });
    }
</script>
```

## Troubleshooting: Rows Render Without Data

ASP.NET Core returns JSON with camelCase property names by default, so the property `OrderID` arrives as `orderID` and does not match the column `field`. Keep the original names with `DefaultContractResolver`. On ASP.NET Core 3.0 or later, install `Microsoft.AspNetCore.Mvc.NewtonsoftJson` first:

```csharp
services.AddMvc().AddNewtonsoftJson(options =>
{
    options.SerializerSettings.ContractResolver = new DefaultContractResolver();
});
```
