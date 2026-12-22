using System.Diagnostics;
using System.Globalization;

namespace AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

public sealed class ErrorResultFactory(TimeProvider timeProvider) : IErrorResultFactory
{
    public Result Create(HttpContext httpContext, int statusCode, string text) => Create(httpContext, statusCode, [text]);

    public Result Create(HttpContext httpContext, int statusCode, IEnumerable<string> texts)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(texts);

        var code = statusCode.ToString(CultureInfo.InvariantCulture);
        var messageType = statusCode >= StatusCodes.Status500InternalServerError ? MessageType.Exception : MessageType.Error;
        var correlationId = GetCorrelationId(httpContext);
        var timestamp = timeProvider.GetUtcNow();

        return new Result
        {
            Messages = [.. texts.Select(text => new Message
            {
                Code = code,
                CorrelationId = correlationId,
                MessageType = messageType,
                Text = text,
                Timestamp = timestamp
            })]
        };
    }

    // The W3C trace id lets clients correlate an error with DataEngine logs and traces.
    private static string GetCorrelationId(HttpContext httpContext)
    {
        var traceId = Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.TraceId.ToHexString() : null;
        var correlationId = string.IsNullOrEmpty(traceId) ? httpContext.TraceIdentifier : traceId;
        return correlationId.Length <= Message.CorrelationIdMaxLength ? correlationId : correlationId[..Message.CorrelationIdMaxLength];
    }
}
