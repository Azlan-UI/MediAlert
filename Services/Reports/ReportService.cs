using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediAlert.DTOs.Compliance;
using MediAlert.Models;
using MediAlert.Services.Reports.Interfaces;
using MediAlert.Services.Reports.Queries;
using MediAlert.Services.Reports.Statistics;

namespace MediAlert.Services.Reports;

public sealed class ReportService : IReportService
{
	private readonly IReportQueryLayer _queryLayer;

	private readonly IStatisticsEngine _statisticsEngine;

	public ReportService(IReportQueryLayer queryLayer, IStatisticsEngine statisticsEngine)
	{
		_queryLayer = queryLayer;
		_statisticsEngine = statisticsEngine;
	}

	public async Task<ReportServiceResult<ComplianceReportResponse>> GenerateMonthlyComplianceReportAsync(Guid patientId, int month, int year, bool includeInteractions = false, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (!(await _queryLayer.PatientExistsAsync(patientId, cancellationToken)))
		{
			return ReportServiceResult<ComplianceReportResponse>.Failure("patient_not_found", "Patient not found");
		}
		DateOnly startDate = new DateOnly(year, month, 1);
		DateOnly endDate = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
		List<IntakeLog> logs = await _queryLayer.GetIntakeLogsAsync(patientId, startDate, endDate, cancellationToken);
		List<Medication> medications = await _queryLayer.GetMedicationsAsync(patientId, cancellationToken);
		ComplianceReportResponse report = _statisticsEngine.CalculateCompliance(patientId, startDate, endDate, logs, medications);
		if (includeInteractions)
		{
			report.SavedInteractionReports = (await _queryLayer.GetSavedInteractionReportsAsync(patientId, startDate, endDate, cancellationToken)).Select((InteractionReport r) => new SavedInteractionReportResponse
			{
				ReportId = r.ReportId,
				QueryDrugName = r.QueryDrugName,
				ExistingDrugNames = r.ExistingDrugNames,
				SeverityLevel = r.SeverityLevel,
				ExplanationText = r.ExplanationText,
				GeneratedAt = r.GeneratedAt
			}).ToList();
		}
		return ReportServiceResult<ComplianceReportResponse>.Success(report);
	}

	public async Task<ReportServiceResult<ComplianceReportResponse>> GenerateWeeklyComplianceReportAsync(Guid patientId, int weekOffset, bool includeInteractions = false, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (!(await _queryLayer.PatientExistsAsync(patientId, cancellationToken)))
		{
			return ReportServiceResult<ComplianceReportResponse>.Failure("patient_not_found", "Patient not found");
		}
		DateOnly dateOnly = DateOnly.FromDateTime(DateTime.UtcNow);
		int num = (int)(7 + (dateOnly.DayOfWeek - 1)) % 7;
		DateOnly startOfWeek = dateOnly.AddDays(-num).AddDays(-7 * weekOffset);
		DateOnly endOfWeek = startOfWeek.AddDays(6);
		List<IntakeLog> logs = await _queryLayer.GetIntakeLogsAsync(patientId, startOfWeek, endOfWeek, cancellationToken);
		List<Medication> medications = await _queryLayer.GetMedicationsAsync(patientId, cancellationToken);
		ComplianceReportResponse report = _statisticsEngine.CalculateCompliance(patientId, startOfWeek, endOfWeek, logs, medications);
		if (includeInteractions)
		{
			report.SavedInteractionReports = (await _queryLayer.GetSavedInteractionReportsAsync(patientId, startOfWeek, endOfWeek, cancellationToken)).Select((InteractionReport r) => new SavedInteractionReportResponse
			{
				ReportId = r.ReportId,
				QueryDrugName = r.QueryDrugName,
				ExistingDrugNames = r.ExistingDrugNames,
				SeverityLevel = r.SeverityLevel,
				ExplanationText = r.ExplanationText,
				GeneratedAt = r.GeneratedAt
			}).ToList();
		}
		return ReportServiceResult<ComplianceReportResponse>.Success(report);
	}

	public async Task<ReportServiceResult<ComplianceReportResponse>> GenerateStatisticsAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken))
	{
		if (!(await _queryLayer.PatientExistsAsync(patientId, cancellationToken)))
		{
			return ReportServiceResult<ComplianceReportResponse>.Failure("patient_not_found", "Patient not found");
		}
		DateOnly dateOnly = DateOnly.FromDateTime(DateTime.UtcNow);
		DateOnly startDate = dateOnly.AddDays(-30);
		DateOnly endDate = dateOnly;
		List<IntakeLog> logs = await _queryLayer.GetIntakeLogsAsync(patientId, startDate, endDate, cancellationToken);
		List<Medication> medications = await _queryLayer.GetMedicationsAsync(patientId, cancellationToken);
		ComplianceReportResponse data = _statisticsEngine.CalculateCompliance(patientId, startDate, endDate, logs, medications);
		return ReportServiceResult<ComplianceReportResponse>.Success(data);
	}
}
