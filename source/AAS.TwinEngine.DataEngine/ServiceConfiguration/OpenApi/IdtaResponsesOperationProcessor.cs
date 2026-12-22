using System.Globalization;
using System.Net.Mime;
using System.Reflection;

using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;
using AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

using Microsoft.AspNetCore.Mvc;

using Namotion.Reflection;

using NJsonSchema;

using NSwag;
using NSwag.Generation.Processors;
using NSwag.Generation.Processors.Contexts;

namespace AAS.TwinEngine.DataEngine.ServiceConfiguration.OpenApi;

/// <summary>
/// Documents the responses of an operation the way the IDTA-01002 Part 2 OpenAPI files do:
/// <list type="bullet">
/// <item>every error status code declared via <see cref="IdtaErrorResponsesAttribute"/> and the <c>default</c>
/// response use the IDTA description and the IDTA <see cref="Result"/> schema, with an example payload;</item>
/// <item>success responses take their description from <see cref="ProducesResponseTypeAttribute.Description"/>.</item>
/// </list>
/// </summary>
public class IdtaResponsesOperationProcessor : IOperationProcessor
{
    public const string DefaultResponseKey = "default";

    private const string ExampleCorrelationId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private static readonly DateTimeOffset ExampleTimestamp = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Dictionary<int, IdtaErrorResponse> ErrorResponses = new()
    {
        [StatusCodes.Status400BadRequest] = new("Bad Request, e.g. the request parameters of the format of the request body is wrong.", "Invalid User Input."),
        [StatusCodes.Status401Unauthorized] = new("Unauthorized, e.g. the server refused the authorization attempt.", "Access to the requested service is unauthorized."),
        [StatusCodes.Status403Forbidden] = new("Forbidden", "Access to the requested resource is forbidden."),
        [StatusCodes.Status404NotFound] = new("Not Found", "Submodel not found. ID : https://example.com/ids/sm/1234_5678"),
        [StatusCodes.Status405MethodNotAllowed] = new("Method Not Allowed, the server does not offer this method for the client", "The requested method is not allowed for this resource."),
        [StatusCodes.Status409Conflict] = new("Conflict, a resource which shall be created exists already. Might be thrown if an object with the same id (for Identifiables) or idShort (for Referables within the same Container Element or Submodel) is contained in a POST request.", "The resource already exists."),
        [StatusCodes.Status500InternalServerError] = new("Internal Server Error", "An unexpected error occurred while processing your request."),
        [StatusCodes.Status501NotImplemented] = new("Method Not Implemented by the server", "Requested Operation Not Supported.")
    };

    // ServiceUnavailableException texts name the unavailable dependency (Plugin, Registry or Repository).
    private static readonly IdtaErrorResponse DefaultResponse = new("Default error handling for unmentioned status codes", "Plugin");

    public static IReadOnlyCollection<int> SupportedStatusCodes => ErrorResponses.Keys;

    public bool Process(OperationProcessorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var responses = context.OperationDescription.Operation.Responses;
        ApplySuccessDescriptions(context.MethodInfo, responses);

        var attribute = context.MethodInfo.GetCustomAttribute<IdtaErrorResponsesAttribute>();
        if (attribute is null)
        {
            return true;
        }

        var resultSchema = context.SchemaGenerator.GenerateWithReferenceAndNullability<JsonSchema>(
            typeof(Result).ToContextualType(), isNullable: false, context.SchemaResolver);

        var descriptionOverrides = context.MethodInfo.GetCustomAttributes<IdtaResponseDescriptionAttribute>()
                                          .ToDictionary(a => a.StatusCode, a => a.Description);

        foreach (var statusCode in attribute.StatusCodes.Order())
        {
            if (!ErrorResponses.TryGetValue(statusCode, out var errorResponse))
            {
                throw new InvalidOperationException(
                    $"Status code {statusCode} on {context.MethodInfo.DeclaringType?.Name}.{context.MethodInfo.Name} is not an IDTA-01002 error response.");
            }

            if (descriptionOverrides.TryGetValue(statusCode, out var description))
            {
                errorResponse = errorResponse with { Description = description };
            }

            responses[statusCode.ToString(CultureInfo.InvariantCulture)] = CreateErrorResponse(errorResponse, statusCode, resultSchema);
        }

        // The IDTA default response documents every other status code the service may return (e.g. 408, 413, 503).
        _ = responses.Remove(DefaultResponseKey);
        responses[DefaultResponseKey] = CreateErrorResponse(DefaultResponse, StatusCodes.Status503ServiceUnavailable, resultSchema);

        return true;
    }

    private static void ApplySuccessDescriptions(MethodInfo method, IDictionary<string, OpenApiResponse> responses)
    {
        foreach (var attribute in method.GetCustomAttributes<ProducesResponseTypeAttribute>())
        {
            if (!string.IsNullOrWhiteSpace(attribute.Description) &&
                responses.TryGetValue(attribute.StatusCode.ToString(CultureInfo.InvariantCulture), out var response))
            {
                response.Description = attribute.Description;
            }
        }
    }

    private static OpenApiResponse CreateErrorResponse(IdtaErrorResponse errorResponse, int exampleStatusCode, JsonSchema resultSchema)
    {
        var response = new OpenApiResponse { Description = errorResponse.Description };
        response.Content[MediaTypeNames.Application.Json] = new OpenApiMediaType
        {
            Schema = resultSchema,
            Example = CreateExample(exampleStatusCode, errorResponse.ExampleText)
        };

        return response;
    }

    // Mirrors the payload produced by ErrorResultFactory so the documented example matches the runtime response.
    private static Dictionary<string, object> CreateExample(int statusCode, string text) => new()
    {
        ["messages"] = new[]
        {
            new Dictionary<string, object>
            {
                ["code"] = statusCode.ToString(CultureInfo.InvariantCulture),
                ["correlationId"] = ExampleCorrelationId,
                ["messageType"] = (statusCode >= StatusCodes.Status500InternalServerError ? MessageType.Exception : MessageType.Error).ToString(),
                ["text"] = text,
                ["timestamp"] = ExampleTimestamp.ToString("O", CultureInfo.InvariantCulture)
            }
        }
    };

    private sealed record IdtaErrorResponse(string Description, string ExampleText);
}
