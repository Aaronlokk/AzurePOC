using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AzureDocIntPOC.Models;

namespace AzureDocIntPOC.Services;

public class DocumentIntelligenceService
{
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly string _apiKey;
    private const string ApiVersion = "2024-11-30";

    public DocumentIntelligenceService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _endpoint = config["AzureDocIntelligence:Endpoint"]
            ?? throw new InvalidOperationException("Azure endpoint not configured. Add AzureDocIntelligence:Endpoint to appsettings.json.");
        _apiKey = config["AzureDocIntelligence:ApiKey"]
            ?? throw new InvalidOperationException("Azure API key not configured. Add AzureDocIntelligence:ApiKey to appsettings.json.");
    }

    public async Task<AnalysisResult> AnalyzeAsync(AnalysisRequest request)
    {
        try
        {
            var operationUrl = await SubmitDocumentAsync(request);
            if (operationUrl is null)
                return new AnalysisResult { Success = false, ErrorMessage = "Failed to submit document to Azure." };

            var json = await PollForResultAsync(operationUrl);
            if (json is null)
                return new AnalysisResult { Success = false, ErrorMessage = "Analysis timed out or failed on Azure's side." };

            return ParseResult(json, request.ModelId);
        }
        catch (HttpRequestException ex)
        {
            return new AnalysisResult { Success = false, ErrorMessage = $"HTTP error: {ex.Message}" };
        }
        catch (Exception ex)
        {
            return new AnalysisResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    // ── Submit document ────────────────────────────────────────────────────────
    private async Task<string?> SubmitDocumentAsync(AnalysisRequest request)
    {
        var url = $"{_endpoint.TrimEnd('/')}/documentintelligence/documentModels/{request.ModelId}:analyze?api-version={ApiVersion}";

        HttpRequestMessage httpReq;

        if (request.FileBytes is not null)
        {
            httpReq = new HttpRequestMessage(HttpMethod.Post, url);
            httpReq.Headers.Add("Ocp-Apim-Subscription-Key", _apiKey);
            httpReq.Content = new ByteArrayContent(request.FileBytes);
            httpReq.Content.Headers.ContentType = new MediaTypeHeaderValue(
                request.ContentType ?? "application/octet-stream");
        }
        else if (request.DocumentUrl is not null)
        {
            httpReq = new HttpRequestMessage(HttpMethod.Post, url);
            httpReq.Headers.Add("Ocp-Apim-Subscription-Key", _apiKey);
            var body = JsonSerializer.Serialize(new { urlSource = request.DocumentUrl });
            httpReq.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        else
        {
            throw new ArgumentException("Either FileBytes or DocumentUrl must be provided.");
        }

        var response = await _http.SendAsync(httpReq);
        response.EnsureSuccessStatusCode();

        return response.Headers.TryGetValues("Operation-Location", out var vals)
            ? vals.First() : null;
    }

    // ── Poll for result ────────────────────────────────────────────────────────
    private async Task<string?> PollForResultAsync(string operationUrl, int maxAttempts = 20)
    {
        for (int i = 0; i < maxAttempts; i++)
        {
            await Task.Delay(1500);

            var req = new HttpRequestMessage(HttpMethod.Get, operationUrl);
            req.Headers.Add("Ocp-Apim-Subscription-Key", _apiKey);

            var res = await _http.SendAsync(req);
            res.EnsureSuccessStatusCode();

            var json = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            var status = doc.RootElement.GetProperty("status").GetString();
            if (status == "succeeded") return json;
            if (status == "failed") return null;
        }
        return null;
    }

    // ── Parse response JSON ────────────────────────────────────────────────────
    private static AnalysisResult ParseResult(string json, string modelId)
    {
        var result = new AnalysisResult
        {
            Success = true,
            RawJson = FormatJson(json),
            ModelUsed = modelId
        };

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("analyzeResult", out var analyzeResult))
            return result;

        // Text lines (all models)
        if (analyzeResult.TryGetProperty("pages", out var pages))
        {
            foreach (var page in pages.EnumerateArray())
                if (page.TryGetProperty("lines", out var lines))
                    foreach (var line in lines.EnumerateArray())
                        if (line.TryGetProperty("content", out var content))
                            result.Lines.Add(content.GetString() ?? "");
        }

        // Key-value fields (invoice, receipt, ID, etc.)
        if (analyzeResult.TryGetProperty("documents", out var documents))
        {
            foreach (var document in documents.EnumerateArray())
            {
                if (document.TryGetProperty("confidence", out var conf))
                    result.ConfidenceScore = conf.GetDouble();

                if (document.TryGetProperty("fields", out var fields))
                {
                    foreach (var field in fields.EnumerateObject())
                    {
                        var value = "";
                        var confidence = 0.0;

                        if (field.Value.TryGetProperty("valueString", out var vs))
                            value = vs.GetString() ?? "";
                        else if (field.Value.TryGetProperty("content", out var vc))
                            value = vc.GetString() ?? "";

                        if (field.Value.TryGetProperty("confidence", out var fc))
                            confidence = fc.GetDouble();

                        result.Fields.Add(new ExtractedField
                        {
                            Name = field.Name,
                            Value = value,
                            Confidence = confidence
                        });
                    }
                }
            }
        }

        // Tables (layout model)
        if (analyzeResult.TryGetProperty("tables", out var tables))
        {
            foreach (var table in tables.EnumerateArray())
            {
                var t = new ExtractedTable
                {
                    RowCount = table.TryGetProperty("rowCount", out var rc) ? rc.GetInt32() : 0,
                    ColumnCount = table.TryGetProperty("columnCount", out var cc) ? cc.GetInt32() : 0
                };

                if (table.TryGetProperty("cells", out var cells))
                    foreach (var cell in cells.EnumerateArray())
                        t.Cells.Add(new TableCell
                        {
                            RowIndex = cell.TryGetProperty("rowIndex", out var ri) ? ri.GetInt32() : 0,
                            ColumnIndex = cell.TryGetProperty("columnIndex", out var ci) ? ci.GetInt32() : 0,
                            Content = cell.TryGetProperty("content", out var ct) ? ct.GetString() : "",
                            Kind = cell.TryGetProperty("kind", out var k) ? k.GetString() : "content"
                        });

                result.Tables.Add(t);
            }
        }

        return result;
    }

    private static string FormatJson(string json)
    {
        try
        {
            var obj = JsonSerializer.Deserialize<object>(json);
            return JsonSerializer.Serialize(obj, new JsonSerializerOptions { WriteIndented = true });
        }
        catch { return json; }
    }
}
