using System;
using System.Collections.Generic;

namespace MediAlert.DTOs.Compliance;

public sealed class ComplianceReportResponse
{
	public Guid? ComplianceReportId { get; set; }

	public Guid PatientId { get; set; }

	public DateOnly PeriodStartDate { get; set; }

	public DateOnly PeriodEndDate { get; set; }

	public int TotalScheduledDoses { get; set; }

	public int TotalScheduledDosesToDate { get; set; }

	public int TakenDoses { get; set; }

	public int SkippedDoses { get; set; }

	public int MissedDoses { get; set; }

	public int DelayedDoses { get; set; }

	public decimal OverallCompliancePercentage { get; set; }

	public string? Recommendations { get; set; }

	public DateTime GeneratedAt { get; set; }

	public List<MedicationComplianceSummaryResponse> MedicationSummaries { get; set; } = new List<MedicationComplianceSummaryResponse>();

	public List<MedicationSafetySummaryResponse> OpenFdaSafetySummaries { get; set; } = new List<MedicationSafetySummaryResponse>();

	public List<DailyTrendResponse> Trends { get; set; } = new List<DailyTrendResponse>();

	public List<DailyComplianceDetail> DailyDetails { get; set; } = new List<DailyComplianceDetail>();

	public List<SavedInteractionReportResponse> SavedInteractionReports { get; set; } = new List<SavedInteractionReportResponse>();

	public List<UnmarkedDoseResponse> UnmarkedDoses { get; set; } = new List<UnmarkedDoseResponse>();
}

public sealed class UnmarkedDoseResponse
{
	public Guid MedicationId { get; set; }
	public string MedicationName { get; set; } = string.Empty;
	public string DosageStrength { get; set; } = string.Empty;
	public DateOnly ScheduledDate { get; set; }
	public TimeOnly ScheduledTime { get; set; }
}
