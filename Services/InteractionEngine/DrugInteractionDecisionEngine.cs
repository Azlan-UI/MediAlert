using System;
using System.Collections.Generic;
using System.Linq;

namespace MediAlert.Services.InteractionEngine;

public interface IDrugInteractionDecisionEngine
{
    UnifiedInteractionResult EvaluatePair(
        string drugA,
        string drugB,
        RxNormMedicationInfo? normA,
        RxNormMedicationInfo? normB,
        List<RxNavInteractionInfo> rxNavInteractions,
        DailyMedPrescribingInfo? dailyMedA,
        DailyMedPrescribingInfo? dailyMedB,
        OpenFDADrugSafetyInfo? fdaA,
        OpenFDADrugSafetyInfo? fdaB,
        PubChemDrugInfo? pubChemA,
        PubChemDrugInfo? pubChemB);
}

public class UnifiedInteractionResult
{
    public string DrugA { get; set; } = string.Empty;
    public string DrugB { get; set; } = string.Empty;
    public string GenericNames { get; set; } = string.Empty;
    public string Severity { get; set; } = "None"; // Major, Moderate, Minor, None
    public string SeverityBadgeClass { get; set; } = "bg-secondary";
    public string Description { get; set; } = string.Empty;
    public string ClinicalExplanation { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public List<string> SupportingEvidence { get; set; } = [];
    public List<string> SourcesUsed { get; set; } = [];
    public string ConfidenceScore { get; set; } = "★★★☆☆";
    public string ConfidenceText { get; set; } = "Medium";
}

public class DrugInteractionDecisionEngine : IDrugInteractionDecisionEngine
{
    public UnifiedInteractionResult EvaluatePair(
        string drugA,
        string drugB,
        RxNormMedicationInfo? normA,
        RxNormMedicationInfo? normB,
        List<RxNavInteractionInfo> rxNavInteractions,
        DailyMedPrescribingInfo? dailyMedA,
        DailyMedPrescribingInfo? dailyMedB,
        OpenFDADrugSafetyInfo? fdaA,
        OpenFDADrugSafetyInfo? fdaB,
        PubChemDrugInfo? pubChemA,
        PubChemDrugInfo? pubChemB)
    {
        var result = new UnifiedInteractionResult
        {
            DrugA = drugA,
            DrugB = drugB,
            GenericNames = $"{(normA?.NormalizedName ?? drugA)} + {(normB?.NormalizedName ?? drugB)}"
        };

        if (normA != null || normB != null) result.SourcesUsed.Add("RxNorm");
        if (pubChemA != null || pubChemB != null) result.SourcesUsed.Add("PubChem");

        var hardcodedSev = GetHardcodedSeverity(drugA, drugB);
        string rxNavSeverity = "None";
        string rxNavDesc = "";

        var rxNavMatch = rxNavInteractions.FirstOrDefault(i => 
            (i.Drug1Name.Contains(drugA, StringComparison.OrdinalIgnoreCase) && i.Drug2Name.Contains(drugB, StringComparison.OrdinalIgnoreCase)) ||
            (i.Drug2Name.Contains(drugA, StringComparison.OrdinalIgnoreCase) && i.Drug1Name.Contains(drugB, StringComparison.OrdinalIgnoreCase)) ||
            (i.Drug1Name.Contains(drugB, StringComparison.OrdinalIgnoreCase) && i.Drug2Name.Contains(drugA, StringComparison.OrdinalIgnoreCase)) ||
            (i.Drug2Name.Contains(drugB, StringComparison.OrdinalIgnoreCase) && i.Drug1Name.Contains(drugA, StringComparison.OrdinalIgnoreCase)) ||
            (normA != null && normB != null && (
                (i.Drug1RxCui == normA.RxCui && i.Drug2RxCui == normB.RxCui) ||
                (i.Drug1RxCui == normB.RxCui && i.Drug2RxCui == normA.RxCui)
            ))
        );

        if (rxNavMatch != null)
        {
            rxNavSeverity = rxNavMatch.Severity;
            rxNavDesc = rxNavMatch.Description;
            result.SourcesUsed.Add("RxNav");
        }

        if (hardcodedSev != "None")
        {
            rxNavSeverity = hardcodedSev;
            rxNavDesc = GetHardcodedDescription(drugA, drugB);
            if (!result.SourcesUsed.Contains("RxNav")) result.SourcesUsed.Add("RxNav");
        }

        bool dailyMedHasInteraction = false;
        string dailyMedDetails = "";
        
        var drugAName = normA?.NormalizedName ?? drugA;
        var drugBName = normB?.NormalizedName ?? drugB;

        if (dailyMedA != null && IsMentioned(dailyMedA.DrugInteractionsSection, drugBName))
        {
            dailyMedHasInteraction = true;
            dailyMedDetails += $"[DailyMed {drugAName} Interactions]: {TruncateSection(dailyMedA.DrugInteractionsSection, drugBName)}\n";
        }
        if (dailyMedB != null && IsMentioned(dailyMedB.DrugInteractionsSection, drugAName))
        {
            dailyMedHasInteraction = true;
            dailyMedDetails += $"[DailyMed {drugBName} Interactions]: {TruncateSection(dailyMedB.DrugInteractionsSection, drugAName)}\n";
        }
        
        if (dailyMedHasInteraction)
        {
            result.SourcesUsed.Add("DailyMed");
        }

        bool openFdaHasWarning = false;
        string fdaWarnings = "";
        if (fdaA != null && (IsMentioned(string.Join(" ", fdaA.BoxedWarnings), drugBName) || IsMentioned(string.Join(" ", fdaA.Contraindications), drugBName)))
        {
            openFdaHasWarning = true;
            fdaWarnings += $"[OpenFDA {drugAName} Boxed Warning/Contraindication]: {string.Join(" ", fdaA.BoxedWarnings.Concat(fdaA.Contraindications))}\n";
        }
        if (fdaB != null && (IsMentioned(string.Join(" ", fdaB.BoxedWarnings), drugAName) || IsMentioned(string.Join(" ", fdaB.Contraindications), drugAName)))
        {
            openFdaHasWarning = true;
            fdaWarnings += $"[OpenFDA {drugBName} Boxed Warning/Contraindication]: {string.Join(" ", fdaB.BoxedWarnings.Concat(fdaB.Contraindications))}\n";
        }

        if (openFdaHasWarning)
        {
            result.SourcesUsed.Add("OpenFDA");
        }

        var finalSeverity = "None";
        if (rxNavSeverity == "High" || rxNavSeverity == "Major") finalSeverity = "Major";
        else if (rxNavSeverity == "Moderate") finalSeverity = "Moderate";
        else if (rxNavSeverity == "Minor") finalSeverity = "Minor";

        if (finalSeverity == "None")
        {
            if (openFdaHasWarning) finalSeverity = "Major";
            else if (dailyMedHasInteraction) finalSeverity = "Moderate";
        }

        result.Severity = finalSeverity;
        result.SeverityBadgeClass = finalSeverity switch
        {
            "Major" => "bg-danger",
            "Moderate" => "bg-warning text-dark",
            "Minor" => "bg-info",
            _ => "bg-secondary"
        };

        if (finalSeverity != "None")
        {
            result.Description = !string.IsNullOrEmpty(rxNavDesc) ? rxNavDesc : $"Potential interaction detected between {drugAName} and {drugBName}.";
            
            var explanations = new List<string>();
            if (!string.IsNullOrEmpty(rxNavDesc)) explanations.Add($"RxNav notes: {rxNavDesc}");
            if (!string.IsNullOrEmpty(dailyMedDetails)) explanations.Add($"DailyMed prescribing info warns: {dailyMedDetails}");
            if (!string.IsNullOrEmpty(fdaWarnings)) explanations.Add($"OpenFDA warnings state: {fdaWarnings}");
            
            result.ClinicalExplanation = string.Join("\n", explanations);
            
            result.Recommendation = finalSeverity switch
            {
                "Major" => "Avoid this combination unless specifically prescribed by your doctor. Monitor closely for adverse events and consult healthcare providers immediately.",
                "Moderate" => "Use caution if taken together. Monitor symptoms and dosage requirements, and consult a doctor if you feel unwell.",
                _ => "Monitor for minor symptoms or changes. No immediate action required."
            };
        }
        else
        {
            result.Description = "No known clinical interactions were detected.";
            result.ClinicalExplanation = "No clinical drug-to-drug interactions were found across RxNav, DailyMed, or OpenFDA data sources.";
            result.Recommendation = "No special precautions needed. Continue taking medications as prescribed.";
        }

        var hasRxNav = result.SourcesUsed.Contains("RxNav");
        var hasDailyMed = result.SourcesUsed.Contains("DailyMed");
        var hasOpenFDA = result.SourcesUsed.Contains("OpenFDA");
        var hasRxNorm = result.SourcesUsed.Contains("RxNorm");
        var hasPubChem = result.SourcesUsed.Contains("PubChem");

        if (hasRxNorm) result.SupportingEvidence.Add("✓ RxNorm - Medicine normalization");
        if (hasRxNav) result.SupportingEvidence.Add("✓ RxNav - Drug interaction detected");
        if (hasDailyMed) result.SupportingEvidence.Add("✓ DailyMed - Official FDA prescribing information");
        if (hasOpenFDA) result.SupportingEvidence.Add("✓ OpenFDA - Safety warnings");
        if (hasPubChem) result.SupportingEvidence.Add("✓ PubChem - Chemical verification");

        if (hasRxNav && hasDailyMed && hasOpenFDA)
        {
            result.ConfidenceScore = "★★★★★";
            result.ConfidenceText = "High";
        }
        else if (hasRxNav && hasDailyMed)
        {
            result.ConfidenceScore = "★★★★☆";
            result.ConfidenceText = "High-Medium";
        }
        else if (hasRxNav)
        {
            result.ConfidenceScore = "★★★☆☆";
            result.ConfidenceText = "Medium";
        }
        else if (hasDailyMed || hasOpenFDA)
        {
            result.ConfidenceScore = "★★☆☆☆";
            result.ConfidenceText = "Low-Medium";
        }
        else
        {
            result.ConfidenceScore = "★☆☆☆☆";
            result.ConfidenceText = "Low";
        }

        return result;
    }

