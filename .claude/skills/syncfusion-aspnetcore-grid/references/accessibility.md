# Accessibility in ASP.NET Core Grid

## Table of Contents
- [Compliance](#compliance)
- [WAI-ARIA Attributes](#wai-aria-attributes)
- [Known Accessibility Checker Issues](#known-accessibility-checker-issues)
- [Keyboard Shortcuts](#keyboard-shortcuts)
- [Prevent Default Key Actions](#prevent-default-key-actions)
- [Custom Shortcut Keys](#custom-shortcut-keys)
- [Accessibility Testing](#accessibility-testing)

## When to Use This

- Check which accessibility standards the Grid meets
- Look up ARIA roles and attributes the Grid uses
- Look up keyboard shortcuts
- Change or add key behavior with the `keyPressed` event

---

## Compliance

| Criteria | Status |
|---|---|
| WCAG 2.2 | AA |
| Section 508 | Partial |
| Screen reader support | Yes |
| Right-to-left support | Yes |
| Color contrast | Yes |
| Mobile device support | Yes |
| Keyboard navigation | Partial |
| Accessibility checker validation | Partial |

"Partial" means some Grid features do not meet the requirement.

---

## WAI-ARIA Attributes

The Grid follows the WAI-ARIA grid pattern. It renders the header and content as two tables, with roles and ARIA attributes on the parent and child elements.

| Attribute | Purpose |
|---|---|
| `role=grid` | The element containing the grid |
| `role=row` | The element containing the cells of a row |
| `role=rowgroup` | A group of rows |
| `role=columnheader` | A cell with header information for a column |
| `role=gridcell` | A cell in the grid |
| `role=button` | An element that acts as a button |
| `role=search` | A search region |
| `role=presentation` | An element hidden from accessibility |
| `role=navigation` | The pager elements |
| `aria-colindex` | Column index within the total columns |
| `aria-rowindex` | Row index within the total rows |
| `aria-rowspan` | Rows spanned by a cell |
| `aria-colspan` | Columns spanned by a cell |
| `aria-rowcount` | Total rows in the grid |
| `aria-colcount` | Total columns in the grid |
| `aria-selected` | Selected state of rows and cells |
| `aria-expanded` | Whether the expand icon in a hierarchy, grouped or detail grid is expanded |
| `aria-sort` | Ascending or descending sort state |
| `aria-busy` | The element is being modified |
| `aria-owns` | Relationship between a parent and its children |
| `aria-hidden` | Hides the element from accessibility |
| `aria-labelledby` | Accessible name for checkbox labels in the Excel filter, checkbox filter and column chooser dialog |
| `aria-describedby` | Describes the features enabled in a header cell when it is focused |

---

## Known Accessibility Checker Issues

The two-table structure triggers some checker warnings. The docs state these do not affect how screen readers read the grid content.

- `aria-required-children`: appears for a grid with no features, and when the toolbar or grouping is enabled.
- `color-contrast`: appears when the toolbar search item is enabled.
- An explicit ARIA `role` is not valid for `<tr>`, `<th>` or `<td>` inside an ARIA `grid` (three separate warnings).
- An element with role `button` contains descendants with role `rowgroup`, which browsers ignore.
- Content is not within a landmark element.
- Multiple elements with role `search` do not have unique labels.
- Text contrast of 4.10 is below the WCAG AA minimum for 13px text with weight 400.
- The element with role `grid` has no programmatically associated name.
- The element with role `rowgroup` is not contained in or owned by `grid`, `table` or `treegrid`.

---

## Keyboard Shortcuts

On Mac, the Command and Control keys can be swapped. If swapped, use Command where the table says Control, and the reverse.

**Pager**

| Windows | Mac | Action |
|---|---|---|
| Tab | Tab | Focus the next pager item |
| Shift + Tab | Shift + Tab | Focus the previous pager item |
| Enter / Space | Enter / Space | Select the focused page |
| PageUp / Left Arrow | Left Arrow | Previous page |
| PageDown / Right Arrow | Right Arrow | Next page |
| Home / Ctrl + Alt + PageUp | Fn + Left Arrow | First page |
| End / Ctrl + Alt + PageDown | Fn + Right Arrow | Last page |

**Focus**

| Windows | Mac | Action |
|---|---|---|
| Home | Fn + Left Arrow | First cell of the focused row |
| End | Fn + Right Arrow | Last cell of the focused row |
| Ctrl + Home | Command + Fn + Left Arrow | First cell of the first row |
| Ctrl + End | Command + Fn + Right Arrow | Last cell of the last row |
| Up / Down / Left / Right Arrow | Same | Move cell focus in that direction |
| Alt + J | Alt + J | Focus the entire grid |
| Alt + W | Alt + W | Focus the grid content element |

**Selection**

| Windows | Mac | Action |
|---|---|---|
| Up / Down Arrow | Same | Move the row or cell selection up or down |
| Left / Right Arrow | Same | Move the cell selection left or right |
| Shift + Up / Down Arrow | Same | Extend the row or cell selection up or down |
| Shift + Left / Right Arrow | Same | Extend the cell selection left or right |
| Enter | Enter | Move the selection down |
| Shift + Enter | Shift + Enter | Move the selection up |
| Esc | Esc | Deselect all |
| Ctrl + A | Ctrl + A | Select all rows or cells on the current page |

**Grouping**

| Windows | Mac | Action |
|---|---|---|
| Ctrl + Up Arrow | Command + Up Arrow | Collapse all visible groups |
| Ctrl + Down Arrow | Command + Down Arrow | Expand all visible groups |
| Ctrl + Space | Ctrl + Space | Group by the focused header |
| Enter | Enter | On an expand/collapse cell, expand or collapse the group, detail row or child grid |

**Print**

| Windows | Mac | Action |
|---|---|---|
| Ctrl + P | Command + P | Print the grid |

**Clipboard**

| Windows | Mac | Action |
|---|---|---|
| Ctrl + C | Command + C | Copy selected rows or cells |
| Ctrl + Shift + H | Ctrl + Shift + H | Copy selected rows or cells with headers |

**Editing**

| Windows | Mac | Action |
|---|---|---|
| F2 | F2 | Edit the selected row (Normal or Dialog mode) or cell (Batch mode) |
| Enter | Enter | Save the form (Normal or Dialog). In Batch mode, save the cell and edit the next row cell |
| Insert | Ctrl + Command + Enter | Open a new add form, based on `newRowPosition` |
| Delete | Delete | Delete the selected record |
| Tab | Tab | Go to the next editable cell. In Batch mode, save the cell and edit the next one |
| Shift + Tab | Shift + Tab | Go to the previous editable cell. In Batch mode, save the cell and edit the previous one |
| Shift + Enter | Shift + Enter | In Batch mode, save the cell and edit the previous row cell |

**Filtering and column menu**

| Windows | Mac | Action |
|---|---|---|
| Alt + Down Arrow | Alt + Down Arrow | Open the filter menu (Excel, menu, checkbox) or the column menu when the header is focused |

**Reordering**

| Windows | Mac | Action |
|---|---|---|
| Ctrl + Left / Right Arrow | Command + Left / Right Arrow | Move the focused header column left or right |

**Sorting**

| Windows | Mac | Action |
|---|---|---|
| Enter | Enter | Sort the focused column ascending or descending |
| Ctrl + Enter | Command + Enter | Multi-sort on the focused column |
| Shift + Enter | Shift + Enter | Clear sorting on the focused column |

---

## Prevent Default Key Actions

The `keyPressed` event fires for every key press. Set `args.cancel = true` to stop the default action. This example blocks Enter:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" keyPressed="keyPressed">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function keyPressed(args) {
        if (args.keyCode === 13) {
            args.cancel = true; // Prevent the default Enter key action
        }
    }
</script>
```

---

## Custom Shortcut Keys

Use `keyPressed` to run grid actions from your own shortcuts. The docs example maps N to add a record, Ctrl+S to `endEdit`, Ctrl+D to delete, Ctrl+A to select all rows and Ctrl+G to group by `CustomerID`. It also cancels the default actions of Ctrl+Space, Insert, F2, Delete and Enter.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="315" allowGrouping="true" keyPressed="keyPressed"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-selectionsettings type="Multiple"></e-grid-selectionsettings>
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120" isPrimaryKey="true"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="120"></e-grid-column>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function keyPressed(e) {
        var key = e.key.toLowerCase();
        var grid = document.getElementById("Grid").ej2_instances[0];
        switch (key) {
            case 'n':
                e.preventDefault();
                grid.addRecord();
                break;
            case 's':
                if (e.ctrlKey) { e.preventDefault(); grid.endEdit(); }
                break;
            case 'd':
                if (e.ctrlKey) { e.preventDefault(); grid.deleteRecord(); }
                break;
            case 'a':
                if (e.ctrlKey) { e.preventDefault(); grid.selectRowsByRange(0); }
                break;
            case 'g':
                if (e.ctrlKey) { e.preventDefault(); grid.groupColumn('CustomerID'); }
                break;
            case 'enter':
            case 'insert':
            case 'delete':
            case 'f2':
                e.preventDefault();
                e.cancel = true;
                break;
        }
    }
</script>
```

---

## Accessibility Testing

Syncfusion tests the Grid with the [accessibility-checker](https://www.npmjs.com/package/accessibility-checker) and [axe-core](https://www.npmjs.com/package/axe-core) tools. Test your own pages with these tools and with a screen reader. Expect the known checker issues listed above.
