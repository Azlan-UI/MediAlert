using MediAlert.Constants;
using MediAlert.Data;
using MediAlert.DTOs.PatientMedications;
using MediAlert.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace MediAlert.Controllers;

[ApiController]
[Authorize]
[Route("api/patient/medicines")]
[Produces("application/json")]
public class PatientMedicinesController : ControllerBase
{
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<PatientMedicinesController> _logger;
    private readonly MediAlert.Services.Notifications.INotificationService _notificationService;
    private readonly MediAlert.Services.RxNav.IRxNavClient _rxNavClient;

    public PatientMedicinesController(
        ApplicationDbContext dbContext,
        ILogger<PatientMedicinesController> logger,
        MediAlert.Services.Notifications.INotificationService notificationService,
        MediAlert.Services.RxNav.IRxNavClient rxNavClient)
    {
        _dbContext = dbContext;
        _logger = logger;
        _notificationService = notificationService;
        _rxNavClient = rxNavClient;
    }

    [HttpGet]
    [ProducesResponseType(typeof(PatientMedicationListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMedicines(CancellationToken cancellationToken, [FromQuery] Guid? patientId = null)
    {
        Guid targetPatientId;
        
        if (User.IsInRole(UserRoles.Doctor))
        {
            if (patientId == null) return BadRequest(new PatientMedicationErrorResponse { Message = "patientId is required for doctors." });
            
            var doctorUserId = GetUserId();
            var doctor = await _dbContext.Doctors.FirstOrDefaultAsync(d => d.UserId == doctorUserId.ToString(), cancellationToken);
            if (doctor == null) return Unauthorized();
            
            var hasLink = await _dbContext.PatientDoctorLinks.AnyAsync(l => l.PatientId == patientId && l.DoctorId == doctor.DoctorId, cancellationToken);
            if (!hasLink) return Forbid();
            
            targetPatientId = patientId.Value;
        }
        else
        {
            var patient = await GetOrCreateCurrentPatientAsync(cancellationToken);
            if (patient is null)
            {
                return Unauthorized(new PatientMedicationErrorResponse
                {
                    Message = "Unable to resolve the current patient from the JWT token.",
                });
            }
            targetPatientId = patient.PatientId;
        }

        var medicines = await LoadMedicineResponsesAsync(targetPatientId, cancellationToken);

        return Ok(new PatientMedicationListResponse
        {
            PatientId = targetPatientId,
            Medicines = medicines,
        });
    }

    [HttpPost]
    [Authorize(Roles = UserRoles.Patient)]
    [ProducesResponseType(typeof(PatientMedicationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> AddMedicine(
        [FromBody] AddPatientMedicationRequest request,
        CancellationToken cancellationToken)
    {
        var errors = ValidateRequest(request);
        if (errors.Count > 0)
        {
            return BadRequest(new PatientMedicationErrorResponse
            {
                Message = "Medicine could not be saved because the request is invalid.",
                Errors = errors,
            });
        }

        var patient = await GetOrCreateCurrentPatientAsync(cancellationToken);
        if (patient is null)
        {
            return Unauthorized(new PatientMedicationErrorResponse
            {
                Message = "Unable to resolve the current patient from the JWT token.",
            });
        }

        var firstDoseTime = ParseScheduledTime(request.ScheduledTime);
        var medication = new Medication
        {
            MedicationId = Guid.NewGuid(),
            PatientId = patient.PatientId,
            DrugName = request.DrugName.Trim(),
            DosageStrength = request.DosageStrength.Trim(),
            DosageForm = string.IsNullOrWhiteSpace(request.DosageForm) ? "Tablet" : request.DosageForm.Trim(),
            FrequencyPerDay = request.FrequencyPerDay,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            PrescribingPhysician = string.IsNullOrWhiteSpace(request.PrescribingPhysician)
                ? null
                : request.PrescribingPhysician.Trim(),
            PharmacyName = string.IsNullOrWhiteSpace(request.PharmacyName)
                ? null
                : request.PharmacyName.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };

        foreach (var scheduledTime in BuildDoseTimes(firstDoseTime, request.FrequencyPerDay))
        {
            medication.DoseSchedules.Add(new DoseSchedule
            {
                DoseScheduleId = Guid.NewGuid(),
                MedicationId = medication.MedicationId,
                ScheduledTime = scheduledTime,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            });
        }

        _dbContext.Medications.Add(medication);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Patient {PatientId} added medicine {MedicationId} ({DrugName}).",
            patient.PatientId,
            medication.MedicationId,
            medication.DrugName);

        // Notify caregivers
        var caregiverUserIds = await _dbContext.CaregiverPatientLinks
            .Include(l => l.Caregiver)
            .Where(l => l.PatientId == patient.PatientId && l.Status == LinkStatuses.Approved)
            .Select(l => l.Caregiver.UserId)
            .ToListAsync(cancellationToken);

        foreach (var caregiverUserId in caregiverUserIds)
        {
            if (!string.IsNullOrEmpty(caregiverUserId))
            {
                await _notificationService.SendNotificationAsync(
                    caregiverUserId,
                    "Medication Added",
                    $"{patient.User?.FullName ?? "Your patient"} added a new medication: {medication.DrugName}.",
                    "Medication",
                    "/caregiver/dashboard",
                    cancellationToken);
            }
        }

        return StatusCode(StatusCodes.Status201Created, MapMedication(medication));
    }

    private Guid GetUserId() => MediAlert.Extensions.ClaimsPrincipalExtensions.GetUserId(User);

    private async Task<Patient?> GetOrCreateCurrentPatientAsync(CancellationToken cancellationToken)
    {
        var userId = GetUserId();

        if (userId == Guid.Empty)
        {
            return null;
        }

        var patient = await _dbContext.Patients
            .Include(p => p.User)
            .FirstOrDefaultAsync(p => p.UserId == userId.ToString(), cancellationToken);

        if (patient is not null)
        {
            return patient;
        }

        patient = new Patient
        {
            PatientId = Guid.NewGuid(),
            UserId = userId.ToString(),
            CreatedAt = DateTime.UtcNow,
        };

        _dbContext.Patients.Add(patient);

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return patient;
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Concurrent patient profile creation detected for UserId {UserId}.", userId);

            return await _dbContext.Patients
                .FirstOrDefaultAsync(p => p.UserId == userId.ToString(), cancellationToken);
        }
    }

    private async Task<List<PatientMedicationResponse>> LoadMedicineResponsesAsync(
        Guid patientId,
        CancellationToken cancellationToken)
    {
        var medicines = await _dbContext.Medications
            .Include(m => m.DoseSchedules)
            .AsNoTracking()
            .Where(m => m.PatientId == patientId && m.IsActive)
            .OrderBy(m => m.DrugName)
            .ToListAsync(cancellationToken);

        return medicines.Select(MapMedication).ToList();
    }

    private static PatientMedicationResponse MapMedication(Medication medication) =>
        new()
        {
            PatientId = medication.PatientId,
            MedicationId = medication.MedicationId,
            DrugName = medication.DrugName,
            DosageStrength = medication.DosageStrength,
            DosageForm = medication.DosageForm,
            FrequencyPerDay = medication.FrequencyPerDay,
            StartDate = medication.StartDate,
            EndDate = medication.EndDate,
            IsActive = medication.IsActive,
            PrescribingPhysician = medication.PrescribingPhysician,
            PharmacyName = medication.PharmacyName,
            CurrentStock = medication.CurrentStock,
            DoseSchedules = medication.DoseSchedules
                .Where(ds => ds.IsActive)
                .OrderBy(ds => ds.ScheduledTime)
                .Select(ds => new PatientDoseScheduleResponse
                {
                    DoseScheduleId = ds.DoseScheduleId,
                    ScheduledTime = ds.ScheduledTime,
                    DayOfWeek = ds.DayOfWeek,
                    IsActive = ds.IsActive,
                })
                .ToList(),
        };

    [HttpPut("{medicationId:guid}")]
    [Authorize(Roles = UserRoles.Patient)]
    [ProducesResponseType(typeof(PatientMedicationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EditMedicine(
        Guid medicationId,
        [FromBody] UpdatePatientMedicationRequest request,
        CancellationToken cancellationToken)
    {
        var errors = ValidateUpdateRequest(request);
        if (errors.Count > 0)
        {
            return BadRequest(new PatientMedicationErrorResponse
            {
                Message = "Medicine could not be updated because the request is invalid.",
                Errors = errors,
            });
        }

        var patient = await GetOrCreateCurrentPatientAsync(cancellationToken);
        if (patient is null) return Unauthorized();

        // Do NOT use ExecutionStrategy here — it conflicts with ExecuteUpdateAsync
        var medication = await _dbContext.Medications
            .FirstOrDefaultAsync(m => m.PatientId == patient.PatientId && m.MedicationId == medicationId, cancellationToken);

        if (medication == null) return NotFound(new PatientMedicationErrorResponse
        {
            Message = "Medication not found.",
            Errors = new Dictionary<string, string[]> { { "General", new[] { "Not found" } } }
        });

        // Detect name change — only call interaction API if name changed
        bool drugNameChanged = !string.IsNullOrWhiteSpace(request.OriginalDrugName) &&
            !request.DrugName.Trim().Equals(request.OriginalDrugName.Trim(), StringComparison.OrdinalIgnoreCase);

        // --- Update all medication fields (including stock) ---
        medication.DrugName = request.DrugName.Trim();
        medication.DosageStrength = request.DosageStrength.Trim();
        medication.DosageForm = request.DosageForm.Trim();
        medication.FrequencyPerDay = request.FrequencyPerDay;
        medication.StartDate = request.StartDate;
        medication.EndDate = request.EndDate;
        medication.PrescribingPhysician = request.PrescribingPhysician?.Trim();
        medication.PharmacyName = request.PharmacyName?.Trim();
        medication.CurrentStock = request.CurrentStock;
        medication.UpdatedAt = DateTime.UtcNow;

        // --- Recalculate RefillReminder ---
        // Remind 1 day before stock runs out: reminderDate = today + (stock/freq) - 1
        int daysSupply = request.FrequencyPerDay > 0 ? (request.CurrentStock / request.FrequencyPerDay) : 0;
        DateTime refillDate = DateTime.UtcNow.Date.AddDays(daysSupply > 0 ? daysSupply - 1 : 0);

        var existingReminder = await _dbContext.RefillReminders
            .FirstOrDefaultAsync(r => r.MedicationId == medicationId &&
                (r.Status == "Pending" || r.Status == "Notifying"), cancellationToken);

        if (existingReminder != null)
        {
            existingReminder.ReminderDate = refillDate;
            existingReminder.Status = "Pending";  // Reset so notifications restart
            existingReminder.LastNotifiedAt = null;
        }
        else
        {
            _dbContext.RefillReminders.Add(new RefillReminder
            {
                ReminderId = Guid.NewGuid(),
                PatientId = patient.PatientId,
                MedicationId = medication.MedicationId,
                ReminderDate = refillDate,
                Status = "Pending",
                CreatedAt = DateTime.UtcNow
            });
        }

        // --- Rebuild Dose Schedules ---
        // Load and mark old ones inactive via tracked entities (safe outside ExecutionStrategy)
        var oldSchedules = await _dbContext.DoseSchedules
            .Where(ds => ds.MedicationId == medicationId && ds.IsActive)
            .ToListAsync(cancellationToken);
        foreach (var ds in oldSchedules)
            ds.IsActive = false;

        var firstDoseTime = ParseScheduledTime(request.ScheduledTime);
        var newDoseSchedules = BuildDoseTimes(firstDoseTime, request.FrequencyPerDay)
            .Select(scheduledTime => new DoseSchedule
            {
                DoseScheduleId = Guid.NewGuid(),
                MedicationId = medication.MedicationId,
                ScheduledTime = scheduledTime,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
            }).ToList();
        _dbContext.DoseSchedules.AddRange(newDoseSchedules);

        // --- Persist ---
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Database error updating medicine {MedicationId} for patient {PatientId}.", medication.MedicationId, patient.PatientId);
            return StatusCode(StatusCodes.Status500InternalServerError, new PatientMedicationErrorResponse
            {
                Message = "An error occurred while saving the medicine. Please try again.",
                Errors = new Dictionary<string, string[]> { { "General", new[] { "Database save failed" } } }
            });
        }

        _logger.LogInformation("Patient {PatientId} updated medicine {MedicationId} ({DrugName}). Stock={Stock}, RefillDate={RefillDate}",
            patient.PatientId, medication.MedicationId, medication.DrugName, request.CurrentStock, refillDate.ToShortDateString());

        // Reload with full Include so MapMedication gets accurate DoseSchedules
        var updatedMedication = await _dbContext.Medications
            .Include(m => m.DoseSchedules)
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.MedicationId == medicationId, cancellationToken);

        // --- Conditionally call interaction API ---
        if (drugNameChanged)
        {
            _logger.LogInformation("Drug name changed '{Old}' -> '{New}', re-running interaction report.", request.OriginalDrugName, request.DrugName);
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                await SaveInteractionReportForNewMedicineAsync(patient.PatientId, medication.DrugName, _rxNavClient, cts.Token, updateOthers: true);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Interaction report timed out during EditMedicine.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to regenerate interaction reports during EditMedicine.");
            }
        }
        else
        {
            _logger.LogInformation("Drug name unchanged — skipping interaction report.");
        }

        // --- Notify caregivers ---
        var caregiverUserIds = await _dbContext.CaregiverPatientLinks
            .Include(l => l.Caregiver)
            .Where(l => l.PatientId == patient.PatientId && l.Status == LinkStatuses.Approved)
            .Select(l => l.Caregiver.UserId)
            .ToListAsync(cancellationToken);

        foreach (var caregiverUserId in caregiverUserIds)
        {
            if (!string.IsNullOrEmpty(caregiverUserId))
            {
                await _notificationService.SendNotificationAsync(
                    caregiverUserId,
                    "Medication Updated",
                    $"{patient.User?.FullName ?? "Your patient"} updated medication: {medication.DrugName}.",
                    "Medication",
                    "/caregiver/dashboard",
                    cancellationToken);
            }
        }

        return Ok(MapMedication(updatedMedication ?? medication));
    }

    [HttpDelete("{medicationId:guid}")]
    [Authorize(Roles = UserRoles.Patient)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(PatientMedicationErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeactivateMedicine(Guid medicationId, CancellationToken cancellationToken)
    {
        var patient = await GetOrCreateCurrentPatientAsync(cancellationToken);
        if (patient is null) return Unauthorized();

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync<IActionResult>(async () =>
        {
            var medication = await _dbContext.Medications
                .FirstOrDefaultAsync(m => m.PatientId == patient.PatientId && m.MedicationId == medicationId, cancellationToken);

            if (medication == null) return NotFound();

            try
            {
                await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

                await _dbContext.Medications
                    .Where(m => m.PatientId == patient.PatientId && m.MedicationId == medicationId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(m => m.IsActive, false)
                        .SetProperty(m => m.UpdatedAt, DateTime.UtcNow), cancellationToken);

                await _dbContext.DoseSchedules
                    .Where(ds => ds.MedicationId == medicationId && ds.IsActive)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.IsActive, false), cancellationToken);

                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Database error deactivating medicine {MedicationId} for patient {PatientId}.", medicationId, patient.PatientId);
                return BadRequest(new PatientMedicationErrorResponse
                {
                    Message = "An error occurred while deactivating the medicine. Please try again.",
                    Errors = new Dictionary<string, string[]> { { "General", new[] { "Database operation failed" } } }
                });
            }

            _logger.LogInformation("Patient {PatientId} successfully deactivated medicine {MedicationId}.", patient.PatientId, medicationId);

            // Notify caregivers
            var caregiverUserIds = await _dbContext.CaregiverPatientLinks
                .Include(l => l.Caregiver)
                .Where(l => l.PatientId == patient.PatientId && l.Status == LinkStatuses.Approved)
                .Select(l => l.Caregiver.UserId)
                .ToListAsync(cancellationToken);

            foreach (var caregiverUserId in caregiverUserIds)
            {
                if (!string.IsNullOrEmpty(caregiverUserId))
                {
                    await _notificationService.SendNotificationAsync(
                        caregiverUserId,
                        "Medication Removed",
                        $"{patient.User?.FullName ?? "Your patient"} stopped/removed medication: {medication.DrugName}.",
                        "Medication",
                        "/caregiver/dashboard",
                        cancellationToken);
                }
            }

            return NoContent();
        });
    }

    private static Dictionary<string, string[]> ValidateRequest(AddPatientMedicationRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.DrugName))
            errors[nameof(request.DrugName)] = new[] { "Medicine name is required." };

        if (string.IsNullOrWhiteSpace(request.DosageStrength))
            errors[nameof(request.DosageStrength)] = new[] { "Dosage is required." };

        if (request.FrequencyPerDay is < 1 or > 24)
            errors[nameof(request.FrequencyPerDay)] = new[] { "Frequency must be between 1 and 24." };

        var validForms = new[] { "Tablet", "Capsule", "Liquid", "Injection", "Syrup", "Suspension", "Cream", "Ointment", "Drops", "Inhaler", "Patch", "Eye Drops", "Ear Drops", "Nasal Spray", "Suppository", "Other" };
        if (!validForms.Contains(request.DosageForm, StringComparer.OrdinalIgnoreCase))
            errors[nameof(request.DosageForm)] = new[] { "Dosage form must be a valid option." };

        if (request.StartDate == default)
            errors[nameof(request.StartDate)] = new[] { "Start date is required." };

        if (request.EndDate is not null && request.EndDate < request.StartDate)
            errors[nameof(request.EndDate)] = new[] { "End date must be on or after start date." };

        if (!TimeOnly.TryParse(request.ScheduledTime, out _))
            errors[nameof(request.ScheduledTime)] = new[] { "Dose time must be a valid time." };

        return errors;
    }

    private static Dictionary<string, string[]> ValidateUpdateRequest(UpdatePatientMedicationRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.DrugName))
            errors[nameof(request.DrugName)] = new[] { "Medicine name is required." };

        if (string.IsNullOrWhiteSpace(request.DosageStrength))
            errors[nameof(request.DosageStrength)] = new[] { "Dosage is required." };

        if (request.FrequencyPerDay is < 1 or > 24)
            errors[nameof(request.FrequencyPerDay)] = new[] { "Frequency must be between 1 and 24." };

        var validForms = new[] { "Tablet", "Capsule", "Liquid", "Injection", "Syrup", "Suspension", "Cream", "Ointment", "Drops", "Inhaler", "Patch", "Eye Drops", "Ear Drops", "Nasal Spray", "Suppository", "Other" };
        if (!validForms.Contains(request.DosageForm, StringComparer.OrdinalIgnoreCase))
            errors[nameof(request.DosageForm)] = new[] { "Dosage form must be a valid option." };

        if (request.StartDate == default)
            errors[nameof(request.StartDate)] = new[] { "Start date is required." };

        if (request.EndDate is not null && request.EndDate < request.StartDate)
            errors[nameof(request.EndDate)] = new[] { "End date must be on or after start date." };

        if (!TimeOnly.TryParse(request.ScheduledTime, out _))
            errors[nameof(request.ScheduledTime)] = new[] { "Dose time must be a valid time." };

        return errors;
    }

