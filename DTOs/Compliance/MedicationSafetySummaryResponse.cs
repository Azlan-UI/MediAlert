using System;
using System.Collections.Generic;

namespace MediAlert.DTOs.Compliance;

public sealed class MedicationSafetySummaryResponse
{
	public Guid MedicationId { get; set; }

	public string DrugName { get; set; } = string.Empty;

	public bool RetrievedFromOpenFda { get; set; }

	public string? ErrorMessage { get; set; }

	public List<string> BrandNames { get; set; } = new List<string>();

	public List<string> GenericNames { get; set; } = new List<string>();

	public List<string> Warnings { get; set; } = new List<string>();

	public List<string> BoxedWarnings { get; set; } = new List<string>();

	public List<string> Contraindications { get; set; } = new List<string>();

	public List<string> DrugInteractions { get; set; } = new List<string>();
}
