using System;

namespace MediAlert.DTOs.Compliance;

public sealed class SavedInteractionReportResponse
{
	public Guid ReportId { get; set; }

	public string QueryDrugName { get; set; } = string.Empty;

	public string ExistingDrugNames { get; set; } = string.Empty;

	public string SeverityLevel { get; set; } = string.Empty;

	public string ExplanationText { get; set; } = string.Empty;

	public DateTime GeneratedAt { get; set; }
}
