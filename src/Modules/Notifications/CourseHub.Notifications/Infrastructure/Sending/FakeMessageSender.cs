using Microsoft.Extensions.Logging;

namespace CourseHub.Notifications.Infrastructure.Sending;

/// <summary>Sends a message to a person. A real implementation would send an email.</summary>
internal interface IMessageSender
{
    Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>NTF-03: no real email. The "sent" message only goes to the application log.</summary>
internal sealed class FakeMessageSender(ILogger<FakeMessageSender> logger) : IMessageSender
{
    public Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken)
    {
        logger.LogInformation("FAKE message to {Email}: {Subject}", toEmail, subject);
        return Task.CompletedTask;
    }
}
