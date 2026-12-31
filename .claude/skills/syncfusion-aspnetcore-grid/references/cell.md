# Cell Features — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Cell Template](#cell-template)
- [QueryCellInfo Event](#querycellinfo-event)
- [Custom Cell Attributes](#custom-cell-attributes)
- [Cell Tooltip](#cell-tooltip)
- [Cell Formatting](#cell-formatting)
- [Clip Mode for Overflow Text](#clip-mode-for-overflow-text)
- [Display HTML Content](#display-html-content)
- [Auto Wrap Content](#auto-wrap-content)
- [Text Selection](#text-selection)
- [Grid Lines](#grid-lines)
- [Style Cells with CSS](#style-cells-with-css)
- [Style Cells with Methods](#style-cells-with-methods)

## When to Use This

- Customize cell content with templates
- Apply cell-level styling and formatting
- Handle cell events and interactions
- Create rich, interactive cell experiences
- Display tooltips and custom attributes

---

## Cell Template

Render custom HTML inside a column's cells using `template`:

Define the template as a script block:
```html
<script id="columnTemplate" type="text/x-template">
    <div class="status-badge ${Verified ? 'active' : 'inactive'}">
        ${Verified ? 'Active' : 'Inactive'}
    </div>
</script>
```

Reference in column:
```cshtml
<e-grid-column field="Verified" headerText="Status" template="#columnTemplate" width="120"></e-grid-column>
```

---

## QueryCellInfo Event

Customize cell rendering dynamically using the `queryCellInfo` event. It fires for every cell rendered, so heavy work in the handler can slow the grid when many cells are rendered:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" queryCellInfo="queryCellInfoFn">
```

```javascript
function queryCellInfoFn(args) {
    if (args.column.field === 'Freight' && args.data.Freight > 100) {
        args.cell.style.backgroundColor = '#ffcccc';
        args.cell.style.color = '#cc0000';
        args.cell.style.fontWeight = 'bold';
    }
}
```

---

## Custom Cell Attributes

Add HTML attributes (class, style, data attributes) to cells using `customAttributes` on `<e-grid-column>`:

```cshtml
<e-grid-column field="Freight" headerText="Freight"
               customAttributes="@(new { @class = "freight-cell" })"
               width="120"></e-grid-column>
```

```css
.e-grid .freight-cell {
    font-weight: bold;
    color: #007bff;
}
```

---

## Cell Tooltip

Use the `EllipsisWithTooltip` clip mode to show a tooltip for truncated content (see [Clip Mode](#clip-mode-for-overflow-text)).

To show a custom tooltip on every cell, render the Grid inside an EJ2 Tooltip. Set the tooltip `target` to `.e-rowcell` and change the content in the tooltip `beforeRender` event:

```cshtml
<ejs-tooltip id="Tooltip" target=".e-rowcell" beforeRender="beforeRender">
    <e-content-template>
        <ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
            <e-grid-columns>
                <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="100"></e-grid-column>
                <e-grid-column field="CustomerID" headerText="Customer ID" width="120"></e-grid-column>
            </e-grid-columns>
        </ejs-grid>
    </e-content-template>
</ejs-tooltip>

<script>
    function beforeRender(args) {
        var tooltip = document.getElementById("Tooltip").ej2_instances[0];
        if (args.target.classList.contains('e-rowcell')) {
            tooltip.content = 'The value is "' + args.target.innerText + '" ';
        }
    }
</script>
```

The docs also show a Bootstrap tooltip: add the Bootstrap and jQuery scripts to `_Layout.cshtml`, put `data-toggle="tooltip"` in a column `template`, and call `$('[data-toggle="tooltip"]').tooltip()` on document ready.

---

## Display HTML Content

Cell and header text is HTML-encoded by default. Set `disableHtmlEncode="false"` on a column to render HTML tags. Disabling encoding can introduce security risks. Set `enableHtmlSanitizer="true"` on the grid to sanitize the content.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableHtmlSanitizer="true">
    <e-grid-columns>
        <e-grid-column field="CustomerID" headerText="<strong>Customer ID</strong>" disableHtmlEncode="false" width="180"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

To change it at runtime, update the column and call `refreshColumns`:

```javascript
var grid = document.getElementById("Grid").ej2_instances[0];
grid.getColumnByField('CustomerID').disableHtmlEncode = false;
grid.refreshColumns();
```

---

## Auto Wrap Content

Set `allowTextWrap="true"` to wrap cell text onto the next line when it exceeds the column width. Wrapping happens at white space, so set a `width` on the columns. `textWrapSettings.wrapMode` selects what wraps:

| `wrapMode` | Behavior |
|---|---|
| `Both` | Wraps header and content (default) |
| `Header` | Wraps header text only |
| `Content` | Wraps content only |

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowTextWrap="true">
    <e-grid-textwrapsettings wrapMode="Content"></e-grid-textwrapsettings>
    <e-grid-columns>
        <e-grid-column field="Inventor" headerText="Inventor Name" width="120"></e-grid-column>
        <e-grid-column field="Country" headerText="Country" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

Change it at runtime with `grid.textWrapSettings.wrapMode = 'Header';`.

Without a column width, wrapping follows the grid width. Header text with no white space does not wrap. Wrapping may not work as expected when a cell contains HTML tags. Use `headerTemplate` and `template` in that case.

---

## Text Selection

Users can select text in cells, group captions and summary rows by default. Set `allowTextSelection="false"` to disable it, for example to discourage copying sensitive data:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowTextSelection="false">
```

At runtime: `grid.allowTextSelection = false;`.

---

## Grid Lines

Set `gridLines` to control the lines between cells:

| Value | Result |
|---|---|
| `Default` | Lines depend on the theme |
| `Both` | Horizontal and vertical lines |
| `Horizontal` | Horizontal lines only |
| `Vertical` | Vertical lines only |
| `None` | No lines |

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" gridLines="Both">
```

At runtime: `grid.gridLines = 'Horizontal';`.

---

## Style Cells with CSS

Style cells with CSS selectors. Row cells use the `e-rowcell` class. Selected cells in Cell selection mode use `e-cellselectionbackground`:

```css
.e-grid td.e-cellselectionbackground {
    background: #9ac5ee;
    font-style: italic;
}
```

---

## Style Cells with Methods

Call `getHeaderContent` to reach the header element and `getCellFromIndex(rowIndex, columnIndex)` to reach a specific cell, for example in `dataBound`. Pass correct indices, or the wrong cell is styled.

```javascript
function dataBound() {
    var grid = document.getElementById("Grid").ej2_instances[0];
    var header = grid.getHeaderContent().querySelector('.e-headercell');
    header.style.backgroundColor = 'red';
    header.style.color = 'white';
    var cell = grid.getCellFromIndex(1, 2);
    cell.style.background = '#f9920b';
    cell.style.color = 'white';
}
```

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" dataBound="dataBound">
```

---

## Cell Formatting

Apply number/date/currency formatting via the `format` property on columns:

```cshtml
<e-grid-column field="Freight" format="C2" textAlign="Right" width="120"></e-grid-column>
<e-grid-column field="OrderDate" format="yMd" width="150"></e-grid-column>
```

Custom format using `format` object:
```cshtml
<e-grid-column field="Freight"
               format="@(new Syncfusion.EJ2.Grids.GridColumnFormat { Format = "C2", UseGrouping = true })"
               textAlign="Right" width="120">
</e-grid-column>
```

---

## Clip Mode for Overflow Text

Control how cell content behaves when it overflows the column width:

| `clipMode` | Behavior |
|---|---|
| `Clip` | Truncates text — no indicator |
| `Ellipsis` | Shows `...` when text overflows |
| `EllipsisWithTooltip` | Shows `...` + tooltip with full text on hover |

```cshtml
<e-grid-column field="ShipAddress" headerText="Address"
               clipMode="EllipsisWithTooltip" width="150"></e-grid-column>
```

The default `clipMode` is `Ellipsis`. Setting a column `width` applies clipping automatically when content exceeds it. `Clip` can hide important text, so prefer `Ellipsis` or `EllipsisWithTooltip`.
