using System;
using System.Collections.Generic;

namespace MediAlert.DTOs.Compliance;

public sealed class DailyComplianceDetail
{
	public DateOnly Date { get; set; }

	public List<DailyMedicationSummary> MedicationDetails { get; set; } = new List<DailyMedicationSummary>();
}
