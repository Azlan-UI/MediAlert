namespace MediAlert.Utils;

public static class TimeUtils
{
    // The live server runs on UTC. Since the user is in PKT (UTC+5),
    // we use this helper to ensure all times (reminders, marking status) are evaluated in PKT.
    public static DateTime GetLocalNow() => DateTime.UtcNow.AddHours(5);
    
    public static DateTime GetLocalToday() => GetLocalNow().Date;
}
