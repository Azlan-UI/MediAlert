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

public interface IPubChemService
{
    Task<PubChemDrugInfo?> GetChemicalInfoAsync(string drugName, CancellationToken cancellationToken = default);
}

public class PubChemDrugInfo
{
    public string ChemicalName { get; set; } = string.Empty;
    public string MolecularFormula { get; set; } = string.Empty;
    public string IUPACName { get; set; } = string.Empty;
    public string CasNumber { get; set; } = string.Empty;
    public List<string> Synonyms { get; set; } = [];
}

public class PubChemService : IPubChemService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<PubChemService> _logger;

    public PubChemService(HttpClient httpClient, ILogger<PubChemService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<PubChemDrugInfo?> GetChemicalInfoAsync(string drugName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(drugName)) return null;

        try
        {
            var propUrl = $"https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/name/{Uri.EscapeDataString(drugName)}/property/Title,MolecularFormula,IUPACName/JSON";
            var response = await _httpClient.GetAsync(propUrl, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
            if (doc == null) return null;

            var info = new PubChemDrugInfo();
            if (doc.RootElement.TryGetProperty("PropertyTable", out var table) && table.TryGetProperty("Properties", out var props) && props.ValueKind == JsonValueKind.Array && props.GetArrayLength() > 0)
            {
                var compound = props[0];
                info.ChemicalName = compound.TryGetProperty("Title", out var titleProp) ? titleProp.GetString() ?? "" : "";
                info.MolecularFormula = compound.TryGetProperty("MolecularFormula", out var formulaProp) ? formulaProp.GetString() ?? "" : "";
                info.IUPACName = compound.TryGetProperty("IUPACName", out var iupacProp) ? iupacProp.GetString() ?? "" : "";
            }

            var synUrl = $"https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/name/{Uri.EscapeDataString(drugName)}/synonyms/JSON";
            var synResponse = await _httpClient.GetAsync(synUrl, cancellationToken);
            if (synResponse.IsSuccessStatusCode)
            {
                var synDoc = await synResponse.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: cancellationToken);
                if (synDoc != null && synDoc.RootElement.TryGetProperty("InformationList", out var infoList) && infoList.TryGetProperty("Information", out var infoArr) && infoArr.ValueKind == JsonValueKind.Array && infoArr.GetArrayLength() > 0)
                {
                    var synList = new List<string>();
                    var element = infoArr[0];
                    if (element.TryGetProperty("Synonym", out var synonyms) && synonyms.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var syn in synonyms.EnumerateArray())
                        {
                            var s = syn.GetString();
                            if (string.IsNullOrEmpty(s)) continue;

                            synList.Add(s);

                            if (string.IsNullOrEmpty(info.CasNumber) && System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d{2,7}-\d{2}-\d$"))
                            {
                                info.CasNumber = s;
                            }
                        }
                    }
                    info.Synonyms = synList.Take(10).ToList();
                }
            }

            return info;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting PubChem data for {Name}", drugName);
        }

        return null;
    }
}
