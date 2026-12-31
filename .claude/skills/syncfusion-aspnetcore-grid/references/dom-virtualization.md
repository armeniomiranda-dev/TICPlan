# DOM Virtualization in ASP.NET Core Grid

## Table of Contents
- [Rules](#rules)
- [What is DOM Virtualization](#what-is-dom-virtualization)
- [When to Use](#when-to-use)
- [Quick Start](#quick-start)
- [Basic Setup](#basic-setup)
- [Configuration](#configuration)
- [Best Practices](#best-practices)
- [Troubleshooting](#troubleshooting)

## Rules

> ⚠️ **Fixed Height Required** — You must set a fixed `height` on the Grid. Virtualization cannot work without knowing the viewport size.

> ⚠️ **Pagination** — For local data, use either virtualization or pagination. The docs sample for remote data combines them (see [Viewport Row Model](#viewport-row-model)).

## What is DOM Virtualization

Only show rows the user can see right now. Hide all other rows.

Instead of creating 100,000 HTML elements for 100,000 rows, virtualization only creates elements for rows visible on screen (~30-50 rows). When the user scrolls, the Grid removes old rows and adds new ones.

**Without virtualization:**
- 100,000 rows = 100,000 DOM elements
- Browser must render all of them
- Slow and uses lots of memory

**With virtualization:**
- 100,000 rows = only ~50 DOM elements at a time
- Browser renders only visible rows
- Fast scrolling and less memory used

## When to Use

**Use virtualization when:**
- ✅ You have 1,000+ rows of data
- ✅ All data is already loaded in memory (not fetched from server)
- ✅ User needs to scroll through data quickly

## Quick Start

The simplest way to enable virtualization:

```cshtml
@using Syncfusion.EJ2.Grids

@{
    var data = new List<object>
    {
        new { EmployeeID = 1, Name = "John", Department = "HR" },
        new { EmployeeID = 2, Name = "Sarah", Department = "IT" }
    };
}
<ejs-grid id="Grid"
          dataSource="data"
          enableDomVirtualization="true"
          height="500">

    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="ID" width="80"></e-grid-column>
        <e-grid-column field="Name" headerText="Name" width="150"></e-grid-column>
    </e-grid-columns>

</ejs-grid>
```

**Two required steps:**
1. Set `height="500"` - Grid needs a fixed height to know how many rows to show
2. Add `enableDomVirtualization="true"` - Turns on virtualization

## Basic Setup

### Simple Example with 100,000 Rows

```cshtml
@using Syncfusion.EJ2.Grids
@{
    var largeData = new List<object>();
    for (int i = 0; i < 100000; i++)
    {
        largeData.Add(new
        {
            id = i + 1,
            name = $"Employee {i + 1}",
            salary = new Random().Next(0, 100000)
        });
    }
}
<ejs-grid id="Grid"
          dataSource="largeData"
          enableDomVirtualization="true"
          height="600">

    <e-grid-columns>
        <e-grid-column field="id" headerText="ID" width="80"></e-grid-column>
        <e-grid-column field="name" headerText="Name" width="200"></e-grid-column>
    </e-grid-columns>

</ejs-grid>
```

## Configuration

### Basic Setup (Works for Most Cases)

```cshtml
@using Syncfusion.EJ2.Grids
@{
    var data = new List<object>
    {
        new { id = 1, name = "John" },
        new { id = 2, name = "Sarah" }
    };
}
<ejs-grid id="Grid"
          dataSource="data"
          enableDomVirtualization="true"
          height="500">

    <e-grid-columns>
        <e-grid-column field="id" headerText="ID" width="80"></e-grid-column>
        <e-grid-column field="name" headerText="Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Fixed Row Height

When all rows can share one height, set `rowHeight`:

```cshtml
@using Syncfusion.EJ2.Grids
@{
    var data = new List<object>
    {
        new { id = 1, name = "John" },
        new { id = 2, name = "Sarah" }
    };
}
<ejs-grid id="Grid"
          dataSource="data"
          enableDomVirtualization="true"
          rowHeight="40"
          height="500">
    <e-grid-columns>
        <e-grid-column field="id" headerText="ID" width="80"></e-grid-column>
        <e-grid-column field="name" headerText="Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Dynamic Row Height with setRowHeight

When rows need different heights, use the `setRowHeight` callback instead of a fixed `rowHeight`. It works when `enableDomVirtualization` is `true`. The grid calls it for each row rendered in the viewport. It returns the row height in pixels and does not change the data source.

This example makes Critical issues 60px, High issues 50px, and all others 36px:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableDomVirtualization="true" height="400px" setRowHeight="setRowHeight">
    <e-grid-columns>
        <e-grid-column field="IssueId" headerText="Issue ID" width="130" textAlign="Left"></e-grid-column>
        <e-grid-column field="Title" headerText="Title" width="260" textAlign="Left"></e-grid-column>
        <e-grid-column field="Priority" headerText="Priority" width="100" textAlign="Center"></e-grid-column>
        <e-grid-column field="Status" headerText="Status" width="110" textAlign="Center"></e-grid-column>
        <e-grid-column field="Reporter" headerText="Reported By" width="150" textAlign="Left"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function setRowHeight(row) {
        if (row.data.Priority === 'Critical') {
            return 60;
        } else if (row.data.Priority === 'High') {
            return 50;
        }
        return 36;
    }
</script>
```

> Per-row heights set in `rowDataBound` do not apply with virtual scrolling. Use `setRowHeight` with DOM virtualization.

### Custom: Adjust Buffer Size

Buffer = extra rows rendered outside the visible viewport (default is 5). Set it with `rowBuffer` in `e-grid-domVirtualizationSettings`. This is confirmed by the Viewport Row Model docs page.

```cshtml
@using Syncfusion.EJ2.Grids

@{
    var data = new List<object>
    {
        new { id = 1, name = "John" },
        new { id = 2, name = "Sarah" }
    };
}
<ejs-grid id="Grid"
          dataSource="data"
          enableDomVirtualization="true"
          height="500">
    <e-grid-domVirtualizationSettings rowBuffer="10"></e-grid-domVirtualizationSettings>
    <e-grid-columns>
        <e-grid-column field="id" headerText="ID" width="80"></e-grid-column>
        <e-grid-column field="name" headerText="Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

**When to adjust buffer:**
- **Increase (10-15):** Smoother scrolling on slow devices (uses more memory)
- **Decrease (2-3):** Save memory on devices with limited RAM

## Common Settings

| Setting | What It Does | Example | Notes |
|---------|-------------|---------|-------|
| `height` | Viewport height | `height="600"` | **Required** - must be in pixels |
| `enableDomVirtualization` | Turn on virtualization | `enableDomVirtualization="true"` | **Required** |
| `rowHeight` | Same row height for all rows | `rowHeight="40"` | Use when all rows share one height |
| `setRowHeight` | Per-row height callback | `setRowHeight="setRowHeight"` | Use when row heights differ by data |
| `<e-grid-domVirtualizationSettings>` | Extra rows outside the viewport | `rowBuffer="5"` | Default is 5 |
| `enableVirtualMaskRow` | Shows mask rows while rows load | `enableVirtualMaskRow="true"` | Used in the remote data sample |

## Viewport Row Model

DOM virtualization is on by default in the viewport row model. The grid renders only the rows inside the viewport, however many records the data source returns. Paging, infinite scrolling and virtual scrolling are built on it.

With remote data, the grid asks the server for each row range and then renders only the visible rows. Sorting, filtering, searching and paging run on the server against the full dataset. The docs sample uses `e-data-manager` with `adaptor="UrlAdaptor"`, a `query` that adds a `dataCount` parameter, and `e-grid-pageSettings pageSize="50"`:

```cshtml
<ejs-grid id="grid" height="440" query="query" enableDomVirtualization="true" enableVirtualMaskRow="true"
          allowPaging="true" allowSorting="true" allowFiltering="true" toolbar="@(new List<string>() { "Search" })">
    <e-data-manager url="https://services.syncfusion.com/js/production/api/UrlDataSource" adaptor="UrlAdaptor"></e-data-manager>
    <e-grid-domVirtualizationSettings rowBuffer="5"></e-grid-domVirtualizationSettings>
    <e-grid-pageSettings pageSize="50"></e-grid-pageSettings>
    <e-grid-filterSettings type="CheckBox"></e-grid-filterSettings>
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" width="110" textAlign="Right" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="Employees" headerText="Employee Name" width="160"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    var query = new ej.data.Query().addParams('dataCount', '100000');
</script>
```

The same page also shows `autoRowHeight="true"` and `virtualDomType="Row"` in `e-grid-domVirtualizationSettings`, together with `enableVirtualization="true"`. It does not describe those two options, so only use them as in that sample.

For custom binding, set `dataStateChange` on the grid. The handler receives `skip`, `take`, `where` and `sorted`. It applies them to your data and returns `{ result, count }` through `grid.dataSource`. The docs sample pairs this with `enableInfiniteScrolling="true"` and `pageSize="50"`.

> The docs sample combines `allowPaging="true"` with DOM virtualization on remote data.

## Troubleshooting

### Problem: Scrolling feels choppy/laggy

**Causes & Solutions:**
1. **Complex column templates** → Simplify them (remove heavy components)
2. **Inconsistent row heights** → Use `rowHeight="40"`, or `setRowHeight` when heights must differ
3. **Buffer too small** → Increase `rowBuffer = "8"`

```cshtml
@using Syncfusion.EJ2.Grids
<ejs-grid id="Grid"
          enableDomVirtualization="true"
          rowHeight="40"
          height="500">
    <e-grid-domVirtualizationSettings rowBuffer="8"></e-grid-domVirtualizationSettings>
</ejs-grid>
```

### Problem: Seeing white gaps when scrolling fast

**Cause:** Buffer size too small

**Solution:**
```cshtml
@using Syncfusion.EJ2.Grids
<ejs-grid id="Grid"
          enableDomVirtualization="true"
          height="500">
    <e-grid-domVirtualizationSettings rowBuffer="10"></e-grid-domVirtualizationSettings>
</ejs-grid>
```

### Problem: Virtualization not working

**Cause:** Missing fixed height

**Solution:**
```cshtml
@using Syncfusion.EJ2.Grids
<ejs-grid id="Grid"
          enableDomVirtualization="true"
          height="500">
    <e-grid-columns>
        <e-grid-column field="id" headerText="ID" width="80"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Problem: Grid is too slow with 100,000+ rows

**Solutions (in order):**
1. Use a fixed `rowHeight`, or `setRowHeight` if heights must differ
2. Simplify column templates
3. Reduce buffer size if memory is low

```cshtml
@using Syncfusion.EJ2.Grids
@{
    var data = new List<object>
    {
        new { id = 1, name = "John" },
        new { id = 2, name = "Sarah" }
    };
}
<ejs-grid id="Grid"
          dataSource="data"
          enableDomVirtualization="true"
          rowHeight="40"
          height="600">
    <e-grid-domVirtualizationSettings rowBuffer="5"></e-grid-domVirtualizationSettings>
    <e-grid-columns>
        <e-grid-column field="id" headerText="ID" width="80"></e-grid-column>
        <e-grid-column field="name" headerText="Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```