# Globalization & Localization — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Localization Keys](#localization-keys)
- [Load Translations for de-DE](#load-translations-for-de-de)
- [Load Translations for fr-FR](#load-translations-for-fr-fr)
- [Switch Locale at Runtime](#switch-locale-at-runtime)
- [Two Grids with Different Locales](#two-grids-with-different-locales)
- [Internationalization (Number and Date Formats)](#internationalization-number-and-date-formats)
- [RTL (Right-to-Left) Layout](#rtl-right-to-left-layout)

## When to Use This

- Translate grid UI text such as the group drop area and pager text
- Format numbers, currency and dates by culture
- Switch the locale at runtime or use different locales on one page
- Support right-to-left languages

---

## Localization Keys

Set the grid `locale` property and load a translation object with `ej.base.L10n.load`. Grid keys go under the `grid` key of the locale. Pager keys go under a separate `pager` key of the same locale. Use the full culture name, such as `de-DE`, as the locale key.

**Data rendering:** `EmptyRecord` (No records to display), `EmptyDataSourceError`.

**Columns:** `True`, `False`, `ColumnHeader`, `TemplateCell`, `ClipBoard`, `CheckBoxLabel`.

**Column chooser:** `Columnchooser` (Columns), `ChooseColumns` (Choose Column), `ColumnChooserDialogARIA` (Column chooser).

**Editing:** `Add`, `Edit`, `Cancel`, `Update`, `Delete`, `Save`, `EditOperationAlert` (No records selected for edit operation), `DeleteOperationAlert` (No records selected for delete operation), `SaveButton`, `OKButton`, `CancelButton`, `EditFormTitle` (Details of), `AddFormTitle` (Add New Record), `BatchSaveConfirm`, `BatchSaveLostChanges`, `ConfirmDelete` (Are you sure you want to Delete Record?), `CancelEdit`, `DialogEditARIA`, `CommandColumnAria`, `DialogEdit`.

**Grouping:** `GroupDropArea` (Drag a column header here to group its column), `UnGroup` (Click here to ungroup), `GroupDisable`, `Item`, `Items`, `UnGroupButton`, `GroupDescription`, `GroupButton`, `UnGroupAria`, `GroupSeperator`, `UnGroupIcon`, `GroupedSortIcon`, `GroupedDrag`, `GroupCaption`, `Expanded`, `Collapsed`.

**Filtering:** `InvalidFilterMessage`, `FilterbarTitle`, `Matchs` (No Matches Found), `FilterButton`, `ClearButton`, `StartsWith`, `EndsWith`, `Contains`, `Equal`, `NotEqual`, `LessThan`, `LessThanOrEqual`, `GreaterThan`, `GreaterThanOrEqual`, `ChooseDate`, `EnterValue`, `SelectAll`, `Blanks`, `FilterTrue`, `FilterFalse`, `NoResult`, `ClearFilter`, `NumberFilter`, `TextFilter`, `DateFilter`, `DateTimeFilter`, `MatchCase`, `Between`, `CustomFilter`, `CustomFilterPlaceHolder`, `CustomFilterDatePlaceHolder`, `AND`, `OR`, `ShowRowsWhere`, `NotStartsWith`, `Like`, `NotEndsWith`, `NotContains`, `IsNull`, `NotNull`, `IsEmpty`, `IsNotEmpty`, `AddCurrentSelection`, `FilterMenuDialogARIA`, `ExcelFilterDialogARIA`, `CustomFilterDialogARIA`, `SortAtoZ`, `SortZtoA`, `SortByOldest`, `SortByNewest`, `SortSmallestToLargest`, `SortLargestToSmallest`, `FilterDescription`.

**Searching:** `Search`, `SearchColumns`, `Clear`.

**Sorting:** `Sort`, `SortDescription` (Press Enter to sort).

**Toolbar:** `Print`, `Pdfexport`, `Excelexport`, `Csvexport`.

**Column menu:** `FilterMenu`, `AutoFitAll`, `AutoFit`, `ColumnMenuDialogARIA`, `ColumnMenuDescription`.

**Context menu:** `Copy`, `Group` (Group by this column), `Ungroup` (Ungroup by this column), `autoFitAll`, `autoFit`, `Export`, `FirstPage`, `LastPage`, `PreviousPage`, `NextPage`, `SortAscending`, `SortDescending`, `EditRecord` (Edit Record), `DeleteRecord` (Delete Record).

**Pager (under the `pager` key):**

| Key | Default text |
|---|---|
| `currentPageInfo` | {0} of {1} pages |
| `totalItemsInfo` | ({0} items) |
| `totalItemInfo` | ({0} item) |
| `firstPageTooltip` | Go to first page |
| `lastPageTooltip` | Go to last page |
| `nextPageTooltip` | Go to next page |
| `previousPageTooltip` | Go to previous page |
| `nextPagerTooltip` | Go to next pager items |
| `previousPagerTooltip` | Go to previous pager items |
| `pagerDropDown` | Items per page |
| `pagerAllDropDown` | Items |
| `All` | All |
| `Container` | Pager Container |
| `Information` | Pager Information |
| `ExternalMsg` | Pager external message |
| `Page` | Page |
| `Of` | of |
| `Pages` | Pages |

---

## Load Translations for de-DE

Load the translation object with `ej.base.L10n.load`, set `grid.locale` to `de-DE`, and refresh the grid. The docs fetch the translation JSON (here `/cldr-data/locale.json`, keyed by `de-DE`) from the site:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.datasource" allowPaging="true" allowGrouping="true">
    <e-grid-pagesettings pageSize="6"></e-grid-pagesettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="100"></e-grid-column>
        <e-grid-column field="ShipCity" headerText="Ship City" width="100"></e-grid-column>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    fetch('/cldr-data/locale.json')
        .then(response => {
            if (!response.ok) {
                throw new Error('Failed to load culture file');
            }
            return response.json();
        })
        .then(deDELocalization => {
            ej.base.L10n.load(deDELocalization);
            var grid = document.getElementById('Grid').ej2_instances[0];
            grid.locale = "de-DE";
            grid.refresh();
        })
        .catch(error => console.error('Error loading culture file:', error));
</script>
```

---

## Load Translations for fr-FR

The steps are the same with the `fr-FR` locale:

```javascript
fetch('/cldr-data/locale.json')
    .then(response => response.json())
    .then(frFRLocalization => {
        ej.base.L10n.load(frFRLocalization);
        var grid = document.getElementById('Grid').ej2_instances[0];
        grid.locale = "fr-FR";
        grid.refresh();
    });
```

---

## Switch Locale at Runtime

Load the translations for every locale you need, then set `grid.locale` and refresh on a button click. For number and currency formats, also set the culture and currency code with `ej.base.setCulture` and `ej.base.setCurrencyCode`, after loading the CLDR files with `ej.base.loadCldr`:

```javascript
document.getElementById('frButton').addEventListener('click', function () {
    var grid = document.getElementById('Grid').ej2_instances[0];
    ej.base.setCulture('fr-FR');
    ej.base.setCurrencyCode('EUR');
    grid.locale = 'fr-FR';
    grid.refresh();
});
document.getElementById('enButton').addEventListener('click', function () {
    var grid = document.getElementById('Grid').ej2_instances[0];
    ej.base.setCulture('en-US');
    ej.base.setCurrencyCode('USD');
    grid.locale = 'en-US';
    grid.refresh();
});
```

The docs load these CLDR files with `ej.base.loadCldr`: `ca-gregorian.json`, `numberingSystems.json`, `currencies.json`, `timeZoneNames.json` and `numbers.json`.

---

## Two Grids with Different Locales

Each grid takes its own `locale`. Load all translations once with `L10n.load`. The grid without a `locale` keeps the default `en-US` text:

```cshtml
<ejs-grid id="Grid1" dataSource="@ViewBag.datasource" allowPaging="true" locale="fr-FR">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120" textAlign="Right"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<ejs-grid id="Grid2" dataSource="@ViewBag.datasource" allowPaging="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120" textAlign="Right"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    ej.base.L10n.load({
        'fr-FR': {
            'grid': {
                "EmptyRecord": "Aucun enregistrement à afficher",
                "GroupDropArea": "Faites glisser un en-tête de colonne ici pour regrouper sa colonne",
                "Add": "Ajouter",
                "Edit": "Éditer",
                "Delete": "Supprimer",
                "Search": "Chercher"
            },
            'pager': {
                "currentPageInfo": "{0} de {1} pages",
                "totalItemsInfo": "({0} éléments)",
                "firstPageTooltip": "Aller à la première page",
                "lastPageTooltip": "Aller à la dernière page",
                "nextPageTooltip": "Aller à la page suivante",
                "previousPageTooltip": "Aller à la page précédente"
            }
        }
    });
</script>
```

Add more keys from the table above as needed.

---

## Internationalization (Number and Date Formats)

The `format` property of a column (for example `C2`, `yMd`) uses the culture loaded with `ej.base.loadCldr` and `ej.base.setCulture`. Load the CLDR files for the culture, then set the culture, the currency code and the grid `locale`. The default `locale` is `en-US`.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="315" allowPaging="true" allowGrouping="true">
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" textAlign="Right" width="80" format="C2"></e-grid-column>
        <e-grid-column field="ShipName" headerText="Ship Name" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    // After the CLDR files are loaded with ej.base.loadCldr:
    ej.base.setCulture('de-DE');
    ej.base.setCurrencyCode('EUR');
    var grid = document.getElementById('Grid').ej2_instances[0];
    grid.locale = 'de-DE';
    grid.refresh();
</script>
```

---

## RTL (Right-to-Left) Layout

Set `enableRtl="true"` for right-to-left languages such as Arabic (`ar-AE`), Farsi and Urdu. Load the translations, then set the locale:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowSorting="true" allowPaging="true" enableRtl="true" height="315">
    <e-grid-pagesettings pageSize="7"></e-grid-pagesettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" isPrimaryKey="true" width="90"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="100"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    fetch('/cldr-data/locale.json')
        .then(response => response.json())
        .then(arAELocalization => {
            ej.base.L10n.load(arAELocalization);
            var grid = document.getElementById('Grid').ej2_instances[0];
            grid.locale = "ar-AE";
            grid.refresh();
        });
</script>
```

Toggle at runtime with `grid.enableRtl = true;` or `false`.
