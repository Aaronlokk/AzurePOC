namespace AzureDocIntPOC.Models;

public class AnalysisRequest
{
    public string ModelId { get; set; } = "prebuilt-read";
    public string? DocumentUrl { get; set; }
    public byte[]? FileBytes { get; set; }
    public string? FileName { get; set; }
    public string? ContentType { get; set; }
}

public class AnalysisResult
{
    public bool Success { get; set; }
    public string? ErrorMessage { get; set; }
    public string? RawJson { get; set; }
    public List<ExtractedField> Fields { get; set; } = new();
    public List<string> Lines { get; set; } = new();
    public List<ExtractedTable> Tables { get; set; } = new();
    public string ModelUsed { get; set; } = string.Empty;
    public double? ConfidenceScore { get; set; }
}

public class ExtractedField
{
    public string Name { get; set; } = string.Empty;
    public string? Value { get; set; }
    public double? Confidence { get; set; }
}

public class ExtractedTable
{
    public int RowCount { get; set; }
    public int ColumnCount { get; set; }
    public List<TableCell> Cells { get; set; } = new();
}

public class TableCell
{
    public int RowIndex { get; set; }
    public int ColumnIndex { get; set; }
    public string? Content { get; set; }
    public string? Kind { get; set; }
}

public static class DocumentModels
{
    public static List<ModelOption> Available => new()
    {
        new("prebuilt-read",         "📄 Read (OCR)",      "Extracts all text from any document or image"),
        new("prebuilt-invoice",      "🧾 Invoice",         "Extracts vendor, line items, totals, dates"),
        new("prebuilt-receipt",      "🛒 Receipt",         "Parses merchant, items, tax, total"),
        new("prebuilt-layout",       "📊 Layout",          "Detects tables, paragraphs, structure"),
        new("prebuilt-idDocument",   "🪪 ID Document",     "Reads passports and driver's licences"),
        new("prebuilt-businessCard", "💼 Business Card",   "Extracts name, company, phone, email"),
        new("prebuilt-contract",     "📝 Contract",        "Extracts parties, dates, key clauses"),
    };
}

public record ModelOption(string Id, string Label, string Description);
