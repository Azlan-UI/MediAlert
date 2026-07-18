using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediAlert.Models;

namespace MediAlert.Services.Reports.Queries;

public interface IReportQueryLayer
{
	Task<Patient?> GetPatientAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken));

	Task<bool> PatientExistsAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken));

	Task<List<IntakeLog>> GetIntakeLogsAsync(Guid patientId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default(CancellationToken));

	Task<List<Medication>> GetMedicationsAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken));

	Task<List<InteractionReport>> GetSavedInteractionReportsAsync(Guid patientId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default(CancellationToken));
}