    private static TimeOnly ParseScheduledTime(string value) =>
        TimeOnly.TryParse(value, out var parsed)
            ? parsed
            : new TimeOnly(9, 0);

    private static IEnumerable<TimeOnly> BuildDoseTimes(TimeOnly firstDoseTime, int frequencyPerDay)
    {
        var intervalHours = 24.0 / frequencyPerDay;

        for (var index = 0; index < frequencyPerDay; index++)
        {
            yield return firstDoseTime.Add(TimeSpan.FromHours(intervalHours * index));
        }
    }

    private async Task SaveInteractionReportForNewMedicineAsync(
        Guid patientId,
        string newDrugName,
        MediAlert.Services.RxNav.IRxNavClient rxNavClient,
        CancellationToken cancellationToken,
        bool updateOthers = true)
    {
        // Get all active medications for the patient (except the newly added one)
        var otherMeds = await _dbContext.Medications
            .AsNoTracking()
            .Where(m => m.PatientId == patientId && m.IsActive && m.DrugName != newDrugName)
            .Select(m => m.DrugName)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (otherMeds.Count == 0)
        {
            var existingEmpty = await _dbContext.InteractionReports
                .FirstOrDefaultAsync(ir => ir.PatientId == patientId && ir.QueryDrugName == newDrugName, cancellationToken);

            if (existingEmpty != null)
            {
                existingEmpty.ExistingDrugNames = "None";
                existingEmpty.SeverityLevel = "None";
                existingEmpty.ExplanationText = $"{newDrugName}: No other active medications to check interactions against.";
                existingEmpty.GeneratedAt = DateTime.UtcNow;
                _dbContext.Entry(existingEmpty).State = EntityState.Modified;
            }
            else
            {
                var emptyReport = new InteractionReport
                {
                    PatientId = patientId,
                    QueryDrugName = newDrugName,
                    ExistingDrugNames = "None",
                    SeverityLevel = "None",
                    ExplanationText = $"{newDrugName}: No other active medications to check interactions against.",
                    GeneratedAt = DateTime.UtcNow
                };
                _dbContext.InteractionReports.Add(emptyReport);
            }
            await _dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var rxcuis = new List<string>();
        var nameToCui = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var newCui = await rxNavClient.GetRxCuiAsync(newDrugName, cancellationToken);
        if (!string.IsNullOrEmpty(newCui))
        {
            rxcuis.Add(newCui);
            nameToCui[newCui] = newDrugName;
        }

        foreach (var otherDrug in otherMeds)
        {
            var cui = await rxNavClient.GetRxCuiAsync(otherDrug, cancellationToken);
            if (!string.IsNullOrEmpty(cui) && !rxcuis.Contains(cui))
            {
                rxcuis.Add(cui);
                nameToCui[cui] = otherDrug;
            }
        }

        var interactions = new List<MediAlert.Services.RxNav.DrugInteractionResult>();
        if (rxcuis.Count >= 2)
        {
            interactions = await rxNavClient.CheckInteractionsAsync(rxcuis, cancellationToken);
        }

        var lines = new List<string>();
        var overallSeverity = "None";
        var comparedDrugsString = string.Join(", ", otherMeds);

        foreach (var otherDrug in otherMeds)
        {
            var inter = interactions.FirstOrDefault(i =>
                (i.Drug1Name.Contains(newDrugName, StringComparison.OrdinalIgnoreCase) && i.Drug2Name.Contains(otherDrug, StringComparison.OrdinalIgnoreCase)) ||
                (i.Drug2Name.Contains(newDrugName, StringComparison.OrdinalIgnoreCase) && i.Drug1Name.Contains(otherDrug, StringComparison.OrdinalIgnoreCase))
            );

            string pairSeverity = "None";
            string desc = "No known dangerous class interactions were detected.";

            var hardcodedSev = GetHardcodedSeverity(newDrugName, otherDrug);
            if (hardcodedSev != "None")
            {
                pairSeverity = hardcodedSev;
                desc = GetHardcodedDescription(newDrugName, otherDrug);
            }
            else if (inter != null)
            {
                var apiSev = inter.Severity.ToLower().Trim();
                if (apiSev == "high" || apiSev == "major") pairSeverity = "High";
                else if (apiSev == "moderate") pairSeverity = "Moderate";
                else pairSeverity = "None";

                desc = inter.Description;
            }

            if (pairSeverity == "High") overallSeverity = "High";
            else if (pairSeverity == "Moderate" && overallSeverity != "High") overallSeverity = "Moderate";

            lines.Add($"{newDrugName} + {otherDrug} ({pairSeverity}): {desc}");
        }

        var existingReport = await _dbContext.InteractionReports
            .FirstOrDefaultAsync(ir => ir.PatientId == patientId && ir.QueryDrugName == newDrugName, cancellationToken);

        if (existingReport != null)
        {
            existingReport.ExistingDrugNames = comparedDrugsString;
            existingReport.SeverityLevel = overallSeverity;
            existingReport.ExplanationText = string.Join("\n", lines);
            existingReport.GeneratedAt = DateTime.UtcNow;
            _dbContext.Entry(existingReport).State = EntityState.Modified;
        }
        else
        {
            var report = new InteractionReport
            {
                PatientId = patientId,
                QueryDrugName = newDrugName,
                ExistingDrugNames = comparedDrugsString,
                SeverityLevel = overallSeverity,
                ExplanationText = string.Join("\n", lines),
                GeneratedAt = DateTime.UtcNow
            };
            _dbContext.InteractionReports.Add(report);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (updateOthers)
        {
            foreach (var otherDrug in otherMeds)
            {
                try
                {
                    await SaveInteractionReportForNewMedicineAsync(patientId, otherDrug, rxNavClient, cancellationToken, updateOthers: false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to update interaction report for existing drug {OtherDrug} during EditMedicine", otherDrug);
                }
            }
        }
    }

    private static string GetHardcodedSeverity(string drugA, string drugB)
    {
        var a = drugA.ToLower().Trim();
        var b = drugB.ToLower().Trim();

        bool IsPair(string d1, string d2) =>
            (a.Contains(d1) && b.Contains(d2)) || (a.Contains(d2) && b.Contains(d1));

        if (IsPair("warfarin", "aspirin")) return "High";
        if (IsPair("warfarin", "ibuprofen")) return "High";
        if (IsPair("sildenafil", "nitroglycerin")) return "High";
        if (IsPair("simvastatin", "clarithromycin")) return "High";
        if (IsPair("methotrexate", "trimethoprim")) return "High";

        if (IsPair("lisinopril", "spironolactone")) return "Moderate";
        if (IsPair("metformin", "cimetidine")) return "Moderate";
        if (IsPair("aspirin", "ibuprofen")) return "Moderate";
        if (IsPair("sertraline", "tramadol")) return "Moderate";
        if (IsPair("ciprofloxacin", "calcium")) return "Moderate";
        if (IsPair("levothyroxine", "iron")) return "Moderate";
        if (IsPair("digoxin", "furosemide")) return "Moderate";

        return "None";
    }

    private static string GetHardcodedDescription(string drugA, string drugB)
    {
        var a = drugA.ToLower().Trim();
        var b = drugB.ToLower().Trim();

        bool IsPair(string d1, string d2) =>
            (a.Contains(d1) && b.Contains(d2)) || (a.Contains(d2) && b.Contains(d1));

        if (IsPair("warfarin", "aspirin"))
            return "Concomitant use of Warfarin and Aspirin increases the risk of serious bleeding, including gastrointestinal and intracranial hemorrhage.";
        if (IsPair("warfarin", "ibuprofen"))
            return "Co-administration of warfarin and ibuprofen may markedly increase the risk of upper gastrointestinal bleeding.";
        if (IsPair("sildenafil", "nitroglycerin"))
            return "Nitroglycerin co-administered with Sildenafil can cause a severe, potentially life-threatening drop in blood pressure.";
        if (IsPair("simvastatin", "clarithromycin"))
            return "Clarithromycin is a strong CYP3A4 inhibitor that can significantly increase Simvastatin blood levels, increasing the risk of rhabdomyolysis.";
        if (IsPair("methotrexate", "trimethoprim"))
            return "Trimethoprim increases methotrexate toxicity by inhibiting dihydrofolate reductase and competing for renal excretion.";

        if (IsPair("lisinopril", "spironolactone"))
            return "Concomitant use of ACE inhibitors and potassium-sparing diuretics can lead to severe hyperkalemia.";
        if (IsPair("metformin", "cimetidine"))
            return "Cimetidine increases Metformin exposure by competing for organic cation transporter-2 (OCT2) in kidneys.";
        if (IsPair("aspirin", "ibuprofen"))
            return "Ibuprofen may interfere with the antiplatelet effect of low-dose aspirin, potentially reducing its cardiovascular benefit.";
        if (IsPair("sertraline", "tramadol"))
            return "The combination of Sertraline and Tramadol increases serotonin levels, risking serotonin syndrome.";
        if (IsPair("ciprofloxacin", "calcium"))
            return "Calcium can significantly reduce the absorption of ciprofloxacin, reducing its antibacterial effectiveness.";
        if (IsPair("levothyroxine", "iron"))
            return "Iron supplements can reduce the absorption of levothyroxine by forming insoluble complexes.";
        if (IsPair("digoxin", "furosemide"))
            return "Furosemide-induced hypokalemia can increase the risk of digoxin toxicity.";

        return "No specific interaction description available.";
    }
}
