# Formula Cells — Syncfusion ASP.NET Core Grid

## Table of Contents
- [Enable Formula](#enable-formula)
- [Formula Settings](#formula-settings)
- [Formula Syntax](#formula-syntax)
- [Built-in Functions](#built-in-functions)

## When to Use This

- Spreadsheet-like calculations inside grid cells
- Computed columns that update when other cells change

## Enable Formula

Set `allowFormula="true"` on each column that holds formulas. The data source must contain the formula text for those columns. The grid evaluates the formula and updates the result when dependent data changes.

A formula is a string that starts with `=`. In the data source, reference another cell in the same row with `REF(COLUMN("Field"), ROW(n))`.

```csharp
public class ProductData
{
    public int Id { get; set; }
    public string Product { get; set; }
    public double Price { get; set; }
    public int Quantity { get; set; }
    public string GrossAmount { get; set; }
    public string TaxAmount { get; set; }
    public string TotalAmount { get; set; }
}

// In the controller action, for row 1:
new ProductData {
    Id = 1, Product = "Chai", Price = 45.25, Quantity = 4,
    GrossAmount = "=REF(COLUMN(\"Price\"),ROW(1))*REF(COLUMN(\"Quantity\"),ROW(1))",
    TaxAmount   = "=REF(COLUMN(\"GrossAmount\"),ROW(1))*0.7",
    TotalAmount = "=REF(COLUMN(\"GrossAmount\"),ROW(1))+REF(COLUMN(\"TaxAmount\"),ROW(1))"
};
```

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" enableAutoFill="true">
    <e-grid-selectionsettings mode="Cell" cellSelectionMode="Box" type="Multiple"></e-grid-selectionsettings>
    <e-grid-editsettings allowEditing="true" mode="Cell"></e-grid-editsettings>
    <e-grid-columns>
        <e-grid-column field="Id" headerText="ID" isPrimaryKey="true" width="100"></e-grid-column>
        <e-grid-column field="Product" headerText="Product Name" width="180"></e-grid-column>
        <e-grid-column field="Quantity" headerText="Quantity" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="Price" headerText="Price Per Unit" textAlign="Right" format="C2" editType="numericedit" width="140"></e-grid-column>
        <e-grid-column field="GrossAmount" headerText="Gross Amount" allowFormula="true" format="C2" width="150"></e-grid-column>
        <e-grid-column field="TaxAmount" headerText="Tax Amount" textAlign="Right" allowFormula="true" format="C2" width="130"></e-grid-column>
        <e-grid-column field="TotalAmount" headerText="Total Amount" textAlign="Right" allowFormula="true" format="C2" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## Formula Settings

`formulaSettings` has these options:

| Option | Description |
|---|---|
| `allowBuiltInFunctions` | `true` enables built-in functions such as `SUM`, `AVERAGE`, `MIN`, `MAX`, `IF`, `CONCAT`, and `LEN`. `false` allows only operators, references, and registered custom functions. |
| `calculationMode` | `Automatic` recalculates dependent cells as soon as a referenced value changes. `Manual` needs a call to `refreshFormulas()` after the data changes. |
| `customFunctions` | Registers custom formula functions for business logic. |

## Formula Syntax

- A formula starts with `=`.
- Constants can be numbers (`3.14`, `-7`), text (`"High"`), or logical values (`TRUE`, `FALSE`).
- Standard operator rules apply. Use parentheses to control the order.
- Cell references combine a column label and row number, such as `A1`, `C3`, `AA10`. Use `$` for absolute references: `=$A$1` locks column and row, `=A$1` locks the row, `=$A1` locks the column.
- A range is two references joined by a colon, such as `A1:B2`.

```
=B2+C2
=IF(C2>100, "High", "Low")
=$B$2+$C$2
=SUM(B2:B10)
=AVERAGE(C2:C10)
=MAX(D2:D25)
```

## Built-in Functions

Common functions are `SUM`, `PRODUCT`, `AVERAGE`, `MIN`, `MAX`, `COUNT`, and `CONCAT`. Arguments can be cell references, ranges, or constants. For example, a Gross Amount column using `PRODUCT`:

```csharp
GrossAmount = "=PRODUCT(REF(COLUMN(\"Price\"),ROW(1)), REF(COLUMN(\"Quantity\"),ROW(1)))",
TotalAmount = "=SUM(REF(COLUMN(\"GrossAmount\"),ROW(1)), REF(COLUMN(\"TaxAmount\"),ROW(1)))"
```

The Formula docs also have pages for the formula reference, the Formula Editor, and custom formula functions. They are not covered here.
