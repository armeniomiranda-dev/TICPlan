# Validation in ASP.NET Core Grid

## Table of Contents
- [Overview](#overview)
- [Built-in Validators](#built-in-validators)
- [Edit Types with Validation](#built-in-validators)
- [Custom Validation](#custom-validation)
- [Dynamic Validation Rules](#dynamic-validation-rules)
- [Change the Position of the Error Message](#change-the-position-of-the-error-message)
- [Server-Side Validation and Custom Error Messages](#server-side-validation-and-custom-error-messages)
- [Prevent Duplicate Rows](#prevent-duplicate-rows)

## When to Use This

- Validate user input during editing
- Apply built-in validation rules
- Create custom validation logic
- Implement dynamic validation
- Handle server-side validation

## Overview

Validation ensures data quality before saving. Define `validationRules` on columns to validate user input during editing.

## Built-in Validators

Specify validation rules using the `validationRules` property on `<e-grid-column>`:

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" allowPaging="true"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editSettings allowAdding="true" allowEditing="true" allowDeleting="true" mode="Dialog"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" 
                      validationRules="@(new { required=true })" 
                      isPrimaryKey="true" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" 
                      validationRules="@(new { required=true, minLength=3, maxLength=5 })" 
                      width="150"></e-grid-column>
        <e-grid-column field="Freight" headerText="Freight" editType="numericedit"
                      validationRules="@(new { required=true, min=0, max=1000 })" 
                      width="120"></e-grid-column>
        <e-grid-column field="OrderDate" headerText="Order Date" editType="datepickeredit" 
                      validationRules="@(new { required=true })" 
                      format="yMd" width="150"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
```

### Validation Rules Reference

| Rule | Data Type | Description | Example |
|------|-----------|-------------|---------|
| `required` | All | Field must have value | `required=true` |
| `minLength` | String | Min string length | `minLength=3` |
| `maxLength` | String | Max string length | `maxLength=50` |
| `min` | Number/Date | Minimum value | `min=0` |
| `max` | Number/Date | Maximum value | `max=1000` |

## Edit Types with Validation

Use appropriate `editType` with validation:

```cshtml
<!-- String with length validation -->
<e-grid-column field="CustomerName" headerText="Customer" editType="stringedit" 
              validationRules="@(new { required=true, minLength=5 })"
              width="150"></e-grid-column>

<!-- Number with range validation -->
<e-grid-column field="Quantity" headerText="Quantity" editType="numericedit" 
              validationRules="@(new { required=true, min=1, max=999 })"
              width="120"></e-grid-column>

<!-- Date with required validation -->
<e-grid-column field="ShipDate" headerText="Ship Date" editType="datepickeredit" 
              validationRules="@(new { required=true })"
              format="yMd" width="150"></e-grid-column>

<!-- Dropdown/Select with required validation -->
<e-grid-column field="ShipCountry" headerText="Ship Country" editType="dropdownedit" 
              validationRules="@(new { required=true })"
              width="150"></e-grid-column>

<!-- Boolean/Checkbox -->
<e-grid-column field="Verified" headerText="Verified" editType="booleanedit" 
              width="80"></e-grid-column>
```

## Custom Validation

Set a rule to an array of `[function, 'message']`. The function receives `args` and returns `true` when the value is valid. Assign the rules in the `load` event:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.DataSource" height="273px" load="load"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="100" validationRules="@(new { required= true })"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" type="string" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function load(args) {
        var grid = document.getElementById("grid").ej2_instances[0];
        grid.getColumnByField("CustomerID").validationRules = { required: true, minLength: [customFunction, 'Need atleast 5 letters'] };
    }
    function customFunction(args) {
        return args['value'].length >= 5;
    }
</script>
```

### Custom Validation Based on a Dropdown Change

To validate one column by the value of another, update the error message in the `change` event of the first dropdown. Read the form object from `grid.editModule.formObj.element['ej2_instances'][0]` and set `formObject.rules['Salary']['required'][1]`.

```cshtml
@{
    var jobRole = new List<object> { new { role = "Team Lead" }, new { role = "Manager" }, new { role = "Engineer" }, new { role = "Sales" }, new { role = "Support" } };
    var salaryDetails = new List<object> { new { Salary = 6000 }, new { Salary = 17000 }, new { Salary = 26000 }, new { Salary = 40000 }, new { Salary = 65000 } };
    var roleDropDownList = new Syncfusion.EJ2.DropDowns.DropDownList() { DataSource = jobRole, Query = "new ej.data.Query()", Fields = new Syncfusion.EJ2.DropDowns.DropDownListFieldSettings() { Value = "role", Text = "role" }, AllowFiltering = true, Change = "valueChange" };
    var salaryDropDownList = new Syncfusion.EJ2.DropDowns.DropDownList() { DataSource = salaryDetails, Query = "new ej.data.Query()", Fields = new Syncfusion.EJ2.DropDowns.DropDownListFieldSettings() { Value = "Salary", Text = "Salary" }, AllowFiltering = true, Change = "customFunction" };
}
<ejs-grid id="grid" dataSource="@ViewBag.DataSource" height="273px" load="load" actionBegin="actionBegin"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="EmployeeID" headerText="Employee ID" isPrimaryKey="true" textAlign="Right" width="100" validationRules="@(new { required= true })"></e-grid-column>
        <e-grid-column field="Role" headerText="Role" width="120" editType="dropdownedit" edit="new {@params = roleDropDownList }" validationRules="@(new { required= true })"></e-grid-column>
        <e-grid-column field="Salary" headerText="Salary" textAlign="Right" editType="dropdownedit" edit="new {@params = salaryDropDownList }" width="120" validationRules="@(new { required= true })"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    window.role = '';
    function customFunction(args) {
        var grid = document.getElementById("grid").ej2_instances[0];
        var formObject = grid.editModule.formObj.element['ej2_instances'][0];
        let salary = parseInt(args.value);
        if (window.role === 'Sales') {
            if (salary >= 5000 && salary < 15000) return true;
            formObject.rules['Salary']['required'][1] = 'Please enter valid Sales Salary >=5000 and< 15000';
        }
        // Repeat for the other roles (Support, Engineer, Team Lead, Manager) with their salary ranges.
        return false;
    }
    function valueChange(args) {
        var grid = document.getElementById("grid").ej2_instances[0];
        window.role = args.value.toString();
        var formObject = grid.editModule.formObj.element['ej2_instances'][0];
        if (window.role === 'Sales') {
            formObject.rules['Salary']['required'][1] = 'Please enter valid Sales Salary >=5000 and< 15000';
        }
        // Set the message for each other role the same way.
    }
    function load() {
        var grid = document.getElementById("grid").ej2_instances[0];
        grid.getColumnByField('Salary').validationRules = { required: [customFunction, 'Please enter valid salary'] };
    }
    function actionBegin(args) {
        window.role = args.rowData.Role;
    }
</script>
```

The staging docs handle all five roles in `customFunction` and `valueChange`. This sample shows one role to keep the pattern short.

### Custom Validation for a Numeric Column

Define the rule functions in `load`. To re-validate as the user changes the value, store the edit form in `actionComplete` and call `validate()` on it from the numeric editor's `change` event, which you set through the column `edit` params.

```javascript
function load(args) {
    var grid = document.getElementById("grid").ej2_instances[0];
    grid.getColumnByField("Freight").validationRules = {
        required: true,
        min: [customFunctionOne, 'Please enter a value greater than 1'],
        max: [customFunction, 'Please enter a value less than 1000']
    };
}
function customFunction(args) { return args['value'] <= 1000; }
function customFunctionOne(args) { return args['value'] >= 1; }
function onActionComplete(args) {
    if (args.requestType === "beginEdit" || args.requestType === "add") {
        formElement = args.form;
    }
}
function onChange() {
    formElement['ej2_instances'][0].validate();
}
```

```cshtml
<e-grid-column field="CustomerID" headerText="Customer Name" type="string" edit="@(new { @params = new Syncfusion.EJ2.Inputs.NumericTextBox() { Change = "onChange" } })" width="120"></e-grid-column>
```

## Dynamic Validation Rules

Use `addRules` and `removeRules` on the edit form object (`grid.editModule.formObj`). Rules are matched by the input `name`. This example adds a rule on `beginEdit` or `add` when a CheckBox is checked:

```cshtml
<ejs-checkbox id="checkbox" checked="true" label="Enable/Disable validation rule for CustomerID column"></ejs-checkbox>
<ejs-grid id="grid" dataSource="@ViewBag.DataSource" height="273px" actionComplete="actionComplete"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="100" validationRules="@(new { required= true })"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" type="string" width="120"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function actionComplete(args) {
        var grid = document.getElementById("grid").ej2_instances[0];
        var formObject = grid.editModule.formObj;
        var customerIDRules = {
            required: true,
            minLength: [5, 'Customer ID should have a minimum length of 5 characters']
        };
        if (args.requestType === 'beginEdit' || args.requestType === 'add') {
            var checkbox = document.getElementById("checkbox").ej2_instances[0];
            if (checkbox.checked) {
                formObject.addRules('CustomerID', customerIDRules);
            }
        }
    }
</script>
```

To remove a rule, call `formObject.removeRules('CustomerID')`.

## Change the Position of the Error Message

By default the error message shows below the input. Set `customPlacement` on the edit form in `actionComplete` to place it elsewhere. This example places the message to the left of the input in Dialog mode:

```cshtml
<ejs-grid id="grid" dataSource="@ViewBag.DataSource" height="273px" actionComplete="onActionComplete"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Dialog"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="100" validationRules="@(new { required= true })"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer Name" type="string" width="120" validationRules="@(new { required= true })"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    function onActionComplete(args) {
        if (args.requestType == "beginEdit" || args.requestType == "add") {
            var grid = document.getElementById("grid").ej2_instances[0];
            var valueError = ej.grids.getObject('valErrorPlacement', grid.editModule).bind(grid.editModule);
            grid.editModule.formObj.customPlacement = (input, error) => {
                valueError(input, error);
                var element = document.getElementById(input.name + '_Error');
                var tooltipWidth = element.offsetWidth;
                var inputElement = null;
                if (document.querySelector('#' + grid.element.id + input.name)) {
                    inputElement = document.querySelector('#' + grid.element.id + input.name);
                } else if (document.querySelector('#' + input.name)) {
                    inputElement = document.querySelector('#' + input.name);
                }
                var inputPosition = inputElement.getBoundingClientRect();
                element.style.left = (inputPosition.left - tooltipWidth - 16).toString() + 'px';
                element.style.top = inputPosition.top.toString() + 'px';
                element.style.position = 'fixed';
            }
        }
    }
</script>
<style>
    .e-gridform .e-arrow-tip.e-tip-top {
        transform: rotate(90deg);
        left: 121px;
        top: 10px;
    }
</style>
```

## Server-Side Validation and Custom Error Messages

Return `BadRequest` with a `message` from your CRUD actions when a rule fails:

```csharp
[HttpPost]
[Route("api/[controller]/Insert")]
public IActionResult Insert([FromBody] CRUDModel<OrdersDetails> value)
{
    if (value == null)
    {
        return BadRequest(new { message = "Invalid data received." });
    }
    var existingOrder = OrdersDetails.order.FirstOrDefault(or => or.OrderID == value.value.OrderID);
    if (existingOrder == null)
    {
        OrdersDetails.order.Insert(0, value.value);
        return Ok(new { success = true, message = "Order added successfully.", data = value });
    }
    return BadRequest(new { success = false, message = "Duplicate values cannot be inserted." });
}
```

The `actionFailure` event fires when an add, update or delete fails. Read the message from the response in `args.error[0].error`:

```cshtml
<div><p style="color: red; text-align: center" id="errorMessage"></p></div>
<ejs-grid id="Grid" actionFailure="actionFailure" toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Update", "Cancel" })">
    <e-data-manager url='https://localhost:xxxx/api/Grid' insertUrl='https://localhost:xxxx/api/Grid/Insert' updateUrl='https://localhost:xxxx/api/Grid/Update' removeUrl='https://localhost:xxxx/api/Grid/Remove' adaptor="UrlAdaptor"></e-data-manager>
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" width="120" textAlign="Right" isPrimaryKey="true" type="number"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" width="150" type="string"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    let errorMessage = document.getElementById("errorMessage");
    function actionFailure(args) {
        if (args.error && Array.isArray(args.error) && args.error.length > 0 && args.error[0].error) {
            args.error[0].error.json().then(function (data) {
                errorMessage.innerHTML = data.message || "An unknown error occurred.";
            }).catch(function () {
                errorMessage.innerHTML = "Error occurred, but message could not be retrieved.";
            });
        } else {
            errorMessage.innerHTML = "An unexpected error occurred.";
        }
    }
</script>
```

Replace `xxxx` with your port number.

## Prevent Duplicate Rows

Add a custom rule on the `OrderID` field in `actionBegin` when `requestType` is `save`. Validate the form, cancel the save if it fails, then remove the rule. The rule skips the row being edited, so you can still edit existing rows.

```cshtml
<ejs-grid id="Grid" dataSource="@ViewBag.DataSource" height="273" actionBegin="actionBegin" created="created"
          toolbar="@(new List<string>() { "Add", "Edit", "Delete", "Cancel", "Update" })">
    <e-grid-editSettings allowAdding="true" allowDeleting="true" allowEditing="true" mode="Normal"></e-grid-editSettings>
    <e-grid-columns>
        <e-grid-column field="OrderID" headerText="Order ID" isPrimaryKey="true" textAlign="Right" width="120"></e-grid-column>
        <e-grid-column field="CustomerID" headerText="Customer ID" type="string" width="120" validationRules="@(new { required= true })"></e-grid-column>
    </e-grid-columns>
</ejs-grid>
<script>
    var grid;
    var orderIDRules = {
        required: true,
        min: [orderIdCustomValidation, 'The entered value already exists in the column OrderID. Please enter a unique value.']
    };
    function created() {
        grid = this;
    }
    function orderIdCustomValidation(args) {
        return (grid.dataSource).every((data) => {
            return data['OrderID'] + '' !== args['value'] || data['OrderID'] === grid.editModule.editModule.args.rowData['OrderID']
        });
    }
    function actionBegin(args) {
        if (args.requestType === 'save') {
            grid.editModule.formObj.addRules('OrderID', orderIDRules);
            if (!grid.editModule.formObj.validate()) {
                args.cancel = true;
            }
            grid.editModule.formObj.removeRules('OrderID');
        }
    }
</script>
```
