namespace MediAlert.DTOs.Compliance;

public sealed class DailyMedicationSummary
{
	public string DrugName { get; set; } = string.Empty;

	public int TotalScheduled { get; set; }

	public int Taken { get; set; }

	public int Missed { get; set; }

	public int Delayed { get; set; }

	public int Skipped { get; set; }
}
