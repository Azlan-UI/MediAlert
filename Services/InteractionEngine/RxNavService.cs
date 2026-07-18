using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MediAlert.Services.InteractionEngine;

public interface IRxNavService
{
    Task<List<RxNavInteractionInfo>> CheckInteractionsAsync(List<string> rxcuis, CancellationToken cancellationToken = default);
}

public class RxNavInteractionInfo
{
    public string Drug1Name { get; set; } = string.Empty;
    public string Drug1RxCui { get; set; } = string.Empty;
    public string Drug2Name { get; set; } = string.Empty;
    public string Drug2RxCui { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Severity { get; set; } = "None"; // High, Moderate, Minor, None
    public string SourceName { get; set; } = string.Empty;
}

public class RxNavService : IRxNavService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<RxNavService> _logger;

    public RxNavService(HttpClient httpClient, ILogger<RxNavService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<List<RxNavInteractionInfo>> CheckInteractionsAsync(List<string> rxcuis, CancellationToken cancellationToken = default)
    {
        var results = new List<RxNavInteractionInfo>();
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
                                        else if (descLower.Contains("minor") || descLower.Contains("low") || descLower.Contains("mild"))
                                        {
                                            severity = "Minor";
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
                                        else if (sevLower == "minor" || sevLower == "low") severity = "Minor";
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

                                    results.Add(new RxNavInteractionInfo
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
