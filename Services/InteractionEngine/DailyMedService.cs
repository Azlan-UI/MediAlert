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

public interface IDailyMedService
{
    Task<DailyMedPrescribingInfo?> GetPrescribingInfoAsync(string rxcui, CancellationToken cancellationToken = default);
}

public class DailyMedPrescribingInfo
{
    public string SplSetId { get; set; } = string.Empty;
    public string DrugInteractionsSection { get; set; } = string.Empty;
    public string ContraindicationsSection { get; set; } = string.Empty;
    public string WarningsSection { get; set; } = string.Empty;
    public string PrecautionsSection { get; set; } = string.Empty;
}

public class DailyMedService : IDailyMedService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<DailyMedService> _logger;

    public DailyMedService(HttpClient httpClient, ILogger<DailyMedService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<DailyMedPrescribingInfo?> GetPrescribingInfoAsync(string rxcui, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rxcui)) return null;

        try
        {
            var splUrl = $"https://dailymed.nlm.nih.gov/dailymed/services/v2/rxcuis/{rxcui}/spls.json";
            var response = await _httpClient.GetAsync(splUrl, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (doc == null) return null;

            string? setId = null;
            if (doc.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("spls", out var spls) && spls.ValueKind == JsonValueKind.Array && spls.GetArrayLength() > 0)
            {
                setId = spls[0].TryGetProperty("setid", out var idProp) ? idProp.GetString() : null;
            }

            if (string.IsNullOrEmpty(setId)) return null;

            var info = new DailyMedPrescribingInfo { SplSetId = setId };

            info.DrugInteractionsSection = await FetchSectionTextAsync(setId, "34073-7", cancellationToken);
            info.ContraindicationsSection = await FetchSectionTextAsync(setId, "34070-3", cancellationToken);
            info.WarningsSection = await FetchSectionTextAsync(setId, "34071-1", cancellationToken);
            info.PrecautionsSection = await FetchSectionTextAsync(setId, "34072-9", cancellationToken);

            return info;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting DailyMed prescribing info for RxCUI {RxCui}", rxcui);
        }

        return null;
    }

    private async Task<string> FetchSectionTextAsync(string setId, string code, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://dailymed.nlm.nih.gov/dailymed/services/v2/spls/{setId}/sections.json?section_code={code}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return string.Empty;

            var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (doc != null && doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
            {
                var textList = new List<string>();
                foreach (var section in data.EnumerateArray())
                {
                    var text = section.TryGetProperty("text", out var textProp) ? textProp.GetString() ?? "" : "";
                    if (!string.IsNullOrEmpty(text))
                    {
                        textList.Add(text);
                    }
                }
                return string.Join("\n", textList);
            }
        }
        catch {}
        return string.Empty;
    }
}
