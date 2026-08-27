using System.ComponentModel.DataAnnotations;

namespace PCDiagnostics.Server;

/// <summary>Like [EmailAddress], but treats blank as valid. Blazor's form binding turns a
/// submitted-but-untouched InputText into "" rather than null, and EmailAddressAttribute only
/// special-cases null — so an optional email field left empty would otherwise fail validation as
/// "not a valid e-mail address". EmailAddressAttribute is sealed, so this wraps an instance rather
/// than inheriting.</summary>
public sealed class OptionalEmailAddressAttribute : ValidationAttribute
{
    private readonly EmailAddressAttribute _inner = new();

    public override bool IsValid(object? value)
    {
        if (value is string s && string.IsNullOrWhiteSpace(s))
            return true;

        return _inner.IsValid(value);
    }

    public override string FormatErrorMessage(string name) => _inner.FormatErrorMessage(name);
}
