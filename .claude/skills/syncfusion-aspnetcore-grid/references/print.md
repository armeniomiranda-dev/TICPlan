# Print — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Print via Toolbar](#print-via-toolbar)
- [Programmatic Print](#programmatic-print)
- [Print Hidden Columns](#print-hidden-columns)
- [Print All Pages vs Current Page](#print-all-pages-vs-current-page)
- [Print Selected Records](#print-selected-records)
- [Print Hierarchy Grid](#print-hierarchy-grid)
- [Print Master-Detail Grid](#print-master-detail-grid)
- [Add a Title](#add-a-title)
- [Retain Grid Styles](#retain-grid-styles)
- [Large Data and Virtualization](#large-data-and-virtualization)
- [Page Setup](#page-setup)
- [Print Events](#print-events)

## When to Use This

- Enable grid printing functionality
- Customize page layout and setup
- Control which columns, pages and records to print
- Add print events and custom behaviors
- Handle hidden columns in print output

---

## Print via Toolbar

Add `Print` to the toolbar to show a Print button:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" toolbar="@(new List<string>() { "Print" })">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

---

## Programmatic Print

Trigger print from a button click using the `print()` method:

```javascript
document.getElementById('printBtn').onclick = function() {
    document.getElementById('Grid').ej2_instances[0].print();
};
```

---

## Print Hidden Columns

By default, hidden columns are not included in the print output. To print them, make them visible in `toolbarClick` and restore them in `printComplete`. The following example shows the hidden `CustomerID` column and hides `ShipCity` while printing:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" toolbar="@(new List<string>() { "Print" })" toolbarClick="toolbarClick" printComplete="printComplete">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" visible="false" width="150"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="150"></e-grid-column>
        <e-grid-column field="ShipName" headerText="Ship Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

```javascript
function toolbarClick() {
    const columns = document.getElementById('Grid').ej2_instances[0].columns;
    for (const column of columns) {
        if (column.field == "CustomerID") {
            column.visible = true;
        } else if (column.field == "ShipCity") {
            column.visible = false;
        }
    }
}

function printComplete() {
    const columns = document.getElementById('Grid').ej2_instances[0].columns;
    for (const column of columns) {
        if (column.field == "CustomerID") {
            column.visible = false;
        } else if (column.field == "ShipCity") {
            column.visible = true;
        }
    }
}
```

---

## Print All Pages vs Current Page

By default the grid prints all pages (`printMode="AllPages"`). Set `printMode="CurrentPage"` to print only the visible page:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true"
          printMode="CurrentPage" toolbar="@(new List<string>() { "Print" })">
    <e-grid-pagesettings pageSize="6"></e-grid-pagesettings>
</ejs-grid>
```

| `printMode` | Behavior |
|---|---|
| `AllPages` (default) | Prints all data pages |
| `CurrentPage` | Prints only the current visible page |

---

## Print Selected Records

Handle `beforePrint` and replace the printed rows with the selected rows:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true" beforePrint="beforePrint" toolbar="@(new List<string>() { "Print" })">
    <e-grid-selectionsettings type="Multiple"></e-grid-selectionsettings>
    <e-grid-pagesettings pageSize="6"></e-grid-pagesettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

```javascript
function beforePrint(args) {
    var rows = document.getElementById('Grid').ej2_instances[0].getSelectedRows();
    if (rows.length) {
        args.element["ej2_instances"][0].getContent().querySelector("tbody").remove();
        var tbody = document.createElement("tbody");
        rows = [...rows];
        for (var r = 0; r < rows.length; r++) {
            tbody.appendChild(rows[r].cloneNode(true));
        }
        args.element["ej2_instances"][0].getContentTable().appendChild(tbody);
    }
}
```

---

## Print Hierarchy Grid

By default, printing a hierarchy grid includes the parent grid and its expanded child grids. Use `hierarchyPrintMode` to change this:

| Mode | Behavior |
|---|---|
| `Expanded` | Prints the parent grid with expanded child grids |
| `All` | Prints the parent grid with all child grids, expanded or collapsed |
| `None` | Prints the parent grid alone |

```cshtml
<ejs-grid id="HierarchyPrint" dataSource="@ViewBag.EmpDataSource" childGrid="ChildGrid" hierarchyPrintMode="All" toolbar="@(new List<string>() {"Print" })">
```

See [hierarchy-grid.md](hierarchy-grid.md) for defining `ChildGrid`. To print expanded child grids from other pages, the docs use the `load` and `actionBegin` events to store the expanded state per page.

---

## Print Master-Detail Grid

By default, only the master grid prints. To include the detail grid, append its markup to `args.element` in `beforePrint`:

```javascript
function beforePrint(args) {
    var customElement = document.createElement('div');
    var grid = document.getElementById("childGrid").ej2_instances[0];
    customElement.innerHTML = document.getElementsByClassName('e-statustext')[0].innerHTML + grid.element.innerHTML;
    customElement.appendChild(document.createElement('br'));
    args.element.append(customElement);
}
```

Here `childGrid` is the detail grid and `e-statustext` is a caption element above it. Set the detail grid's `dataSource` in the master grid's `rowSelected` event.

---

## Add a Title

Insert a title element at the start of the print document in `beforePrint`:

```javascript
function beforePrint(args) {
    var div = document.createElement("Div");
    div.innerHTML = "Title here";
    div.style.textAlign = 'center';
    div.style.color = 'red';
    div.style.padding = '10px 0';
    div.style.fontSize = '25px';
    args.element.insertBefore(div, args.element.childNodes[0]);
}
```

---

## Retain Grid Styles

Custom CSS may be lost in the print output. Add the same rules to the page in `beforePrint`:

```javascript
function beforePrint() {
    const styleElement = document.createElement('style');
    styleElement.innerHTML = `
        .e-grid .e-headercell { background: #24a0ed !important; }
        .e-grid .e-row .e-rowcell { background: #cbecff !important; }
        .e-grid .e-altrow .e-rowcell { background: #e7d7f7 !important; }
    `;
    document.head.appendChild(styleElement);
}
```

---

## Large Data and Virtualization

Printing a large number of rows can slow or hang the browser. Virtualization of rows and columns does not work during printing. To print all data, export the grid to [Excel or CSV](excel-export.md) or [PDF](pdf-export.md) and print the file from a non-web application.

---

## Page Setup

Browser print options (paper size, orientation, margins) cannot be set via JavaScript. Set them in the browser's page setup dialog. The docs link to setup guides for Chrome, Firefox, Safari and IE.

To fit many columns on a page, change the **Scale** option in the browser's print preview.

---

## Print Events

Use `beforePrint` and `printComplete` events for custom logic:

```cshtml
<ejs-grid id="Grid" beforePrint="beforePrintFn" printComplete="printCompleteFn">
```

```javascript
function beforePrintFn(args) {
    // args.element is the print document; modify it before printing
}

function printCompleteFn(args) {
    // Restore any changes made before printing
}
```