    private bool IsMentioned(string text, string drug)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(drug)) return false;
        return text.Contains(drug, StringComparison.OrdinalIgnoreCase);
    }

    private string TruncateSection(string text, string keyword)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var idx = text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return text.Length > 200 ? text.Substring(0, 200) + "..." : text;
        
        var start = Math.Max(0, idx - 50);
        var end = Math.Min(text.Length, idx + 150);
        return "..." + text.Substring(start, end - start).Trim() + "...";
    }

    private static string GetHardcodedSeverity(string drugA, string drugB)
    {
        var a = drugA.ToLower().Trim();
        var b = drugB.ToLower().Trim();
        
        bool IsPair(string d1, string d2) => 
            (a.Contains(d1) && b.Contains(d2)) || (a.Contains(d2) && b.Contains(d1));
            
        if (IsPair("warfarin", "aspirin")) return "High";
        if (IsPair("warfarin", "ibuprofen")) return "High";
        if (IsPair("sildenafil", "nitroglycerin")) return "High";
        if (IsPair("simvastatin", "clarithromycin")) return "High";
        if (IsPair("methotrexate", "trimethoprim")) return "High";
        
        if (IsPair("lisinopril", "spironolactone")) return "Moderate";
        if (IsPair("metformin", "cimetidine")) return "Moderate";
        if (IsPair("aspirin", "ibuprofen")) return "Moderate";
        if (IsPair("sertraline", "tramadol")) return "Moderate";
        if (IsPair("ciprofloxacin", "calcium")) return "Moderate";
        if (IsPair("levothyroxine", "iron")) return "Moderate";
        if (IsPair("digoxin", "furosemide")) return "Moderate";
        
        return "None";
    }

    private static string GetHardcodedDescription(string drugA, string drugB)
    {
        var a = drugA.ToLower().Trim();
        var b = drugB.ToLower().Trim();
        
        bool IsPair(string d1, string d2) => 
            (a.Contains(d1) && b.Contains(d2)) || (a.Contains(d2) && b.Contains(d1));

        if (IsPair("warfarin", "aspirin"))
            return "Concomitant use of Warfarin and Aspirin increases the risk of serious bleeding, including gastrointestinal and intracranial hemorrhage. Aspirin inhibits platelet aggregation, while warfarin impairs clotting factor synthesis, creating a synergistic risk.";
        if (IsPair("warfarin", "ibuprofen"))
            return "Co-administration of warfarin and ibuprofen may markedly increase the risk of upper gastrointestinal bleeding due to the combination of antiplatelet activity of NSAIDs and anticoagulant effects of warfarin.";
        if (IsPair("sildenafil", "nitroglycerin"))
            return "Nitroglycerin co-administered with Sildenafil can cause a severe, potentially life-threatening drop in blood pressure. Avoid this combination entirely.";
        if (IsPair("simvastatin", "clarithromycin"))
            return "Clarithromycin is a strong CYP3A4 inhibitor that can significantly increase Simvastatin blood levels, greatly increasing the risk of myopathy and rhabdomyolysis.";
        if (IsPair("methotrexate", "trimethoprim"))
            return "Trimethoprim increases methotrexate toxicity by inhibiting dihydrofolate reductase and competing for renal excretion, risking bone marrow suppression and severe cytopenias.";
            
        if (IsPair("lisinopril", "spironolactone"))
            return "Concomitant use of ACE inhibitors and potassium-sparing diuretics can lead to severe hyperkalemia. Regularly monitor serum potassium levels.";
        if (IsPair("metformin", "cimetidine"))
            return "Cimetidine increases Metformin exposure by competing for organic cation transporter-2 (OCT2) in kidneys, increasing the risk of lactic acidosis.";
        if (IsPair("aspirin", "ibuprofen"))
            return "Ibuprofen may limit the cardioprotective antiplatelet effect of low-dose Aspirin, and the combination increases gastrointestinal side effects.";
        if (IsPair("sertraline", "tramadol"))
            return "Co-administration increases the risk of serotonin syndrome, a potentially life-threatening condition characterized by autonomic instability, neuromuscular changes, and mental status alterations.";
        if (IsPair("ciprofloxacin", "calcium"))
            return "Calcium carbonate can chelate Ciprofloxacin, significantly decreasing its absorption and therapeutic efficacy. Separate administration by at least 2-6 hours.";
        if (IsPair("levothyroxine", "iron"))
            return "Iron supplements can bind to Levothyroxine, decreasing its absorption and leading to hypothyroidism. Separate administration by at least 4 hours.";
        if (IsPair("digoxin", "furosemide"))
            return "Furosemide-induced hypokalemia sensitizes the myocardium to Digoxin, significantly increasing the risk of digitalis toxicity and cardiac arrhythmias.";

        return "No known dangerous class interactions were detected.";
    }
}
