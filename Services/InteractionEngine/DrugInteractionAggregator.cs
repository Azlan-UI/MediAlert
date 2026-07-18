using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace MediAlert.Services.InteractionEngine;

public interface IDrugInteractionAggregator
{
    Task<List<UnifiedInteractionResult>> CheckAllInteractionsAsync(List<string> drugNames, CancellationToken cancellationToken = default);
}

public class DrugInteractionAggregator : IDrugInteractionAggregator
{
    private readonly IRxNormService _rxNormService;
    private readonly IRxNavService _rxNavService;
    private readonly IDailyMedService _dailyMedService;
    private readonly IOpenFDAService _openFDAService;
    private readonly IPubChemService _pubChemService;
    private readonly IDrugInteractionDecisionEngine _decisionEngine;
    private readonly ILogger<DrugInteractionAggregator> _logger;

    public DrugInteractionAggregator(
        IRxNormService rxNormService,
        IRxNavService rxNavService,
        IDailyMedService dailyMedService,
        IOpenFDAService openFDAService,
        IPubChemService pubChemService,
        IDrugInteractionDecisionEngine decisionEngine,
        ILogger<DrugInteractionAggregator> logger)
    {
        _rxNormService = rxNormService;
        _rxNavService = rxNavService;
        _dailyMedService = dailyMedService;
        _openFDAService = openFDAService;
        _pubChemService = pubChemService;
        _decisionEngine = decisionEngine;
        _logger = logger;
    }

    public async Task<List<UnifiedInteractionResult>> CheckAllInteractionsAsync(List<string> drugNames, CancellationToken cancellationToken = default)
    {
        var results = new List<UnifiedInteractionResult>();
        if (drugNames == null || drugNames.Count < 1) return results;

        var normalizedDrugs = new Dictionary<string, RxNormMedicationInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var drug in drugNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var norm = await _rxNormService.NormalizeMedicineAsync(drug, cancellationToken);
                if (norm != null)
                {
                    normalizedDrugs[drug] = norm;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to normalize medication: {Drug}", drug);
            }
        }

        var nameList = drugNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var pairs = new List<(string DrugA, string DrugB)>();
        for (int i = 0; i < nameList.Count; i++)
        {
            for (int j = i + 1; j < nameList.Count; j++)
            {
                pairs.Add((nameList[i], nameList[j]));
            }
        }

        var rxcuis = normalizedDrugs.Values.Select(v => v.RxCui).Distinct().ToList();
        var rxNavInteractions = new List<RxNavInteractionInfo>();
        if (rxcuis.Count >= 2)
        {
            try
            {
                rxNavInteractions = await _rxNavService.CheckInteractionsAsync(rxcuis, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to check RxNav interactions");
            }
        }

        var dailyMedInfos = new ConcurrentDictionary<string, DailyMedPrescribingInfo>(StringComparer.OrdinalIgnoreCase);
        var fdaInfos = new ConcurrentDictionary<string, OpenFDADrugSafetyInfo>(StringComparer.OrdinalIgnoreCase);
        var pubChemInfos = new ConcurrentDictionary<string, PubChemDrugInfo>(StringComparer.OrdinalIgnoreCase);

        var fetchTasks = normalizedDrugs.Select(async kvp =>
        {
            var origName = kvp.Key;
            var normInfo = kvp.Value;

            try
            {
                var dm = await _dailyMedService.GetPrescribingInfoAsync(normInfo.RxCui, cancellationToken);
                if (dm != null) dailyMedInfos[origName] = dm;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get DailyMed details for {Drug}", origName);
            }

            try
            {
                var fda = await _openFDAService.GetSafetyInfoAsync(normInfo.NormalizedName, cancellationToken);
                if (fda != null) fdaInfos[origName] = fda;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get OpenFDA details for {Drug}", origName);
            }

            try
            {
                var pc = await _pubChemService.GetChemicalInfoAsync(normInfo.NormalizedName, cancellationToken);
                if (pc != null) pubChemInfos[origName] = pc;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get PubChem details for {Drug}", origName);
            }
        });

        await Task.WhenAll(fetchTasks);

        foreach (var pair in pairs)
        {
            var normA = normalizedDrugs.ContainsKey(pair.DrugA) ? normalizedDrugs[pair.DrugA] : null;
            var normB = normalizedDrugs.ContainsKey(pair.DrugB) ? normalizedDrugs[pair.DrugB] : null;

            var dailyMedA = dailyMedInfos.ContainsKey(pair.DrugA) ? dailyMedInfos[pair.DrugA] : null;
            var dailyMedB = dailyMedInfos.ContainsKey(pair.DrugB) ? dailyMedInfos[pair.DrugB] : null;

            var fdaA = fdaInfos.ContainsKey(pair.DrugA) ? fdaInfos[pair.DrugA] : null;
            var fdaB = fdaInfos.ContainsKey(pair.DrugB) ? fdaInfos[pair.DrugB] : null;

            var pubChemA = pubChemInfos.ContainsKey(pair.DrugA) ? pubChemInfos[pair.DrugA] : null;
            var pubChemB = pubChemInfos.ContainsKey(pair.DrugB) ? pubChemInfos[pair.DrugB] : null;

            var unified = _decisionEngine.EvaluatePair(
                pair.DrugA,
                pair.DrugB,
                normA,
                normB,
                rxNavInteractions,
                dailyMedA,
                dailyMedB,
                fdaA,
                fdaB,
                pubChemA,
                pubChemB);

            results.Add(unified);
        }

        return results;
    }
}
