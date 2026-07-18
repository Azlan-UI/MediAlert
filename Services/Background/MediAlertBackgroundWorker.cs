using Microsoft.EntityFrameworkCore;
using MediAlert.Data;
using MediAlert.Models;
using MediAlert.Services.Notifications;

namespace MediAlert.Services.Background;

public sealed class MediAlertBackgroundWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public MediAlertBackgroundWorker(ILogger<MediAlertBackgroundWorker> logger, IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<MediAlertBackgroundWorker>>();
        logger.LogInformation("MediAlert background worker started.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await ProcessNotificationsAsync(stoppingToken);
                await ProcessConsultationRemindersAndExpirationsAsync(stoppingToken);
                await ProcessRefillRemindersAsync(stoppingToken);
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }

        logger.LogInformation("MediAlert background worker stopped.");
    }

    private async Task ProcessConsultationRemindersAndExpirationsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();
        var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var smsService = scope.ServiceProvider.GetRequiredService<ISmsService>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<MediAlertBackgroundWorker>>();

        var now = MediAlert.Utils.TimeUtils.GetLocalNow();

        var activeConsultations = await db.Consultations
            .Include(c => c.Doctor).ThenInclude(d => d.User)
            .Include(c => c.Patient).ThenInclude(p => p.User)
            .Include(c => c.ConsultationNote)
            .Where(c => c.Status == "Scheduled")
            .ToListAsync(cancellationToken);

        foreach (var c in activeConsultations)
        {
            var elapsed = now - c.ScheduledDateTime;
            var endTime = c.ScheduledDateTime.AddMinutes(c.DurationMinutes);
            var elapsedSinceEnd = now - endTime;

            if (elapsedSinceEnd >= TimeSpan.FromMinutes(60))
            {
                if (c.Type == "Video Consultation")
                {
                    c.Status = c.IsLinkOpened ? "Completed" : "Missed";
                }
                else
                {
                    c.Status = c.ConsultationNote != null ? "Completed" : "Missed";
                }
                
                c.ReminderStage = 5;
                db.AuditLogs.Add(new AuditLog
                {
                    AuditLogId = Guid.NewGuid(),
                    UserId = c.Doctor?.UserId ?? string.Empty,
                    Action = "ConsultationAutoResolved",
                    Details = $"Consultation {c.ConsultationId} automatically marked as {c.Status}.",
                    CreatedAt = DateTime.UtcNow
                });
                
                await db.SaveChangesAsync(cancellationToken);
                logger.LogWarning("Consultation {ConsultationId} auto-marked as {Status}.", c.ConsultationId, c.Status);
                continue;
            }

            if (elapsedSinceEnd >= TimeSpan.FromMinutes(10) && !c.IsDoctorStatusReminderSent)
            {
                c.IsDoctorStatusReminderSent = true;
                await NotifyUserAllChannels(notificationService, emailService, smsService, 
                    c.Doctor?.UserId, c.Doctor?.User, "Reminder: Mark Consultation Status", 
                    $"Please record the status for your recent consultation with {c.Patient?.User?.FullName}.", 
                    "Consultation", $"/doctor/consultations/{c.ConsultationId}", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }
            else if (elapsed >= TimeSpan.Zero && c.ReminderStage < 2)
            {
                c.ReminderStage = 2;
                await NotifyUserAllChannels(notificationService, emailService, smsService, 
                    c.Doctor?.UserId, c.Doctor?.User, "Consultation Starting Now", 
                    $"Your consultation with {c.Patient?.User?.FullName} is starting now.", 
                    "Consultation", $"/doctor/consultations/{c.ConsultationId}", cancellationToken);
                
                await NotifyUserAllChannels(notificationService, emailService, smsService, 
                    c.Patient?.UserId, c.Patient?.User, "Consultation Starting Now", 
                    $"Your consultation with Dr. {c.Doctor?.User?.FullName} is starting now. Please join.", 
                    "Consultation", $"/consultations/{c.ConsultationId}/video", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }
            else if (elapsed >= TimeSpan.FromMinutes(-10) && c.ReminderStage < 1)
            {
                c.ReminderStage = 1;
                await NotifyUserAllChannels(notificationService, emailService, smsService, 
                    c.Doctor?.UserId, c.Doctor?.User, "Upcoming Consultation", 
                    $"Your consultation with {c.Patient?.User?.FullName} is starting in 10 minutes.", 
                    "Consultation", $"/doctor/consultations/{c.ConsultationId}", cancellationToken);
                
                await NotifyUserAllChannels(notificationService, emailService, smsService, 
                    c.Patient?.UserId, c.Patient?.User, "Upcoming Consultation", 
                    $"Your consultation with Dr. {c.Doctor?.User?.FullName} is starting in 10 minutes.", 
                    "Consultation", $"/consultations/{c.ConsultationId}/video", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task ProcessNotificationsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();
        var smsService = scope.ServiceProvider.GetRequiredService<ISmsService>();
        var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<MediAlertBackgroundWorker>>();

        var now = MediAlert.Utils.TimeUtils.GetLocalNow();

        var activeDoses = await dbContext.DoseSchedules
            .Where(ds => ds.IsActive)
            .Include(ds => ds.Medication).ThenInclude(m => m.Patient).ThenInclude(p => p.User)
            .ToListAsync(cancellationToken);

        foreach (var dose in activeDoses)
        {
            var scheduledToday = now.Date.Add(dose.ScheduledTime.ToTimeSpan());
            var elapsed = now - scheduledToday;

            var timeSinceLast = dose.LastReminderSentAt.HasValue ? now - dose.LastReminderSentAt.Value : TimeSpan.FromDays(1);

            if (elapsed >= TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(10) && timeSinceLast.TotalMinutes > 5)
            {
                dose.LastReminderSentAt = now;
                await SendMedicationReminder(dose, "Medication Time", "It is time to take your medication", notificationService, emailService, smsService, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            else if (elapsed >= TimeSpan.FromMinutes(-10) && elapsed < TimeSpan.Zero && timeSinceLast.TotalMinutes > 5)
            {
                dose.LastReminderSentAt = now;
                await SendMedicationReminder(dose, "Upcoming Medication", "You have an upcoming medication in 10 minutes", notificationService, emailService, smsService, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task SendMedicationReminder(DoseSchedule dose, string title, string bodyPrefix, INotificationService ns, IEmailService es, ISmsService ss, CancellationToken token)
    {
        var med = dose.Medication;
        var user = med?.Patient?.User;
        if (user == null || med == null) return;

        var msg = $"{bodyPrefix}: {med.DrugName} at {dose.ScheduledTime:t}.";
        await NotifyUserAllChannels(ns, es, ss, user.Id, user, title, msg, "Medication", "/patient/dashboard", token);
    }

    private async Task NotifyUserAllChannels(INotificationService ns, IEmailService es, ISmsService ss, string? userId, ApplicatioUser? user, string title, string message, string type, string url, CancellationToken token)
    {
        if (user == null || string.IsNullOrEmpty(userId)) return;

        await ns.SendNotificationAsync(userId, title, message, type, url, token);
        
        if (!string.IsNullOrEmpty(user.Email))
        {
            await es.SendEmailAsync(user.Email, title, $"<p>Hi {user.FullName},</p><p>{message}</p>");
        }

        if (!string.IsNullOrEmpty(user.PhoneNumber))
        {
            var plain = $"Hi {user.FullName},\n\n{message}\n\nMediAlert Team";
            await ss.SendSmsAsync(user.PhoneNumber, plain);
            await ss.SendWhatsAppAsync(user.PhoneNumber, plain);
        }
    }

    private async Task ProcessRefillRemindersAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var notificationService = scope.ServiceProvider.GetRequiredService<INotificationService>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<MediAlertBackgroundWorker>>();

        var now = MediAlert.Utils.TimeUtils.GetLocalNow();
        var today = now.Date;

        var dueReminders = await db.RefillReminders
            .Include(r => r.Patient).ThenInclude(p => p.User)
            .Include(r => r.Medication)
            .Where(r => r.Medication.IsActive &&
                ((r.Status == "Pending" && r.ReminderDate.Date <= today) ||
                 (r.Status == "Notifying" && r.LastNotifiedAt != null && r.LastNotifiedAt.Value.AddHours(6) <= now)))
            .ToListAsync(cancellationToken);

        foreach (var reminder in dueReminders)
        {
            reminder.Status = "Notifying";
            reminder.LastNotifiedAt = now;

            string drugName = reminder.Medication?.DrugName ?? "your medication";
            string reminderDateStr = reminder.ReminderDate.ToLocalTime().ToString("MMMM d, yyyy");

            if (reminder.Patient?.UserId != null)
            {
                await notificationService.SendNotificationAsync(
                    reminder.Patient.UserId,
                    "Refill Reminder — Stock Running Low",
                    $"Your medication '{drugName}' will run out on {reminderDateStr}. Please refill soon!",
                    "Refill",
                    "/appointments/refills",
                    cancellationToken);
            }

            var caregiverUserIds = await db.CaregiverPatientLinks
                .Include(l => l.Caregiver)
                .Where(l => l.PatientId == reminder.PatientId && l.Status == Constants.LinkStatuses.Approved)
                .Select(l => l.Caregiver.UserId)
                .ToListAsync(cancellationToken);

            foreach (var cgId in caregiverUserIds)
            {
                if (!string.IsNullOrEmpty(cgId))
                {
                    await notificationService.SendNotificationAsync(
                        cgId,
                        "Patient Refill Required",
                        $"{reminder.Patient?.User?.FullName ?? "Your patient"} needs to refill '{drugName}' by {reminderDateStr}.",
                        "Refill",
                        "/caregiver/dashboard",
                        cancellationToken);
                }
            }
        }
        if (dueReminders.Count > 0) await db.SaveChangesAsync(cancellationToken);
    }
}
