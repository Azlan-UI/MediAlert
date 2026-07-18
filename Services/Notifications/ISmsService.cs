using System.Threading.Tasks;

namespace MediAlert.Services.Notifications;

public interface ISmsService
{
    Task SendSmsAsync(string to, string body);
    Task SendWhatsAppAsync(string to, string body);
}
