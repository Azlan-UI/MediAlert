using System;
using System.Threading;
using System.Threading.Tasks;
using MediAlert.DTOs.Compliance;

namespace MediAlert.Services.Reports.Interfaces;

public interface IReportService
{
	Task<ReportServiceResult<ComplianceReportResponse>> GenerateMonthlyComplianceReportAsync(Guid patientId, int month, int year, bool includeInteractions = false, CancellationToken cancellationToken = default(CancellationToken));

	Task<ReportServiceResult<ComplianceReportResponse>> GenerateWeeklyComplianceReportAsync(Guid patientId, int weekOffset, bool includeInteractions = false, CancellationToken cancellationToken = default(CancellationToken));

	Task<ReportServiceResult<ComplianceReportResponse>> GenerateStatisticsAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken));
}
