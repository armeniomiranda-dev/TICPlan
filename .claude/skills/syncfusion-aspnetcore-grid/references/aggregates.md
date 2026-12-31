# Aggregates — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Footer Aggregates](#footer-aggregates)
- [Footer Aggregates with Column Virtualization](#footer-aggregates-with-column-virtualization)
- [Group and Caption Aggregates](#group-and-caption-aggregates)
- [Local and Remote Data](#local-and-remote-data)
- [Multiple Aggregates for a Column](#multiple-aggregates-for-a-column)
- [Custom Aggregate](#custom-aggregate)
- [Reactive Aggregates](#reactive-aggregates)

## When to Use This

- Display summary calculations in footer rows
- Show aggregate values in group captions
- Calculate totals, averages, counts, min, and max values
- Provide quick data insights to users

---

## Overview

Aggregates display summary values (sum, average, count, min, max) in footer or group rows. Define inside `<e-grid-aggregates>`.

Each aggregate column needs at least `field` and `type`. Built-in types: `Sum`, `Average`, `Min`, `Max`, `Count`, `TrueCount`, `FalseCount`. Use `type="Custom"` for your own logic (see Custom Aggregate).

---

## Footer Aggregates

Show totals at the bottom of the grid using `footerTemplate`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column field="Freight" type="Sum" footerTemplate="Sum: ${Sum}"></e-aggregate-column>
                <e-aggregate-column field="Freight" type="Average" footerTemplate="Avg: ${Average}"></e-aggregate-column>
                <e-aggregate-column field="OrderID" type="Count" footerTemplate="Count: ${Count}"></e-aggregate-column>
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
</ejs-grid>
```

---

## Footer Aggregates with Column Virtualization

Column virtualization renders only visible columns to improve performance. Footer aggregates calculate on the entire dataset and stay visible while scrolling horizontally.

### Simple Setup

```cshtml
@using Syncfusion.EJ2.Grids
@{
    var data = new List<object>
    {
        new { OrderID = 10248, Amount = 32.38 },
        new { OrderID = 10249, Amount = 11.61 }
    };
}
<ejs-grid id="Grid"
          dataSource="data"
          enableColumnVirtualization="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="100"></e-grid-column>
        <e-grid-column field="Amount" headerText="Amount" width="100"></e-grid-column>
    </e-grid-columns>
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column field="Amount" type="Sum" footerTemplate="Total: ${Sum}"></e-aggregate-column>
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
</ejs-grid>
```

### Key Points

- **Enable column virtualization:** Set `enableColumnVirtualization="true"`
- **Aggregates work normally:** Define footer aggregates as usual
- **Scrolling:** Footer stays visible and shows correct aggregate values

---

## Group and Caption Aggregates

Show aggregate values inside group caption rows (`groupCaptionTemplate`) or group footer rows (`groupFooterTemplate`):

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowGrouping="true">
    <e-grid-groupsettings>
        <e-group-columns>
            <e-group-column>ShipCountry</e-group-column>
        </e-group-columns>
    </e-grid-groupsettings>
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column field="Freight" type="Sum"
                                    groupCaptionTemplate="Sum: ${Sum}"
                                    groupFooterTemplate="Sum: ${Sum}"></e-aggregate-column>
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
</ejs-grid>
```

---

## Local and Remote Data

- **Local data:** the total summary is calculated over the entire dataset in the grid.
- **Remote data:** the total summary is calculated over the current page records only. With paging, the footer values cover just the visible page.

---

## Multiple Aggregates for a Column

To show several summaries for one column, set `types` (a list) instead of `type`. Reference each result in the template by its type name:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.DataSource" allowPaging="true" height="348px">
    <e-grid-aggregates>
        <e-grid-aggregate>
            <e-aggregate-columns>
                <e-aggregate-column field="Freight" types="@(new List<string>(){"Sum", "Max", "Min"})" format="C2"
                                    footerTemplate="Maxi:${Max}, Sum:${Sum}, Min:${Min}"></e-aggregate-column>
            </e-aggregate-columns>
        </e-grid-aggregate>
    </e-grid-aggregates>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="150" textAlign="Right"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" textAlign="Right" format="C2" width="160"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Custom Aggregate

Define your own aggregation logic with `type="Custom"` and a JavaScript function:


```javascript
function customAggregateFn(data) {
    // data is the full dataset visible in grid
    return data.result.filter(item => item.ShipCountry === 'Brazil').length;
}
```

Assign to aggregate column:
```cshtml
<e-aggregate-column field="ShipCountry" type="Custom"
                    customAggregate="customAggregateFn"
                    footerTemplate="Brazil Count: ${Custom}"></e-aggregate-column>
```

---

## Reactive Aggregates

Update aggregate values in real time during batch editing (without saving) using `<e-grid-editSettings>` with `mode="Batch"` and enabling reactive aggregates:


> Reactive aggregates recalculate as cells are edited in Batch mode, giving users immediate feedback on totals.
