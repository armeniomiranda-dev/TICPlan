# Scrolling — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Set Width and Height](#set-width-and-height)
- [Responsive with Parent Container](#responsive-with-parent-container)
- [Sticky Header](#sticky-header)
- [Scroll to Selected Row](#scroll-to-selected-row)
- [Hide Empty Scrollbar Placeholder](#hide-empty-scrollbar-placeholder)
- [Scrollbar at Top and Bottom](#scrollbar-at-top-and-bottom)
- [Virtual Scrolling](#virtual-scrolling)
- [Infinite Scrolling](#infinite-scrolling)

## When to Use This

- Enable horizontal and vertical scrolling
- Implement virtual scrolling for performance
- Use sticky/frozen headers
- Enable infinite scroll for continuous loading
- Handle large datasets efficiently

---

## Set Width and Height

Set `height` and `width` on the grid to enable scrollbars when content overflows:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="315" width="400">
```

- Use pixel values (`315`) or `"100%"` for responsive width
- Vertical scrollbar appears when rows exceed height
- Horizontal scrollbar appears when column widths exceed grid width
- Default for both is `auto`

---

## Responsive with Parent Container

Set `width` and `height` to `100%` so the grid fills its parent. A `100%` height needs the parent element to have an explicit height:

```cshtml
<div style="height:500px;width:600px;border: 2px solid">
    <ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="100%" width="100%">
        <e-grid-columns>
            <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
            <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
        </e-grid-columns>
    </ejs-grid>
</div>
```

---

## Sticky Header

Keep the column header fixed at the top while scrolling vertically with `enableStickyHeader="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="400" enableStickyHeader="true">
```

The docs demo places the grid inside a scrolling parent `div`, and the header stays visible while that `div` scrolls.

---

## Scroll to Selected Row

Handle `rowSelected` to move the content scroll position to the selected row. The sample below computes the offset from the first row's height and the selected index:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="315" width="550px" rowSelected="rowSelected">
```

```javascript
function rowSelected(args) {
    var grid = document.getElementById('Grid').ej2_instances[0];
    grid.getContent().children[0].scrollTop = grid.getRows()[0].scrollHeight * grid.getSelectedRowIndexes()[0];
}
```

The docs sample selects the row with `grid.selectRow(value)` from a dropdown.

---

## Hide Empty Scrollbar Placeholder

Call `hideScroll()` in `dataBound` to remove the empty scrollbar placeholder:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="315" width="100%" dataBound="dataBound">
```

```javascript
function dataBound() {
    var grid = document.getElementById('Grid').ej2_instances[0];
    grid.hideScroll();
}
```

---

## Scrollbar at Top and Bottom

To show a horizontal scrollbar above the grid as well as below it:

1. Add `<div id="scroller" style="width: 100%; overflow-x: auto; height: 18px;"></div>` above the grid.
2. In the `created` event, move the div into the grid element, above the content.
3. Link the `onscroll` events of the div and the grid content.
4. Size the div's inner element to the content table width, and update it on window resize.

```javascript
function onGridCreated() {
    var grid = this;
    var scroller = document.getElementById('scroller');
    var content = grid.getContent().firstElementChild;
    var contentTable = grid.getContentTable();

    grid.element.insertBefore(scroller, content.parentElement);

    scroller.onscroll = function () { content.scrollLeft = scroller.scrollLeft; };
    content.onscroll = function () { scroller.scrollLeft = content.scrollLeft; };

    function setScroller() {
        if (contentTable) {
            scroller.innerHTML = `<div style="width: ${contentTable.offsetWidth}px; height: 18px;"></div>`;
            scroller.style.height = content.scrollWidth <= content.clientWidth ? '0px' : '18px';
        }
    }

    setScroller();
    window.onresize = setScroller;
}
```

Wire it with `created="onGridCreated"` on a grid whose columns are wider than its `width`.

---

## Virtual Scrolling

Render only visible rows in the DOM for large datasets — significantly improves performance. Enable with `enableVirtualization="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="400" enableVirtualization="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

**Column Virtual Scrolling** — for many columns, enable with `enableColumnVirtualization="true"`:
```cshtml
<ejs-grid id="Grid" height="400" enableVirtualization="true" enableColumnVirtualization="true">
```

> Virtual scrolling requires `height` to be set. Works best when `pageSize` in `pageSettings` is large enough to fill the visible area.

---

## Infinite Scrolling

Load more records as the user scrolls down (append mode, no jump in scroll position). Enable with `enableInfiniteScrolling="true"`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="400" enableInfiniteScrolling="true">
    <e-grid-pagesettings pageSize="50"></e-grid-pagesettings>
</ejs-grid>
```

**Key differences vs virtual scrolling:**
| Feature | Virtual Scrolling | Infinite Scrolling |
|---|---|---|
| DOM rows | Only visible | Accumulates all loaded rows |
| Scroll position | Can jump | Smooth continuous |
| Best for | Very large static data | Incremental data loading |

> Set `pageSize` large enough in `pageSettings` to control how many records load per scroll batch.

### Unknown Record Count

Infinite scrolling normally needs the total record count to know how many blocks exist. When the server does not return a count, set `infiniteScrollSettings.enableCountLessMode="true"`. The grid keeps requesting blocks as the user scrolls until no records remain. Use it with services that give no total, for example a `UrlAdaptor` source:

```cshtml
<ejs-grid id="grid" enableInfiniteScrolling="true" height="300">
    <e-data-manager url="https://services.syncfusion.com/js/production/api/UrlDataSource" adaptor="UrlAdaptor"></e-data-manager>
    <e-grid-pageSettings pageSize="50"></e-grid-pageSettings>
    <e-grid-infiniteScrollSettings enableCountLessMode="true"></e-grid-infiniteScrollSettings>
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" textAlign="Right" width="100"></e-grid-column>
        <e-grid-column field="Employees" headerText="Employee Name" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```
