namespace MediAlert.DTOs.OpenFda;

public sealed class OpenFdaDrugSearchItem
{
    public string? LabelId { get; set; }
    public string? SetId { get; set; }
    public string? EffectiveTime { get; set; }
    public List<string> BrandNames { get; set; } = [];
    public List<string> GenericNames { get; set; } = [];
    public List<string> ManufacturerNames { get; set; } = [];
    public List<string> ProductTypes { get; set; } = [];
    public List<string> Routes { get; set; } = [];
    public List<string> SubstanceNames { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public List<string> BoxedWarnings { get; set; } = [];
    public List<string> Contraindications { get; set; } = [];
    public List<string> DrugInteractions { get; set; } = [];

    // Expanded properties for full safety report
    public List<string> ActiveIngredients { get; set; } = [];
    public List<string> Ndcs { get; set; } = [];
    public List<string> DosageForms { get; set; } = [];
    public List<string> PurposeAndIndications { get; set; } = [];
    public List<string> DosageAndAdministration { get; set; } = [];
    public List<string> AdverseReactions { get; set; } = [];
    public string AdverseEventsCount { get; set; } = "None reported";
    public List<string> PregnancyInformation { get; set; } = [];
    public List<string> StorageInstructions { get; set; } = [];
    public string Recalls { get; set; } = "No active recalls registered.";
    public List<string> ProductPackaging { get; set; } = [];
    public List<string> ProductStrength { get; set; } = [];
    public List<string> InactiveIngredients { get; set; } = [];
    public List<string> PharmClasses { get; set; } = [];
    public List<string> SafetyChanges { get; set; } = [];
    public List<string> ApprovalRegulatory { get; set; } = [];
}
