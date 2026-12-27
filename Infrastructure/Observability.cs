using Serilog;
using Serilog.Context;
using Serilog.Events;
using Serilog.Formatting.Json;

namespace PortfolioApi.Infrastructure;

/// <summary>
/// Builds the process logger: one line per event, JSON in production so a log platform can index
/// it, and a readable template everywhere else.
/// </summary>
public static class LoggingSetup
{
    /// <summary>
    /// Creates the logger the host runs on. <paramref name="configure"/> is how a test adds its own
    /// sink without changing what production writes.
    /// </summary>
    public static Serilog.ILogger Create(IConfiguration configuration, IHostEnvironment environment, Action<LoggerConfiguration>? configure = null)
    {
        var level = ResolveLevel(Environment.GetEnvironmentVariable("LOG_LEVEL") ?? configuration["Logging:LogLevel:Default"]);

        var logger = new LoggerConfiguration()
            .MinimumLevel.Is(level)
            // The framework's own chatter at Information would drown the requests it is meant to
            // sit next to; EF's command log would print every statement.
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithMachineName()
            .Enrich.WithProperty("service", "portfolio-api")
            .Enrich.WithProperty("environment", environment.EnvironmentName);

        if (environment.IsProduction())
        {
            logger.WriteTo.Console(new JsonFormatter());
        }
        else
        {
            logger.WriteTo.Console(
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}");
        }

        configure?.Invoke(logger);

        return logger.CreateLogger();
    }

    private static LogEventLevel ResolveLevel(string? configured) =>
        Enum.TryParse<LogEventLevel>(configured, ignoreCase: true, out var level) ? level : LogEventLevel.Information;
}

/// <summary>
/// Gives every request an id, echoes it back, and puts it on every log line the request writes, so
/// a report of "the call failed" can be joined to the one line that says why.
/// </summary>
public sealed class RequestIdMiddleware(RequestDelegate next)
{
    /// <summary>The request and response header that carries the id.</summary>
    public const string HeaderName = "X-Request-Id";

    private const int MaximumLength = 64;

    /// <summary>Reads or mints the id, then runs the rest of the pipeline inside it.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var incoming = context.Request.Headers[HeaderName].ToString();
        var requestId = IsAcceptable(incoming) ? incoming : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = requestId;
        context.Response.Headers[HeaderName] = requestId;

        using (LogContext.PushProperty("RequestId", requestId))
        {
            await next(context);
        }
    }

    /// <summary>
    /// An id from a caller is kept only when it is short and made of characters that cannot forge a
    /// log line: a header is caller-controlled text and a log is a file.
    /// </summary>
    public static bool IsAcceptable(string value) =>
        value.Length is > 0 and <= MaximumLength &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
}
