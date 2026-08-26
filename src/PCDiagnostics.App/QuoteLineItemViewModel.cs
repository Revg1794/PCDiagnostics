using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PCDiagnostics.App;

public sealed class QuoteLineItemViewModel : INotifyPropertyChanged
{
    private string _description = "";
    private decimal _price;
    private bool _included = true;

    public string Description
    {
        get => _description;
        set => SetField(ref _description, value);
    }

    public decimal Price
    {
        get => _price;
        set => SetField(ref _price, value);
    }

    public bool Included
    {
        get => _included;
        set => SetField(ref _included, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
