using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace EnterpriseSaaS.Api.Services;

public sealed class ResendEmailSender(
    HttpClient http,
    IConfiguration configuration,
    IWebHostEnvironment environment,
    ILogger<ResendEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string email, string subject, string html, string developmentPreviewUrl, CancellationToken cancellationToken)
    {
        var apiKey = configuration["RESEND_API_KEY"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            if (environment.IsDevelopment())
            {
                logger.LogInformation("Email preview for {Email}: {Subject}. Development link: {PreviewUrl}", email, subject, developmentPreviewUrl);
                return;
            }

            throw new InvalidOperationException("RESEND_API_KEY must be configured to send transactional email outside Development.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(new
        {
            from = configuration["EMAIL_FROM"] ?? "Enterprise SaaS <onboarding@resend.dev>",
            to = new[] { email },
            subject,
            html
        });

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogError("Transactional email provider returned {StatusCode}: {Response}", (int)response.StatusCode, body);
            response.EnsureSuccessStatusCode();
        }
    }
}