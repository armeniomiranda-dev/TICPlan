# ListBox Virtualization

Virtualization lets the ListBox handle large datasets by rendering only the items that fall inside the visible area. As the user scrolls, items are swapped in and out of the DOM. This reduces DOM node count, improves scrolling performance, and lowers memory use.

## Table of Contents

- [How It Works](#how-it-works)
- [Enable Virtualization](#enable-virtualization)
- [Virtualization with Selection and Checkboxes](#virtualization-with-selection-and-checkboxes)
- [Virtualization with Filtering](#virtualization-with-filtering)
- [Programmatic Updates](#programmatic-updates)
- [Troubleshooting](#troubleshooting)

---

## How It Works

- No module injection is required. Virtualization works with the default ListBox.
- `enableVirtualization="true"` **and** a fixed `height` must both be set. Without `height`, the ListBox renders every item and virtualization is not applied.
- Scrolling is handled by the engine, so do not add your own scroll container around the ListBox.

## Enable Virtualization

Load the data in the page model and bind it to the ListBox.

```csharp
// Pages/ListBox/Virtualization.cshtml.cs
using Microsoft.AspNetCore.Mvc.RazorPages;

public class VirtualizationModel : PageModel
{
    public List<string> Data { get; private set; } = new();

    public void OnGet()
    {
        Data = Enumerable.Range(1, 100000)
            .Select(index => $"Item {index}")
            .ToList();
    }
}
```

```cshtml
@page
@model VirtualizationModel

<ejs-listbox id="listbox"
    dataSource="@Model.Data"
    height="300px"
    enableVirtualization="true">
</ejs-listbox>
```

## Virtualization with Selection and Checkboxes

Selection works the same way with virtualization on. Checkboxes need the `CheckBoxSelection` module.

```cshtml
<ejs-listbox id="listbox"
    dataSource="@Model.Data"
    height="300px"
    enableVirtualization="true">
    <e-listbox-selectionsettings mode="Multiple" showCheckbox="true"></e-listbox-selectionsettings>
</ejs-listbox>

<script>
    ej.dropdowns.ListBox.Inject(ej.dropdowns.CheckBoxSelection);
</script>
```

`CheckBoxSelection` is needed only for checkboxes. Virtualization itself needs no injection.

## Virtualization with Filtering

Enable the filter bar as usual. Filtering works with virtualization:

```cshtml
<ejs-listbox id="listbox"
    dataSource="@Model.Data"
    height="300px"
    enableVirtualization="true"
    allowFiltering="true"
    filterBarPlaceholder="Search items">
</ejs-listbox>
```

## Programmatic Updates

Use the normal ListBox methods from JavaScript. Virtualization updates the view for you.

```cshtml
<script>
    var listBox = document.getElementById('listbox').ej2_instances[0];
    listBox.addItems([{ id: 100001, name: 'New item' }]);
    listBox.removeItems([{ id: 1, name: 'Item 1' }]);
    listBox.selectAll(true);
</script>
```

Read the full current data with `getDataList()` when you need every item, not only the rendered ones.

## Troubleshooting

| Issue | Cause | Fix |
|---|---|---|
| All items render, no virtualization | `height` not set | Set a fixed `height`, for example `height="300px"` |
| Virtualization has no effect on a short list | List fits the viewport | Expected. Virtualization matters for large lists |
| Checkboxes missing | `CheckBoxSelection` not injected | Inject `ej.dropdowns.CheckBoxSelection` before the ListBox is created |
| Custom scrolling wrapper breaks scrolling | Extra scroll container around the ListBox | Remove the wrapper and use the ListBox `height` |
