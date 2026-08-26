namespace PCDiagnostics.Core.Models;

public sealed class QuoteLineItem
{
    public required string Description { get; set; }
    public decimal Price { get; set; }
    public bool Included { get; set; } = true;
}

public sealed class Quote
{
    public required string ClientName { get; init; }
    public required string MachineName { get; init; }
    public required string TechnicianName { get; init; }
    public required string TechnicianEmail { get; init; }
    public required string TechnicianPhone { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required List<QuoteLineItem> LineItems { get; init; }
    public string Notes { get; init; } = "";

    public decimal Total => LineItems.Where(i => i.Included).Sum(i => i.Price);
}
