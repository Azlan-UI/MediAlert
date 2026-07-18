using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace MediAlert.Services.InteractionEngine;

public interface IRxNormService
{
    Task<RxNormMedicationInfo?> NormalizeMedicineAsync(string drugName, CancellationToken cancellationToken = default);
}

public class RxNormMedicationInfo
{
    public string OriginalName { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public string RxCui { get; set; } = string.Empty;
    public List<string> ActiveIngredients { get; set; } = [];
    public bool IsCombination { get; set; }
    public List<string> Synonyms { get; set; } = [];
}

public class RxNormService : IRxNormService
{
    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private readonly ILogger<RxNormService> _logger;

    public RxNormService(HttpClient httpClient, IMemoryCache cache, ILogger<RxNormService> logger)
    {
        _httpClient = httpClient;
        _cache = cache;
        _logger = logger;
    }

    public async Task<RxNormMedicationInfo?> NormalizeMedicineAsync(string drugName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(drugName)) return null;

        var cacheKey = $"RxNorm_{drugName.Trim().ToLower()}";
        if (_cache.TryGetValue<RxNormMedicationInfo>(cacheKey, out var cachedInfo))
        {
            return cachedInfo;
        }

        try
        {
            var rxcui = await ResolveToRxCuiAsync(drugName, cancellationToken);
            if (string.IsNullOrEmpty(rxcui)) return null;

            var info = new RxNormMedicationInfo
            {
                OriginalName = drugName,
                RxCui = rxcui
            };

            await PopulateMedicationDetailsAsync(info, cancellationToken);

            _cache.Set(cacheKey, info, TimeSpan.FromHours(2));
            return info;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error normalizing drug name: {DrugName}", drugName);
            return null;
        }
    }

    private async Task<string?> ResolveToRxCuiAsync(string name, CancellationToken cancellationToken)
    {
        var cui = await GetRxCuiDirectAsync(name, cancellationToken);
        if (!string.IsNullOrEmpty(cui)) return cui;

        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/spellingsuggestions.json?name={Uri.EscapeDataString(name)}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (doc != null && doc.RootElement.TryGetProperty("suggestionGroup", out var group))
                {
                    if (group.TryGetProperty("suggestionList", out var list) && list.TryGetProperty("suggestion", out var suggestions) && suggestions.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var sug in suggestions.EnumerateArray())
                        {
                            var sugName = sug.GetString();
                            if (!string.IsNullOrEmpty(sugName))
                            {
                                var sugCui = await GetRxCuiDirectAsync(sugName, cancellationToken);
                                if (!string.IsNullOrEmpty(sugCui)) return sugCui;
                            }
                        }
                    }
                }
            }
        }
        catch {}

        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/approximateTerm.json?term={Uri.EscapeDataString(name)}&maxEntries=3";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (doc != null && doc.RootElement.TryGetProperty("approximateGroup", out var group))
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
        catch {}

        return null;
    }

    private async Task<string?> GetRxCuiDirectAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/rxcui.json?name={Uri.EscapeDataString(name)}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (doc != null && doc.RootElement.TryGetProperty("idGroup", out var idGroup))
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

    private async Task PopulateMedicationDetailsAsync(RxNormMedicationInfo info, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/rxcui/{info.RxCui}/allrelated.json";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (doc != null && doc.RootElement.TryGetProperty("allRelatedGroup", out var relatedGroup))
                {
                    if (relatedGroup.TryGetProperty("conceptGroup", out var conceptGroup) && conceptGroup.ValueKind == JsonValueKind.Array)
                    {
                        var ingredients = new List<string>();
                        var displayNames = new List<string>();

                        foreach (var group in conceptGroup.EnumerateArray())
                        {
                            var tty = group.TryGetProperty("tty", out var ttyProp) ? ttyProp.GetString() ?? "" : "";
                            
                            if (group.TryGetProperty("conceptProperties", out var props) && props.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var prop in props.EnumerateArray())
                                {
                                    var name = prop.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? "" : "";
                                    if (string.IsNullOrEmpty(name)) continue;

                                    if (tty == "IN" || tty == "PIN" || tty == "MIN")
                                    {
                                        if (!ingredients.Contains(name, StringComparer.OrdinalIgnoreCase))
                                            ingredients.Add(name);
                                    }
                                    
                                    if (tty == "SCD" || tty == "SGP" || tty == "IN")
                                    {
                                        if (!displayNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                                            displayNames.Add(name);
                                    }
                                }
                            }
                        }

                        info.ActiveIngredients = ingredients;
                        info.IsCombination = ingredients.Count > 1;
                        
                        if (displayNames.Count > 0)
                        {
                            info.NormalizedName = displayNames.OrderBy(d => d.Length).First();
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching details from allrelated for RxCUI {RxCui}", info.RxCui);
        }

        if (string.IsNullOrEmpty(info.NormalizedName))
        {
            info.NormalizedName = info.OriginalName;
        }

        try
        {
            var url = $"https://rxnav.nlm.nih.gov/REST/rxcui/{info.RxCui}/property.json?propName=RxNorm%20Synonym";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (doc != null && doc.RootElement.TryGetProperty("propConceptGroup", out var group))
                {
                    if (group.TryGetProperty("propConcept", out var props) && props.ValueKind == JsonValueKind.Array)
                    {
                        var synonyms = new List<string>();
                        foreach (var prop in props.EnumerateArray())
                        {
                            var syn = prop.TryGetProperty("propValue", out var val) ? val.GetString() ?? "" : "";
                            if (!string.IsNullOrEmpty(syn) && !synonyms.Contains(syn, StringComparer.OrdinalIgnoreCase))
                            {
                                synonyms.Add(syn);
                            }
                        }
                        info.Synonyms = synonyms;
                    }
                }
            }
        }
        catch {}
    }
}
