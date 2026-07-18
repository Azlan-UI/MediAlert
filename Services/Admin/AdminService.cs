using MediAlert.Data;
using MediAlert.DTOs.Admin;
using MediAlert.Models;
using MediAlert.Services.Admin.Interfaces;
using MediAlert.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MediAlert.Services.Admin;

public class AdminService : IAdminService
{
    private readonly ApplicationDbContext _db;
    private readonly INotificationService _notificationService;

    public AdminService(ApplicationDbContext db, INotificationService notificationService)
    {
        _db = db;
        _notificationService = notificationService;
    }

    public async Task<List<AdminUserOverviewDto>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .Select(u => new AdminUserOverviewDto
            {
                UserId = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? "",
                Role = u.Role,
                IsEmailVerified = u.IsEmailVerified,
                IsSuspended = u.IsSuspended,
                CreatedDate = u.CreatedDate
            })
            .OrderByDescending(u => u.CreatedDate)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> ToggleUserSuspensionAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user == null || user.Role == "Admin") // Prevent suspending admins
            return false;

        user.IsSuspended = !user.IsSuspended;
        await _db.SaveChangesAsync(cancellationToken);

        string action = user.IsSuspended ? "Suspended" : "Reactivated";
        await _notificationService.SendNotificationAsync(
            user.Id,
            $"Account {action}",
            $"Your account has been {action.ToLower()} by an Administrator.",
            "System",
            "/",
            cancellationToken);

        return true;
    }

    public async Task<string?> DeleteUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user == null) return "User not found.";
        if (user.Role == "Admin") return "Cannot delete admin accounts.";

        // Check active subscriptions for Doctor or Patient
        var hasActiveSub = await _db.Subscriptions
            .AnyAsync(s => 
                ((s.Patient != null && s.Patient.UserId == userId) || (s.Doctor != null && s.Doctor.UserId == userId)) && 
                (s.Status == "active" || s.Status == "Active" || s.Status == "trialing" || s.Status == "Trialing"), cancellationToken);

        if (hasActiveSub)
            return "Unable to delete because user have active subscription";

        // Clean up Notifications
        var notifications = await _db.Notifications.Where(n => n.UserId == userId).ToListAsync(cancellationToken);
        _db.Notifications.RemoveRange(notifications);

        // 1. Clean up Doctor references
        var doctor = await _db.Doctors
            .Include(d => d.Availabilities)
            .Include(d => d.LinkedPatients)
            .Include(d => d.Consultations)
            .Include(d => d.Subscriptions)
            .FirstOrDefaultAsync(d => d.UserId == userId, cancellationToken);

        if (doctor != null)
        {
            var billingAuditLogs = await _db.BillingAuditLogs.Where(bal => bal.DoctorId == doctor.DoctorId).ToListAsync(cancellationToken);
            _db.BillingAuditLogs.RemoveRange(billingAuditLogs);

            foreach (var cons in doctor.Consultations)
            {
                var notes = await _db.ConsultationNotes.Where(cn => cn.ConsultationId == cons.ConsultationId).ToListAsync(cancellationToken);
                _db.ConsultationNotes.RemoveRange(notes);
            }
            _db.Consultations.RemoveRange(doctor.Consultations);

            foreach (var sub in doctor.Subscriptions)
            {
                var invoices = await _db.Invoices.Where(i => i.SubscriptionId == sub.SubscriptionId).ToListAsync(cancellationToken);
                _db.Invoices.RemoveRange(invoices);
            }
            _db.Subscriptions.RemoveRange(doctor.Subscriptions);

            _db.DoctorAvailabilities.RemoveRange(doctor.Availabilities);
            _db.PatientDoctorLinks.RemoveRange(doctor.LinkedPatients);
            _db.Doctors.Remove(doctor);
        }

        // 2. Clean up Patient references
        var patient = await _db.Patients
            .Include(p => p.Medications)
            .Include(p => p.IntakeLogs)
            .Include(p => p.ComplianceReports)
            .Include(p => p.Caregivers)
            .Include(p => p.Doctors)
            .Include(p => p.Consultations)
            .Include(p => p.Subscriptions)
            .Include(p => p.HealthConditions)
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (patient != null)
        {
            _db.IntakeLogs.RemoveRange(patient.IntakeLogs);

            foreach (var med in patient.Medications)
            {
                var doseSchedules = await _db.DoseSchedules.Where(ds => ds.MedicationId == med.MedicationId).ToListAsync(cancellationToken);
                _db.DoseSchedules.RemoveRange(doseSchedules);
            }
            _db.Medications.RemoveRange(patient.Medications);

            var refillReminders = await _db.RefillReminders.Where(rr => rr.PatientId == patient.PatientId).ToListAsync(cancellationToken);
            _db.RefillReminders.RemoveRange(refillReminders);

            var billingAuditLogs = await _db.BillingAuditLogs.Where(bal => bal.PatientId == patient.PatientId).ToListAsync(cancellationToken);
            _db.BillingAuditLogs.RemoveRange(billingAuditLogs);

            _db.ComplianceReports.RemoveRange(patient.ComplianceReports);
            _db.CaregiverPatientLinks.RemoveRange(patient.Caregivers);
            _db.PatientDoctorLinks.RemoveRange(patient.Doctors);

            foreach (var cons in patient.Consultations)
            {
                var notes = await _db.ConsultationNotes.Where(cn => cn.ConsultationId == cons.ConsultationId).ToListAsync(cancellationToken);
                _db.ConsultationNotes.RemoveRange(notes);
            }
            _db.Consultations.RemoveRange(patient.Consultations);

            foreach (var sub in patient.Subscriptions)
            {
                var invoices = await _db.Invoices.Where(i => i.SubscriptionId == sub.SubscriptionId).ToListAsync(cancellationToken);
                _db.Invoices.RemoveRange(invoices);
            }
            _db.Subscriptions.RemoveRange(patient.Subscriptions);

            _db.HealthConditions.RemoveRange(patient.HealthConditions);
            
            var interactionReports = await _db.InteractionReports
                .Where(ir => ir.PatientId == patient.PatientId)
                .ToListAsync(cancellationToken);
            _db.InteractionReports.RemoveRange(interactionReports);

            _db.Patients.Remove(patient);
        }

        // 3. Clean up Caregiver references
        var caregiver = await _db.Caregivers
            .Include(c => c.LinkedPatients)
            .FirstOrDefaultAsync(c => c.UserId == userId, cancellationToken);

        if (caregiver != null)
        {
            _db.CaregiverPatientLinks.RemoveRange(caregiver.LinkedPatients);
            _db.Caregivers.Remove(caregiver);
        }

        _db.Users.Remove(user);
        await _db.SaveChangesAsync(cancellationToken);
        return null; // success
    }

    public async Task<List<AdminDoctorOverviewDto>> GetDoctorsAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Doctors
            .Include(d => d.User)
            .AsNoTracking()
            .Select(d => new AdminDoctorOverviewDto
            {
                DoctorId = d.DoctorId,
                UserId = d.UserId,
                FullName = d.User.FullName,
                Email = d.User.Email ?? "",
                LicenseNumber = d.LicenseNumber,
                Specialization = d.Specialization,
                Qualifications = d.Qualifications,
                YearsOfExperience = d.YearsOfExperience,
                VerificationStatus = d.VerificationStatus,
                RejectionReason = d.RejectionReason,
                CreatedAt = d.CreatedAt
            })
            .OrderBy(d => d.VerificationStatus == "Pending" ? 0 : 1) // Pending first
            .ThenByDescending(d => d.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> VerifyDoctorAsync(Guid doctorId, string status, string? rejectionReason = null, Guid? adminUserId = null, CancellationToken cancellationToken = default)
    {
        if (status != "Verified" && status != "Rejected" && status != "Pending")
            return false;

        var doctor = await _db.Doctors.Include(d => d.User).FirstOrDefaultAsync(d => d.DoctorId == doctorId, cancellationToken);
        if (doctor == null)
            return false;

        // Prevent self-verification
        if (adminUserId.HasValue && doctor.UserId == adminUserId.Value.ToString())
        {
            throw new InvalidOperationException("You cannot verify your own doctor profile.");
        }

        doctor.VerificationStatus = status;
        
        if (status == "Rejected")
        {
            doctor.RejectionReason = rejectionReason;
        }
        else
        {
            doctor.RejectionReason = null;
        }

        // Add audit log entry
        var audit = new AuditLog
        {
            AuditLogId = Guid.NewGuid(),
            UserId = adminUserId?.ToString() ?? "System",
            Action = "Doctor Verification",
            Details = $"{status} Dr. {doctor.User?.FullName ?? "Unknown"} (ID: {doctor.DoctorId}){(status == "Rejected" ? $". Reason: {rejectionReason}" : "")}",
            CreatedAt = DateTime.UtcNow
        };
        await _db.AuditLogs.AddAsync(audit, cancellationToken);

        await _db.SaveChangesAsync(cancellationToken);

        if (status == "Verified")
        {
            await _notificationService.SendNotificationAsync(doctor.UserId, "Profile Verified", "Your profile has been verified by an Admin! You can now appear in patient searches.", "Profile", "/doctor/dashboard", cancellationToken);
        }
        else if (status == "Rejected")
        {
            await _notificationService.SendNotificationAsync(doctor.UserId, "Profile Rejected", $"Your profile verification was rejected. Reason: {rejectionReason}", "Profile", "/doctor/dashboard", cancellationToken);
        }

        return true;
    }


    public async Task<List<AdminConsultationOverviewDto>> GetConsultationsAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Consultations
            .Include(c => c.Patient)
                .ThenInclude(p => p.User)
            .Include(c => c.Doctor)
                .ThenInclude(d => d.User)
            .AsNoTracking()
            .Select(c => new AdminConsultationOverviewDto
            {
                ConsultationId = c.ConsultationId,
                PatientName = c.Patient.User.FullName,
                DoctorName = c.Doctor.User.FullName,
                ScheduledDateTime = c.ScheduledDateTime,
                Status = c.Status,
                Type = c.Type
            })
            .OrderByDescending(c => c.ScheduledDateTime)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> CancelConsultationAsync(Guid consultationId, CancellationToken cancellationToken = default)
    {
        var consultation = await _db.Consultations.FirstOrDefaultAsync(c => c.ConsultationId == consultationId, cancellationToken);
        if (consultation == null || consultation.Status == "Completed" || consultation.Status == "Cancelled")
            return false;

        var hasNotes = await _db.Set<MediAlert.Models.ConsultationNote>().AnyAsync(n => n.ConsultationId == consultationId, cancellationToken);
        if (hasNotes)
        {
            throw new InvalidOperationException("Cannot cancel a consultation that has clinical notes. Restriction applied.");
        }

        consultation.Status = "Cancelled";
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<List<AdminSubscriptionOverviewDto>> GetSubscriptionsAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Subscriptions
            .Include(s => s.Patient)
                .ThenInclude(p => p.User)
            .AsNoTracking()
            .Select(s => new AdminSubscriptionOverviewDto
            {
                SubscriptionId = s.SubscriptionId,
                PatientName = s.Patient != null && s.Patient.User != null ? s.Patient.User.FullName : "Unknown",
                Tier = s.Tier,
                Status = s.Status,
                CancelAtPeriodEnd = s.CancelAtPeriodEnd,
                CreatedAt = s.CreatedAt
            })
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}
