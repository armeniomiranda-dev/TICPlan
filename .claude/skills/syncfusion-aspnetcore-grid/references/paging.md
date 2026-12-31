# Paging — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Paging](#enable-paging)
- [Change Page Size](#change-page-size)
- [Page Count](#page-count)
- [Page Size Dropdown](#page-size-dropdown)
- [Current Page](#current-page)
- [Current Page in the URL](#current-page-in-the-url)
- [Pager Template](#pager-template)
- [External Paging / Navigate to Page](#external-paging--navigate-to-page)
- [Get the Pager Element](#get-the-pager-element)
- [Calculate Page Size from Parent Height](#calculate-page-size-from-parent-height)
- [Pager at the Top](#pager-at-the-top)
- [Paging Events](#paging-events)

## When to Use This

- Paginate large datasets
- Improve performance with chunked data loading
- Customize page size and navigation
- Display pager templates
- Navigate between pages programmatically
- Put the current page in the URL
- Move the pager to the top of the grid

---

## Enable Paging

Set `allowPaging="true"`. Configure with `<e-grid-pagesettings>`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-pagesettings pageSize="10"></e-grid-pagesettings>
</ejs-grid>
```

The default `pageSize` is **12**. The pager renders at the bottom of the grid.

---

## Change Page Size

Use `pageSize` inside `<e-grid-pagesettings>` to control records per page:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-pagesettings pageSize="10"></e-grid-pagesettings>
</ejs-grid>
```

Change page size at runtime via JavaScript:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.pageSettings.pageSize = 20;
```

---

## Page Count

Control how many page numbers appear in the pager using `pageCount`. The default is **8**:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-pagesettings pageSize="10" pageCount="5"></e-grid-pagesettings>
</ejs-grid>
```

---

## Page Size Dropdown

Let users pick page size from a dropdown using `pageSizes`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-pagesettings pageSize="10" pageSizes="true"></e-grid-pagesettings>
</ejs-grid>
```

With `true`, the dropdown lists `All`, 5, 10, 15 and 20.

Or specify custom size values as a string array. Include `"All"` to let users show every record on one page:

```cshtml
<e-grid-pagesettings pageSize="10" pageSizes="@(new string[] { "5", "10", "15", "20", "All" })"></e-grid-pagesettings>
```

---

## Current Page

Open a specific page on load using `currentPage`. The default is **1**:

```cshtml
<e-grid-pagesettings pageSize="10" currentPage="3"></e-grid-pagesettings>
```

Change it at runtime with `grid.pageSettings.currentPage = 3;`.

---

## Current Page in the URL

Set `enableQueryString="true"` in `pageSettings` to add the current page to the URL as a query string. Users can then share the URL, and the grid opens on that page. Change it at runtime with `grid.pageSettings.enableQueryString = true;`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true">
    <e-grid-pagesettings pageSize="10" enableQueryString="true"></e-grid-pagesettings>
</ejs-grid>
```

---

## Pager Template

Customize the pager UI using the grid's `pagerTemplate` property. The template can use `currentPage`, `pageSize`, `pageCount`, total pages and total record count. The sample below uses `${totalPages}` and `${totalRecordsCount}`; the docs text names them `totalPage` and `totalRecordCount`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.dataSource" dataBound="dataBound" pagerTemplate="#pagerTemplate" actionComplete="actionComplete" allowPaging="true">
    <e-grid-pagesettings pageSize=10>
    </e-grid-pagesettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>

<script id="pagerTemplate" type="text/x-template">
    <div class="e-pagertemplate">
        <div>
            <div class="content-wrapper">
                <input id="currentPage" type="text" value=${currentPage}>
            </div>
        </div>
        <div id="totalPages" class="e-pagertemplatemessage" style="margin-top:5px;margin-left:30px;border: none; display: inline-block ">
            <span class="e-pagenomsg">${currentPage} of ${totalPages} pages (${totalRecordsCount} items)</span>
        </div>
    </div>
</script>
```

```javascript
    function updateTemplate() {
        var numeric;
        var grid = document.getElementById("Grid").ej2_instances[0];
        numeric = new ej.inputs.NumericTextBox({
            min: 1,
            max: 3,
            step: 1,
            width: 100,
            format: '###.##',
            change: function (args) {
                grid.pageSettings = { currentPage: args.value };
            }
        });
        numeric.appendTo('#currentPage');
    };
    var flag = true;
    function dataBound() {
        if (flag) {
            flag = false;
            updateTemplate();
        }
    }
    function actionComplete(args) {
        if (args.requestType === 'paging') {
            updateTemplate();
        }
    }
```

---

## External Paging / Navigate to Page

Navigate to a page programmatically using the pager module's `goToPage()`:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
grid.pagerModule.goToPage(3);
```

---

## Get the Pager Element

`getPager()` returns the pager HTML element:

```javascript
var grid = document.getElementById('Grid').ej2_instances[0];
var pager = grid.getPager();
```

---

## Calculate Page Size from Parent Height

`calculatePageSizeByParentHeight()` returns the page size that fits a given parent height. Call it again when the height changes, and assign the result to `pageSize`:

```javascript
function calculatePageSize(args) {
    var grid = document.getElementById('Grid').ej2_instances[0];
    grid.pageSettings.pageSize = grid.calculatePageSizeByParentHeight(args.value.toString());
}
```

---

## Pager at the Top

The pager renders at the bottom. To show it at the top, move the pager element in the first `dataBound` event. Insert it before the drop area (when grouping is on), the toolbar, or the header, whichever comes first:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true" dataBound="dataBound">
    <e-grid-pagesettings pageSize="10"></e-grid-pagesettings>
    <e-grid-columns>
    @* column definitions *@
    </e-grid-columns>
</ejs-grid>
```

```javascript
let initialGridLoad = true;
function dataBound() {
    if (initialGridLoad) {
        initialGridLoad = false;
        var grid = document.getElementById('Grid').ej2_instances[0];
        let pager = document.getElementsByClassName('e-gridpager');
        let topElement;
        if (grid.allowGrouping || grid.toolbar) {
            topElement = grid.allowGrouping ? document.getElementsByClassName('e-groupdroparea')
                : document.getElementsByClassName('e-toolbar');
        } else {
            topElement = document.getElementsByClassName('e-gridheader');
        }
        grid.element.insertBefore(pager[0], topElement[0]);
    }
}
```

---

## Paging Events

`actionBegin` and `actionComplete` fire for paging. Detect with `args.requestType === 'paging'`. In `actionBegin`, `args.currentPage` and `args.previousPage` hold the target and prior pages:

```javascript
function actionBegin(args) {
    if (args.requestType === 'paging') {
        console.log('Going to page:', args.currentPage);
    }
}
```
