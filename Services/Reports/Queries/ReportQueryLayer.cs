using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediAlert.Data;
using MediAlert.Models;
using Microsoft.EntityFrameworkCore;

namespace MediAlert.Services.Reports.Queries;

public sealed class ReportQueryLayer : IReportQueryLayer
{
	private readonly ApplicationDbContext _db;

	public ReportQueryLayer(ApplicationDbContext db)
	{
		_db = db;
	}

	public async Task<Patient?> GetPatientAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return await _db.Patients.Include((Patient p) => p.User).FirstOrDefaultAsync((Patient p) => p.PatientId == patientId, cancellationToken);
	}

	public async Task<bool> PatientExistsAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return await _db.Patients.AnyAsync((Patient p) => p.PatientId == patientId, cancellationToken);
	}

	public async Task<List<IntakeLog>> GetIntakeLogsAsync(Guid patientId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default(CancellationToken))
	{
		return await (from il in _db.IntakeLogs.AsNoTracking().Include((IntakeLog il) => il.DoseSchedule)
			where il.PatientId == patientId && il.ScheduledDate >= startDate && il.ScheduledDate <= endDate
			select il).ToListAsync(cancellationToken);
	}

	public async Task<List<Medication>> GetMedicationsAsync(Guid patientId, CancellationToken cancellationToken = default(CancellationToken))
	{
		return await (from m in _db.Medications.AsNoTracking().Include((Medication m) => m.DoseSchedules)
			where m.PatientId == patientId
			select m).ToListAsync(cancellationToken);
	}

	public async Task<List<InteractionReport>> GetSavedInteractionReportsAsync(Guid patientId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken = default(CancellationToken))
	{
		DateTime startDateTime = startDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
		DateTime endDateTime = endDate.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
		return await (from r in _db.InteractionReports.AsNoTracking()
			where r.PatientId == patientId && r.IsSaved
			orderby r.GeneratedAt descending
			select r).ToListAsync(cancellationToken);
	}
}
