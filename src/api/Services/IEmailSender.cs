namespace EnterpriseSaaS.Api.Services;

public interface IEmailSender
{
    Task SendAsync(string email, string subject, string html, string developmentPreviewUrl, CancellationToken cancellationToken);
}