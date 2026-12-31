# Performance Tips — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Loading Large Datasets](#loading-large-datasets)
- [Column Templates Instead of Events](#column-templates-instead-of-events)
- [Individual Scripts and CSS](#individual-scripts-and-css)
- [Update Cells Without Server Calls](#update-cells-without-server-calls)
- [Server-Side Data Operations with Adaptors](#server-side-data-operations-with-adaptors)
- [MaxJsonLength Error](#maxjsonlength-error)
- [Excel Row Limit](#excel-row-limit)

## When to Use This

- The grid loads slowly with many rows or many columns
- You bind large data or run data operations on the server

## Loading Large Datasets

A grid renders one DOM element per cell. 10 rows and 10 columns means 100 elements. Render only a limited number of rows and columns.

| Technique | Use it when | Details |
|---|---|---|
| Paging | You can show data in pages | [paging.md](paging.md) |
| Virtual scrolling | You have many rows and want continuous scrolling. Only the rows in the viewport render. | [scrolling.md](scrolling.md) |
| Infinite scrolling | You want to load data on demand. A new block loads each time the scrollbar reaches the end. | [scrolling.md](scrolling.md) |
| Column virtualization | The grid has many columns. Only columns in the viewport render, and the user scrolls horizontally. | [scrolling.md](scrolling.md) |
| DOM virtualization | You want only the visible rows in the DOM | [dom-virtualization.md](dom-virtualization.md) |

You can enable row and column virtualization together. The docs also have a section on the browser height limitation in virtual scrolling and its solution, in the virtual scrolling page.

## Column Templates Instead of Events

To show images or custom elements in cells, use a column template. Do not use `rowDataBound` or `queryCellInfo` for this. Those events run for every row and cell, which slows rendering. Elements added in them can also persist and make rendering slower over time. See [columns.md](columns.md) and [cell.md](cell.md).

## Individual Scripts and CSS

`ej2.min.js` contains the scripts of all Syncfusion components, so it is slow to load. Use the Custom Resource Generator (CRG) at `https://crg.syncfusion.com/` to download scripts and CSS for only the components and modules you use. This speeds up the first render.

## Update Cells Without Server Calls

For live updates, use `setCellValue`. It changes the cell in the UI only and does not touch the database. This works even when the data came from the server.

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.setCellValue(1001, 'Freight', 45.5); // primary key value, field name, new value
```

## Server-Side Data Operations with Adaptors

The grid supports adaptors (OData, ODataV4, WebApi, Url and others) with `DataManager` to bind remote data. For filtering, sorting and paging, the grid sends action queries that match the adaptor. Your application must handle these actions and return the processed data. Process the data in this order:

1. Filtering
2. Sorting
3. Aggregates
4. Paging
5. Grouping

See [adaptors.md](adaptors.md).

## MaxJsonLength Error

Data moves between client and server as JSON. A very large result can fail to serialize. Raise the maximum length in `web.config`:

```xml
<configuration>
   <system.web.extensions>
       <scripting>
           <webServices>
               <jsonSerialization maxJsonLength="25000000"/>
           </webServices>
       </scripting>
   </system.web.extensions>
</configuration>
```

Or set it where you serialize:

```csharp
var serializer = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
```

## Excel Row Limit

An Excel sheet holds at most 1,048,576 rows, so you cannot export millions of records to Excel. Export to CSV or another format that handles large data. See [excel-export.md](excel-export.md).
