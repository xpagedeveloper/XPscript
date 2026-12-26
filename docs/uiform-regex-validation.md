# UIForm regex validation

Set regex validation on the field object with `field.RegexPattern = pattern`. Set `field.Required = True` to make the value mandatory.

Supported fields:

- `TextField`
- `TextArea`
- `PasswordField`
- `EmailField`
- `UrlField`
- `TelField`
- `RichTextField`

Example:

```xpscript
Dim form As New UIForm("Customer")

Dim customerCode As New UIText("customerCode")
customerCode.Label = "Customer code"
Call form.Add(customerCode)
customerCode.Required = True
customerCode.RegexPattern = "^[A-Z]{3}-[0-9]{4}$"
customerCode.Placeholder = "ABC-1234"

Call form.ShowDialog()
```

An empty `RegexPattern` clears regex validation for the field.

The pattern is validated when assigned. Invalid patterns produce a runtime error. Patterns are limited to 1024 characters and may not contain control characters.

Submitted non-empty text is checked with .NET regular expressions using culture-invariant matching and a bounded match timeout. The server runtime validates the value again when handling a submitted form, so browser-side validation is never the security boundary.

Regex validation is independent of `field.Required`, `field.MinLength` and `field.MaxLength`. Empty values are accepted by regex validation unless the field is also required.
