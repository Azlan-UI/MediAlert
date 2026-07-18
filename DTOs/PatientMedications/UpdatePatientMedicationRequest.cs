using System.ComponentModel.DataAnnotations;

namespace MediAlert.DTOs.PatientMedications;

public class UpdatePatientMedicationRequest
{
    [Required]
    [MaxLength(100)]
    public string DrugName { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string DosageStrength { get; set; } = string.Empty;

    [Required]
    public string DosageForm { get; set; } = string.Empty;

    [Range(1, 24)]
    public int FrequencyPerDay { get; set; }

    [Required]
    public string ScheduledTime { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    [MaxLength(100)]
    public string? PrescribingPhysician { get; set; }

    public string? PharmacyName { get; set; }

    public int CurrentStock { get; set; } = 0;

    /// <summary>
    /// The original drug name before this edit. If it differs from DrugName, 
    /// the backend will re-run the interaction report. Leave null when adding a new medicine.
    /// </summary>
    public string? OriginalDrugName { get; set; }
}
