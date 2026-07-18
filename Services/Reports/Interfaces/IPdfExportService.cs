using System.Collections.Generic;
using System.Threading.Tasks;
using MediAlert.DTOs.Compliance;
using MediAlert.Models;

namespace MediAlert.Services.Reports.Interfaces;

public interface IPdfExportService
{
	Task<byte[]> GenerateComplianceReportPdfAsync(ComplianceReportResponse reportData, Patient patient);

	Task<byte[]> GenerateInteractionReportPdfAsync(InteractionReport report, Patient patient);

	Task<byte[]> GenerateAllInteractionReportsPdfAsync(List<InteractionReport> reports, Patient patient);
}
