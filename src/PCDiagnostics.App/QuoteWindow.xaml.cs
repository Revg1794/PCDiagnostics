using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using PCDiagnostics.Core.Models;
using PCDiagnostics.Core.Reporting;

namespace PCDiagnostics.App;

public partial class QuoteWindow : Window
{
    private readonly ObservableCollection<QuoteLineItemViewModel> _lineItems = new();
    private readonly ScanReport _report;
    private readonly string _clientName;
    private readonly string _technicianName;
    private readonly string _technicianEmail;
    private readonly string _technicianPhone;

    public QuoteWindow(ScanReport report, string clientName, string technicianName, string technicianEmail, string technicianPhone)
    {
        InitializeComponent();

        _report = report;
        _clientName = clientName;
        _technicianName = technicianName;
        _technicianEmail = technicianEmail;
        _technicianPhone = technicianPhone;

        ClientText.Text = clientName;
        MachineText.Text = $"Machine: {report.MachineName}";
        TechnicianText.Text = string.IsNullOrWhiteSpace(technicianName) ? "N/A" : technicianName;

        var contactParts = new[] { technicianEmail, technicianPhone }.Where(s => !string.IsNullOrWhiteSpace(s));
        TechnicianContactText.Text = string.Join("  |  ", contactParts);

        foreach (var finding in report.Results.Where(r => r.Severity is Severity.Warning or Severity.Critical))
        {
            AddLineItem($"{finding.Name}: {finding.Message}", 0m);
        }

        _lineItems.CollectionChanged += (_, _) => UpdateTotal();
        LineItemsGrid.ItemsSource = _lineItems;
        UpdateTotal();
    }

    private void AddLineItem(string description, decimal price)
    {
        var item = new QuoteLineItemViewModel { Description = description, Price = price, Included = true };
        item.PropertyChanged += LineItem_PropertyChanged;
        _lineItems.Add(item);
    }

    private void LineItem_PropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateTotal();

    private void UpdateTotal()
    {
        var total = _lineItems.Where(i => i.Included).Sum(i => i.Price);
        TotalText.Text = $"Total: {total:C}";
    }

    private void AddLineItemButton_Click(object sender, RoutedEventArgs e)
    {
        AddLineItem("New line item", 0m);
    }

    private void RemoveLineItemButton_Click(object sender, RoutedEventArgs e)
    {
        if (LineItemsGrid.SelectedItem is QuoteLineItemViewModel selected)
        {
            selected.PropertyChanged -= LineItem_PropertyChanged;
            _lineItems.Remove(selected);
        }
    }

    private void ExportPdfButton_Click(object sender, RoutedEventArgs e)
    {
        LineItemsGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);

        var quote = new Quote
        {
            ClientName = _clientName,
            MachineName = _report.MachineName,
            TechnicianName = _technicianName,
            TechnicianEmail = _technicianEmail,
            TechnicianPhone = _technicianPhone,
            CreatedAt = DateTimeOffset.Now,
            LineItems = _lineItems.Select(i => new QuoteLineItem
            {
                Description = i.Description,
                Price = i.Price,
                Included = i.Included
            }).ToList(),
            Notes = NotesBox.Text
        };

        var dialog = new SaveFileDialog
        {
            Filter = "PDF quote (*.pdf)|*.pdf",
            FileName = $"Quote-{_clientName}-{DateTime.Now:yyyyMMdd-HHmm}.pdf"
        };

        if (dialog.ShowDialog(this) == true)
        {
            QuotePdfExporter.Export(quote, dialog.FileName);
            MessageBox.Show(this, "Quote PDF saved.", "PC Diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
