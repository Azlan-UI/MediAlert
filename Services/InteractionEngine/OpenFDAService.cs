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

public interface IOpenFDAService
{
    Task<OpenFDADrugSafetyInfo?> GetSafetyInfoAsync(string genericOrBrandName, CancellationToken cancellationToken = default);
}

public class OpenFDADrugSafetyInfo
{
    public List<string> BoxedWarnings { get; set; } = [];
    public List<string> Contraindications { get; set; } = [];
    public List<string> AdverseReactions { get; set; } = [];
    public List<string> WarningsAndPrecautions { get; set; } = [];
    public List<string> DrugInteractions { get; set; } = [];
}

public class OpenFDAService : IOpenFDAService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OpenFDAService> _logger;

    public OpenFDAService(HttpClient httpClient, ILogger<OpenFDAService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<OpenFDADrugSafetyInfo?> GetSafetyInfoAsync(string genericOrBrandName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(genericOrBrandName)) return null;

        try
        {
            var searchName = genericOrBrandName.Replace("-", " ").Trim();
            var url = $"https://api.fda.gov/drug/label.json?search=(openfda.brand_name:\"{Uri.EscapeDataString(searchName)}\"+openfda.generic_name:\"{Uri.EscapeDataString(searchName)}\")&limit=1";
            
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                url = $"https://api.fda.gov/drug/label.json?search=search_area:\"{Uri.EscapeDataString(searchName)}\"&limit=1";
                response = await _httpClient.GetAsync(url, cancellationToken);
                if (!response.IsSuccessStatusCode) return null;
            }

            var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (doc == null) return null;

            if (doc.RootElement.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array && results.GetArrayLength() > 0)
            {
                var label = results[0];
                var info = new OpenFDADrugSafetyInfo();

                info.BoxedWarnings = GetStringListProperty(label, "boxed_warning");
                info.Contraindications = GetStringListProperty(label, "contraindications");
                info.AdverseReactions = GetStringListProperty(label, "adverse_reactions");
                info.WarningsAndPrecautions = GetStringListProperty(label, "warnings_and_precautions");
                info.DrugInteractions = GetStringListProperty(label, "drug_interactions");

                return info;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting OpenFDA safety details for {Name}", genericOrBrandName);
        }

        return null;
    }

    private List<string> GetStringListProperty(JsonElement element, string propName)
    {
        var list = new List<string>();
        if (element.TryGetProperty(propName, out var prop))
        {
            if (prop.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in prop.EnumerateArray())
                {
                    var val = item.GetString();
                    if (!string.IsNullOrEmpty(val)) list.Add(val);
                }
            }
            else if (prop.ValueKind == JsonValueKind.String)
            {
                var val = prop.GetString();
                if (!string.IsNullOrEmpty(val)) list.Add(val);
            }
        }
        return list;
    }
}
