namespace EnterpriseSaaS.Api.Services;

public sealed class AuthRateLimitMiddleware(RequestDelegate next, ILogger<AuthRateLimitMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, RedisRateLimitStore limiter)
    {
        if (context.Request.Path.StartsWithSegments("/api/v1/auth"))
        {
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var isSensitive = context.Request.Path.Value?.Contains("password", StringComparison.OrdinalIgnoreCase) == true;
            var allowed = await limiter.TryAcquireAsync(ip + ":" + context.Request.Path, isSensitive ? 5 : 15, TimeSpan.FromMinutes(1));
            if (!allowed)
            {
                logger.LogWarning("Authentication rate limit exceeded for {RemoteIp} on {Path}", ip, context.Request.Path);
                context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.Response.Headers["Retry-After"] = "60";
                await context.Response.WriteAsJsonAsync(new { message = "Too many attempts. Please wait before trying again." });
                return;
            }
        }

        await next(context);
    }
}