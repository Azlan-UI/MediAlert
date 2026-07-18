using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;
using Twilio;
using Twilio.Rest.Api.V2010.Account;
using Twilio.Types;
using System;

namespace MediAlert.Services.Notifications;

public class TwilioSmsService : ISmsService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<TwilioSmsService> _logger;
    private readonly string _accountSid;
    private readonly string _authToken;
    private readonly string _fromPhoneNumber;
    private readonly string _fromWhatsAppNumber;

    public TwilioSmsService(IConfiguration configuration, ILogger<TwilioSmsService> logger)
    {
        _configuration = configuration;
        _logger = logger;

        var twilioSection = _configuration.GetSection("Twilio");
        _accountSid = twilioSection["AccountSid"] ?? string.Empty;
        _authToken = twilioSection["AuthToken"] ?? string.Empty;
        _fromPhoneNumber = twilioSection["FromPhoneNumber"] ?? string.Empty;
        _fromWhatsAppNumber = twilioSection["FromWhatsAppNumber"] ?? string.Empty;

        if (!string.IsNullOrEmpty(_accountSid) && !string.IsNullOrEmpty(_authToken))
        {
            TwilioClient.Init(_accountSid, _authToken);
        }
        else
        {
            _logger.LogWarning("Twilio AccountSid or AuthToken is missing in configuration.");
        }
    }

    public async Task SendSmsAsync(string to, string body)
    {
        if (string.IsNullOrEmpty(_accountSid) || string.IsNullOrEmpty(_authToken) || string.IsNullOrEmpty(_fromPhoneNumber))
        {
            _logger.LogWarning("Twilio SMS is not configured properly. SMS not sent.");
            return;
        }

        try
        {
            // Ensure E.164 format for the recipient if necessary. 
            // We assume the DB holds proper formatting or user provides proper format.
            var message = await MessageResource.CreateAsync(
                body: body,
                from: new PhoneNumber(_fromPhoneNumber),
                to: new PhoneNumber(to)
            );

            _logger.LogInformation("Sent Twilio SMS to {To}. Message SID: {Sid}", to, message.Sid);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Twilio SMS to {To}", to);
        }
    }

    public async Task SendWhatsAppAsync(string to, string body)
    {
        if (string.IsNullOrEmpty(_accountSid) || string.IsNullOrEmpty(_authToken) || string.IsNullOrEmpty(_fromWhatsAppNumber))
        {
            _logger.LogWarning("Twilio WhatsApp is not configured properly. WhatsApp not sent.");
            return;
        }

        try
        {
            var message = await MessageResource.CreateAsync(
                body: body,
                from: new PhoneNumber($"whatsapp:{_fromWhatsAppNumber.Replace("whatsapp:", "")}"),
                to: new PhoneNumber($"whatsapp:{to.Replace("whatsapp:", "")}")
            );

            _logger.LogInformation("Sent Twilio WhatsApp to {To}. Message SID: {Sid}", to, message.Sid);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Twilio WhatsApp to {To}", to);
        }
    }
}
