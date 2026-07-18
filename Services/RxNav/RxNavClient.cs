using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace MediAlert.Services.RxNav;

public interface IRxNavClient
{
    Task<string?> GetRxCuiAsync(string drugName, CancellationToken cancellationToken = default);
    Task<List<DrugInteractionResult>> CheckInteractionsAsync(List<string> rxcuis, CancellationToken cancellationToken = default);
}

public sealed class DrugInteractionResult
{
    public string Drug1Name { get; set; } = string.Empty;
    public string Drug1RxCui { get; set; } = string.Empty;
    public string Drug2Name { get; set; } = string.Empty;
    public string Drug2RxCui { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Severity { get; set; } = "N/A";
    public string SourceName { get; set; } = string.Empty;
}

public sealed class RxNavClient : IRxNavClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<RxNavClient> _logger;

    public RxNavClient(HttpClient httpClient, ILogger<RxNavClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<string?> GetRxCuiAsync(string drugName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(drugName)) return null;

        // 1. Try direct lookup first
        var cui = await GetDirectRxCuiAsync(drugName, cancellationToken);
        if (!string.IsNullOrEmpty(cui)) return cui;

        // 2. Try spelling suggestions from RxNav API
        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/spellingsuggestions.json?name={Uri.EscapeDataString(drugName)}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (json != null && json.RootElement.TryGetProperty("suggestionGroup", out var group))
                {
                    if (group.TryGetProperty("suggestionList", out var list) && list.TryGetProperty("suggestion", out var suggestions) && suggestions.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var sug in suggestions.EnumerateArray())
                        {
                            var suggestedName = sug.GetString();
                            if (!string.IsNullOrEmpty(suggestedName))
                            {
                                var suggestedCui = await GetDirectRxCuiAsync(suggestedName, cancellationToken);
                                if (!string.IsNullOrEmpty(suggestedCui)) return suggestedCui;
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting spelling suggestions for {DrugName}", drugName);
        }

        // 3. Try approximate matching candidate lookup
        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/approximateTerm.json?term={Uri.EscapeDataString(drugName)}&maxEntries=3";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (json != null && json.RootElement.TryGetProperty("approximateGroup", out var group))
                {
                    if (group.TryGetProperty("candidate", out var candidates) && candidates.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var cand in candidates.EnumerateArray())
                        {
                            if (cand.TryGetProperty("rxcui", out var rxcuiProp))
                            {
                                var candCui = rxcuiProp.GetString();
                                if (!string.IsNullOrEmpty(candCui)) return candCui;
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting approximate terms for {DrugName}", drugName);
        }

        // 4. Fallback: Trim trailing 'e' (e.g. aspirine -> aspirin)
        if (drugName.EndsWith("e", StringComparison.OrdinalIgnoreCase) && drugName.Length > 3)
        {
            var truncated = drugName.Substring(0, drugName.Length - 1);
            var truncatedCui = await GetDirectRxCuiAsync(truncated, cancellationToken);
            if (!string.IsNullOrEmpty(truncatedCui)) return truncatedCui;
        }

        return null;
    }

    private async Task<string?> GetDirectRxCuiAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/rxcui.json?name={Uri.EscapeDataString(name)}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (json == null) return null;

            if (json.RootElement.TryGetProperty("idGroup", out var idGroup))
            {
                if (idGroup.TryGetProperty("rxconceptId", out var rxconceptId) && rxconceptId.ValueKind == JsonValueKind.Array)
                {
                    foreach (var id in rxconceptId.EnumerateArray())
                    {
                        var cui = id.GetString();
                        if (!string.IsNullOrEmpty(cui)) return cui;
                    }
                }
            }
        }
        catch {}
        return null;
    }

    public async Task<List<DrugInteractionResult>> CheckInteractionsAsync(List<string> rxcuis, CancellationToken cancellationToken = default)
    {
        var results = new List<DrugInteractionResult>();
        if (rxcuis == null || rxcuis.Count < 2) return results;

        try
        {
            var joinedCuis = string.Join("+", rxcuis);
            var url = $"https://rxnav.nlm.nih.gov/REST/interaction/list.json?rxcuis={joinedCuis}";
            
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return results;

            var json = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (json == null) return results;

            if (json.RootElement.TryGetProperty("fullInteractionTypeGroup", out var groups) && groups.ValueKind == JsonValueKind.Array)
            {
                foreach (var group in groups.EnumerateArray())
                {
                    var sourceName = group.TryGetProperty("sourceName", out var srcNameProp) ? srcNameProp.GetString() ?? "" : "";
                    
                    if (group.TryGetProperty("fullInteractionType", out var interactionTypes) && interactionTypes.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var interType in interactionTypes.EnumerateArray())
                        {
                            if (interType.TryGetProperty("interactionPair", out var pairs) && pairs.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var pair in pairs.EnumerateArray())
                                {
                                    var description = pair.TryGetProperty("description", out var descProp) ? descProp.GetString() ?? "" : "";
                                    var severity = pair.TryGetProperty("severity", out var sevProp) ? sevProp.GetString() ?? "N/A" : "N/A";
                                    
                                    if (string.IsNullOrEmpty(severity) || severity.Equals("N/A", StringComparison.OrdinalIgnoreCase) || severity.Equals("None", StringComparison.OrdinalIgnoreCase))
                                    {
                                        var descLower = description.ToLower();
                                        if (descLower.Contains("avoid") || descLower.Contains("serious") || descLower.Contains("fatal") || descLower.Contains("contraindicated") || descLower.Contains("life-threatening") || descLower.Contains("risk of bleeding") || descLower.Contains("severe"))
                                        {
                                            severity = "High";
                                        }
                                        else if (descLower.Contains("monitor") || descLower.Contains("caution") || descLower.Contains("adjust") || descLower.Contains("moderate") || descLower.Contains("may decrease") || descLower.Contains("may increase"))
                                        {
                                            severity = "Moderate";
                                        }
                                        else
                                        {
                                            severity = "None";
                                        }
                                    }
                                    else
                                    {
                                        var sevLower = severity.ToLower();
                                        if (sevLower == "high" || sevLower == "major" || sevLower == "severe") severity = "High";
                                        else if (sevLower == "moderate") severity = "Moderate";
                                        else severity = "None";
                                    }
                                    
                                    var drug1Name = "";
                                    var drug1Cui = "";
                                    var drug2Name = "";
                                    var drug2Cui = "";

                                    if (pair.TryGetProperty("interactionConcept", out var concepts) && concepts.ValueKind == JsonValueKind.Array && concepts.GetArrayLength() >= 2)
                                    {
                                        var concept1 = concepts[0];
                                        if (concept1.TryGetProperty("minConceptItem", out var minItem1))
                                        {
                                            drug1Name = minItem1.TryGetProperty("name", out var n1) ? n1.GetString() ?? "" : "";
                                            drug1Cui = minItem1.TryGetProperty("rxcui", out var c1) ? c1.GetString() ?? "" : "";
                                        }

                                        var concept2 = concepts[1];
                                        if (concept2.TryGetProperty("minConceptItem", out var minItem2))
                                        {
                                            drug2Name = minItem2.TryGetProperty("name", out var n2) ? n2.GetString() ?? "" : "";
                                            drug2Cui = minItem2.TryGetProperty("rxcui", out var c2) ? c2.GetString() ?? "" : "";
                                        }
                                    }

                                    results.Add(new DrugInteractionResult
                                    {
                                        Drug1Name = drug1Name,
                                        Drug1RxCui = drug1Cui,
                                        Drug2Name = drug2Name,
                                        Drug2RxCui = drug2Cui,
                                        Description = description,
                                        Severity = severity,
                                        SourceName = sourceName
                                    });
                                }
                            }
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking drug interactions for RxCUIs {RxCuis}", string.Join(",", rxcuis));
        }

        return results;
    }
}
