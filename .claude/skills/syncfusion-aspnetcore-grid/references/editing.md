# Editing in ASP.NET Core Grid

## Table of Contents
- [Rules](#rules)
- [Overview](#overview)
- [Enable Editing](#enable-editing)
- [Toolbar with Edit Actions](#toolbar-with-edit-actions)
- [Edit Modes](#edit-modes)
- [Edit Types](#edit-types)
- [Command Column Editing](#command-column-editing)
- [Template Editing](#template-editing)
- [Undo and Redo Editing](#undo-and-redo-editing)
- [Cancel Cell Editing Based on Condition](#cancel-cell-editing-based-on-condition)
- [Single-Click Cell Editing](#single-click-cell-editing)
- [Disable Editing for a Column](#disable-editing-for-a-column)
- [Customize the Delete Confirmation Dialog](#customize-the-delete-confirmation-dialog)
- [Update a Boolean Column with a Single Click](#update-a-boolean-column-with-a-single-click)
- [Edit an Enum Column with a DropDownList](#edit-an-enum-column-with-a-dropdownlist)
- [Edit a Complex Column](#edit-a-complex-column)
- [Edit a Foreign Key Column with a ComboBox](#edit-a-foreign-key-column-with-a-combobox)
- [Perform CRUD Externally](#perform-crud-externally)
- [Server-Side Persistence](#server-side-persistence)

## Rules

> ⚠️ Do not use `allowEditing` directly on `<ejs-grid>`. Use `<e-grid-editSettings>` child element instead.

## When to Use This

- Enable inline, dialog, or batch editing
- Implement add, edit, and delete functionality
- Create CRUD operations within the grid
- Add edit toolbars and command columns
- Persist changes to the server

## Overview

Editing enables users to create, update, and delete records directly in the grid with multiple edit modes and validation support.

## Enable Editing

Configure `<e-grid-editSettings>` with `allowAdding`, `allowEditing`, `allowDeleting`. Set `isPrimaryKey="true"` on the key column:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" >
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

> Double-click a row to start editing, or use toolbar buttons. Press **Insert** to add, **Delete** to remove selected row.

## Toolbar with Edit Actions

Add edit-related toolbar items:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

## Edit Modes

### Inline (Normal) Mode

The selected row switches to an editable state in place. This is the **default** mode:

```cshtml
<e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true" mode="Normal"></e-grid-editSettings>
```

### Dialog Mode

Opens a dialog popup for editing the selected record:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true" mode="Dialog"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Batch Mode

Edit multiple cells across rows simultaneously; commit all changes with a single Save:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true" mode="Batch"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Cell Mode

Cell editing allows users to modify individual cells inline by clicking and updating values directly within the grid. It is the fastest way to update data, enabling quick edits with a single click and immediate saving.

```cshtml
@using Syncfusion.EJ2.Grids
<ejs-grid id="Grid">
    <e-grid-editSettings mode="Cell" allowEditing="true"></e-grid-editSettings>
    <!-- columns -->
</ejs-grid>

```

## Edit Types

Specify the input control used when editing a column with `editType`:

| `editType` | Control | Use for |
|---|---|---|
| `stringedit` | TextBox | String/text fields |
| `numericedit` | NumericTextBox | Number fields |
| `datepickeredit` | DatePicker | Date fields |
| `datetimepickeredit` | DateTimePicker | DateTime fields |
| `dropdownedit` | DropDownList | Enum/select fields |
| `booleanedit` | CheckBox | Boolean fields |
| `timepickeredit` | TimePicker | Time fields |

```cshtml
<e-grid-column field="CustomerName" headerText="Customer Name" editType="stringedit"></e-grid-column>
<e-grid-column field="Freight" headerText="Freight" editType="numericedit"></e-grid-column>
<e-grid-column field="ShipCountry" headerText="Ship Country" editType="dropdownedit"></e-grid-column>
<e-grid-column field="OrderDate" headerText="Order Date" editType="datepickeredit"></e-grid-column>
<e-grid-column field="OrderTime" headerText="Order Time" editType="datetimepickeredit"></e-grid-column>
<e-grid-column field="Verified" headerText="Verified" editType="booleanedit"></e-grid-column>
```

## Command Column Editing

Add per-row Edit/Delete/Save/Cancel buttons using a command column:

```cshtml
<e-grid-column headerText="Actions" width="150">
    <e-commands>
        <e-command type="Edit" buttonOption="@(new CommandButtonOptions() { iconCss = "e-icons e-edit", cssClass = "e-flat" })"></e-command>
        <e-command type="Delete" buttonOption="@(new CommandButtonOptions() { iconCss = "e-icons e-delete", cssClass = "e-flat" })"></e-command>
        <e-command type="Save" buttonOption="@(new CommandButtonOptions() { iconCss = "e-icons e-update", cssClass = "e-flat" })"></e-command>
        <e-command type="Cancel" buttonOption="@(new CommandButtonOptions() { iconCss = "e-icons e-cancel-icon", cssClass = "e-flat" })"></e-command>
    </e-commands>
</e-grid-column>
```

## Template Editing

Use a custom template for the edit form in Dialog mode:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true" 
          toolbar="@(new List<string>() {"Add","Edit","Delete","Update","Cancel"})">
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true" 
                        mode="Dialog" template="#dialogtemplate"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="ShipCountry" headerText="Ship Country" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script id="dialogtemplate" type="text/x-template">
    <div id="dialogTemp">
        <div class="form-group">
            <label for="OrderID">Order ID</label>
            <input id="OrderID" name="OrderID" type="text" disabled />
        </div>
        <div class="form-group">
            <label for="CustomerID">Customer ID</label>
            <input id="CustomerID" name="CustomerID" type="text" />
        </div>
        <div class="form-group">
            <label for="ShipCountry">Ship Country</label>
            <input id="ShipCountry" name="ShipCountry" type="text" />
        </div>
    </div>
</script>
```

### Undo and Redo Editing

Undo and redo revert and reapply edit actions: cell edits, row additions, and row deletions. They work in all edit modes: Normal (inline), Dialog, Batch, and cell editing. Set `enableUndoRedo="true"` in `e-grid-editSettings` to turn them on.

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.DataSource" height="273px"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel", "Undo", "Redo" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true"
                         enableUndoRedo="true" undoRedoLimit="10" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="140"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" textAlign="Right" editType="numericedit" format="C2" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

- The `Undo` toolbar item reverts the last edit action. The `Redo` item reapplies the last undone action. Both are disabled when there is nothing to undo or redo.
- `undoRedoLimit` is the maximum number of actions kept in the stack. The default is `20`. When the limit is reached, the oldest action is dropped.

| Property | Behavior |
|---|---|
| `enableUndoRedo` | Enables undo and redo for editing actions. |
| `undoRedoLimit` | Maximum number of stored actions. Default `20`. |
| `enableBatchUndoRedo` | In `Batch` mode, keeps undo and redo available after the batch changes are saved to the data source. |

#### Keyboard shortcuts

When `enableUndoRedo` is `true`, the shortcuts work even if `Undo` and `Redo` are not in the toolbar.

| Shortcut | Action |
|---|---|
| Ctrl + Z | Undo the last edit action |
| Ctrl + Y or Ctrl + Shift + Z | Redo the last undone action |

On macOS, use Cmd instead of Ctrl.

#### Batch editing

Use `mode="Batch"` with both `enableUndoRedo="true"` and `enableBatchUndoRedo="true"`. Batch changes stay pending until a batch save. With `enableBatchUndoRedo`, undo and redo stay available after the save.

```cshtml
<e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true"
                     enableUndoRedo="true" enableBatchUndoRedo="true" mode="Batch"></e-grid-editSettings>
```

## Cancel Cell Editing Based on Condition

Cancel the edit operations for particular a cell based on specific conditions.

```cshtml
@using Syncfusion.EJ2.Grids
<ejs-grid id="Grid"
          dataSource="@ViewBag.DataSource"
          actionBegin="onActionBegin">
    <e-grid-editSettings mode="Cell" allowEditing="true"></e-grid-editSettings>
    <!-- columns -->
</ejs-grid>
<script>
    function onActionBegin(args) {
        if (args.requestType === 'beginEdit') {
            // Prevent editing completed orders
            if (args.rowData['Status'] === 'Completed') {
                args.cancel = true;
                alert('Cannot edit completed orders');
            }

            // Prevent editing specific column
            if (args.columnName === 'OrderID') {
                args.cancel = true;
            }
        }
    }
</script>
```

## Single-Click Cell Editing

Enable cell editing with a single click instead of double-click:

```cshtml
@using Syncfusion.EJ2.Grids

<ejs-grid id="Grid"
          dataSource="@ViewBag.DataSource"
          actionComplete="onGridCreated">
    <e-grid-editSettings mode="Cell" allowEditing="true"></e-grid-editSettings>
    <!-- columns -->
</ejs-grid>
<script>
    function onGridCreated() {
        var grid = document.getElementById("Grid").ej2_instances[0];
        grid.element.addEventListener('click', function (args) {
            var target = args.target;
            if (target.classList.contains('e-rowcell')) {
                var rowIndex = parseInt(target.getAttribute('data-index'));
                var colIndex = parseInt(target.getAttribute('aria-colindex')) - 1;
                grid.editModule.editCell(
                    rowIndex,
                    grid.getColumnByIndex(colIndex).field
                );
            }
        });
    }
</script>
```

## Disable Editing for a Column

Set `allowEditing="false"` on a column to make it read-only. A column with `isPrimaryKey="true"` is not editable either. You can also change it at run time:

```cshtml
<e-grid-column field="Freight" headerText="Freight" editType="numericedit" allowEditing="false" width="120"></e-grid-column>
```

```javascript
var grid = document.getElementById("Grid").ej2_instances[0];
grid.getColumnByField("Freight").allowEditing = false;
```

To block a whole row, cancel `beginEdit` in `actionBegin`. To block a single cell, use the `cellEdit` event.

## Customize the Delete Confirmation Dialog

Set `showDeleteConfirmDialog="true"` in `e-grid-editSettings`. Change the dialog text with `L10n.load`, and change the header or close icon through `grid.editModule.dialogObj` in `toolbarClick`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" toolbarClick="toolbarClick"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" showDeleteConfirmDialog="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    ej.base.L10n.load({
        'en-US': {
            grid: {
                'OKButton': 'YES',
                'CancelButton': 'Discard',
                'ConfirmDelete': 'Are you sure you want to delete the selected Record?'
            }
        }
    });
    function toolbarClick(args) {
        if (args.item.text === 'Delete') {
            var dialogObj = document.getElementById('Grid').ej2_instances[0].editModule.dialogObj;
            dialogObj.header = 'Delete Confirmation Dialog';
            dialogObj.showCloseIcon = true;
        }
    }
</script>
```

## Update a Boolean Column with a Single Click

In Normal edit mode, render a CheckBox in a column template through `queryCellInfo`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" queryCellInfo="queryCellInfo"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="Verified" headerText="Verified" template="#template" width="90"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script type="text/x-template" id="template">
    <input type="checkbox" id="checkbox">
</script>
<script>
    function queryCellInfo(args) {
        if (args.column.headerText === 'Verified') {
            var checkbox = new ej.buttons.CheckBox({ checked: args.data.Verified });
            checkbox.appendTo(args.cell.querySelector('input'));
        }
    }
</script>
```

## Edit an Enum Column with a DropDownList

Use the column `edit` property with `create`, `read` and `write` functions to render a DropDownList. Copy the row data in `actionBegin` and write the selected value back on `save`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" actionBegin="actionBegin" actionComplete="actionComplete"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editsettings allowEditing="true" allowAdding="true" allowDeleting="true"></e-grid-editsettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="100" textAlign="Right"></e-grid-column>
        <e-grid-column field="FeedbackDetails" headerText="Employee Feedback" width="120" edit="@(new {create = "create", read = "read", write = "write"})"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    var dropDownObj, dropDownElem, orderData;
    var Feedback = { Positive: 0, Negative: 1 };
    var dropDownEnumValue = Object.keys(Feedback).filter((key) => !isNaN(Number(Feedback[key])));

    function create(args) {
        dropDownElem = document.createElement('input');
        return dropDownElem;
    }
    function read(args) {
        return dropDownObj.text;
    }
    function write(args) {
        dropDownObj = new ej.dropdowns.DropDownList({
            dataSource: dropDownEnumValue,
            fields: { text: 'FeedbackDetails', value: 'FeedbackDetails' },
            value: orderData.FeedbackDetails,
            change: function () {
                if (dropDownObj && orderData) {
                    orderData.FeedbackDetails = dropDownObj.value;
                }
            }
        });
        dropDownObj.appendTo(dropDownElem);
        args.element.value = args.rowData.FeedbackDetails;
    }
    function actionComplete(args) {
        if (args.requestType === 'beginEdit') {
            var grid = document.getElementById("Grid").ej2_instances[0];
            var rowData = grid.getCurrentViewRecords()[args.rowIndex];
            dropDownObj.value = rowData.FeedbackDetails;
            dropDownObj.dataBind();
        }
    }
    function actionBegin(args) {
        if (args.requestType === 'beginEdit' || args.requestType === 'add') {
            orderData = Object.assign({}, args.rowData);
        }
        if (args.requestType === 'save') {
            (args.data)['FeedbackDetails'] = orderData['FeedbackDetails'];
        }
    }
</script>
```

## Edit a Complex Column

Complex fields bind with a dot (`Name.FirstName`). In a custom edit template, use three underscores in the input `name` instead (`Name___FirstName`), so the grid can save the value:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.ComplexDataSource">
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" width="120" textAlign="Right"></e-grid-column>
        <e-grid-column field="Name.FirstName" headerText="First Name" editTemplate="#firstNameEditTemplate" width="200"></e-grid-column>
        <e-grid-column field="Name.LastName" headerText="Last Name" editTemplate="#lastNameEditTemplate" width="200"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script id="firstNameEditTemplate">
    @{
        <input class="e-input" type="text" name="Name___FirstName" id="Name___FirstName" value="${Name.FirstName}" />
    }
</script>
<script id="lastNameEditTemplate">
    @{
        <input class="e-input" type="text" name="Name___LastName" id="Name___LastName" value="${Name.LastName}" />
    }
</script>
```

## Edit a Foreign Key Column with a ComboBox

A foreign key column edits with a DropDownList by default. To use a ComboBox, supply `create`, `read`, `destroy` and `write` through the `edit` property:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editsettings allowEditing="true" allowAdding="true" allowDeleting="true"></e-grid-editsettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="EmployeeID" headerText="Employee Name" foreignKeyValue="FirstName" dataSource="@ViewBag.EmployeeDataSource" edit="@(new {create = "create", read = "read", destroy="destroy", write = "write"})" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    var comboBoxData = [
        { FirstName: 'Nancy', EmployeeID: 1 },
        { FirstName: 'Andrew', EmployeeID: 6 },
        { FirstName: 'Janet', EmployeeID: 3 }
    ];
    var comboBoxObj;
    function create(args) {
        return ej.base.createElement('input');
    }
    function read(args) {
        var employeeData = @Html.Raw(JsonConvert.SerializeObject(ViewBag.EmployeeDataSource));
        var value = new ej.data.DataManager(employeeData).executeLocal(new ej.data.Query().where('FirstName', 'equal', comboBoxObj.value));
        return value.length && value[0]['EmployeeID']; // convert the foreign key text back to its key
    }
    function destroy() {
        comboBoxObj.destroy();
    }
    function write(args) {
        comboBoxObj = new ej.dropdowns.ComboBox({
            dataSource: comboBoxData,
            fields: { value: args.column.foreignKeyValue },
            value: args.foreignKeyData[0][args.column.foreignKeyValue]
        });
        comboBoxObj.appendTo(args.element);
    }
</script>
```

## Perform CRUD Externally

These grid methods run CRUD actions from outside the grid:

| Method | Action |
|---|---|
| `addRecord` | Adds a record. With no data, it shows the add form. |
| `startEdit` | Edits the selected row. |
| `deleteRecord` | Deletes the selected row. |
| `endEdit` | Saves the record when the grid is in edit state. |
| `closeEdit` | Cancels the edit state. |

### Separate Toolbar

```cshtml
<ejs-toolbar id="Toolbar" clicked="onToolbarClick">
    <e-toolbar-items>
        <e-toolbar-item id="add" text="Add"></e-toolbar-item>
        <e-toolbar-item id="edit" text="Edit"></e-toolbar-item>
        <e-toolbar-item id="delete" text="Delete"></e-toolbar-item>
        <e-toolbar-item id="update" text="Update"></e-toolbar-item>
        <e-toolbar-item id="cancel" text="Cancel"></e-toolbar-item>
    </e-toolbar-items>
</ejs-toolbar>

<ejs-grid id="Grid" dataSource="@ViewBag.DataSource">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" textAlign="Right" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" validationRules="@(new { required=true})" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function onToolbarClick(args) {
        var grid = document.getElementById("Grid").ej2_instances[0];
        switch (args.item.id) {
            case 'add': grid.addRecord(); break;
            case 'edit': grid.startEdit(); break;
            case 'delete': grid.deleteRecord(); break;
            case 'update': grid.endEdit(); break;
            case 'cancel': grid.closeEdit(); break;
        }
    }
</script>
```

### External Form

Handle `rowSelected` to copy the selected row into form inputs. On Save, call `grid.updateRow(index, selectedProduct)` with the selected row index:

```javascript
function rowSelected(args) {
    selectedProduct = Object.assign({}, args.data);
    orderIdInput.value = selectedProduct.OrderID;
    customerIdInput.value = selectedProduct.CustomerID;
}
document.getElementById('save').onclick = function () {
    var grid = document.getElementById("Grid").ej2_instances[0];
    var index = grid.getSelectedRowIndexes()[0];
    grid.updateRow(index, selectedProduct);
};
```

The form inputs (`orderIdInput`, `customerIdInput`) are NumericTextBox and TextBox instances bound to the form fields. The grid sets `rowSelected="rowSelected"` and `allowEditing="true"` in `e-grid-editSettings`.

## Server-Side Persistence

Handle CRUD operations server-side using action methods. The grid automatically posts data on Add, Edit, Delete:

```csharp
[HttpPost]
public ActionResult Insert([FromBody] OrdersDetails value) 
{
    OrdersDetails.GetAllRecords().Insert(0, value);
    return Json(value);
}

[HttpPost]
public ActionResult Update([FromBody] OrdersDetails value) 
{
    var data = OrdersDetails.GetAllRecords().FirstOrDefault(o => o.OrderID == value.OrderID);
    if (data != null) 
    { 
        data.CustomerID = value.CustomerID; 
        data.Freight = value.Freight; 
    }
    return Json(value);
}

[HttpPost]
public ActionResult Delete(int key) 
{
    OrdersDetails.GetAllRecords().Remove(
        OrdersDetails.GetAllRecords().FirstOrDefault(o => o.OrderID == key)
    );
    return Json(key);
}
```

Configure the grid to use these endpoints:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" 
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })"
          beforeBatchDelete="beforeBatchDelete"
          actionBegin="onActionBegin"
          actionComplete="onActionComplete">
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>

<script>
    function onActionComplete(args) {
        if (args.requestType === 'save' || args.requestType === 'delete') {
            alert('Data saved successfully');
        }
    }
</script>
```


