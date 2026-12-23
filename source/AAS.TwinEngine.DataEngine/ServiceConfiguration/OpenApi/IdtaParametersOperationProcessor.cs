using System.ComponentModel;
using System.Globalization;
using System.Reflection;

using AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;

using NJsonSchema;

using NSwag;
using NSwag.Generation.Processors;
using NSwag.Generation.Processors.Contexts;

namespace AAS.TwinEngine.DataEngine.ServiceConfiguration.OpenApi;

/// <summary>
/// Documents parameters the way the IDTA-01002 Part 2 OpenAPI files (V3.1.3, <c>Part2-API-Schemas</c>) do:
/// <list type="bullet">
/// <item>IDTA defines exactly one description per parameter name, so a central catalog keeps all endpoints
/// consistent without repeating the text on every action. Parameters that IDTA does not define for an operation
/// explain their DataEngine-specific behaviour through <see cref="DescriptionAttribute"/>.</item>
/// <item>Enum parameters marked with <see cref="IdtaAllowedValuesAttribute"/> only list the values IDTA allows.</item>
/// </list>
/// </summary>
public class IdtaParametersOperationProcessor : IOperationProcessor
{
    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.Ordinal)
    {
        ["aasIdentifier"] = "The Asset Administration Shell’s unique id (UTF8-BASE64-URL-encoded)",
        ["submodelIdentifier"] = "The Submodel’s unique id (UTF8-BASE64-URL-encoded)",
        ["idShortPath"] = "IdShort path to the submodel element (dot-separated)",
        ["limit"] = "The maximum number of elements in the response array",
        ["cursor"] = "A server-generated identifier retrieved from pagingMetadata that specifies from which position the result listing should continue",
        ["assetKind"] = "The Asset's kind (Instance or Type)",
        ["assetType"] = "The Asset's type (UTF8-BASE64-URL-encoded)",
        ["assetIds"] = "A list of specific Asset identifiers. Each Asset identifier is a base64-url-encoded [SpecificAssetId](https://api.swaggerhub.com/domains/Plattform_i40/Part1-MetaModel-Schemas/V3.1.3#/components/schemas/SpecificAssetId)",
        ["idShort"] = "The Asset Administration Shell’s IdShort",
        ["semanticId"] = "The value of the semantic id reference (BASE64-URL-encoded)",
        ["level"] = "Determines the structural depth of the respective resource content",
        ["extent"] = "Determines to which extent the resource is being serialized",
        ["aasIds"] = "The Asset Administration Shells' unique ids (UTF8-BASE64-URL-encoded)",
        ["submodelIds"] = "The Submodels' unique ids (UTF8-BASE64-URL-encoded)",
        ["includeConceptDescriptions"] = "Include Concept Descriptions?"
    };

    private static readonly Dictionary<string, string> RequestBodyDescriptions = new(StringComparer.Ordinal)
    {
        ["assetLinks"] = "A list of specific Asset identifiers"
    };

    public static IReadOnlyDictionary<string, string> ParameterDescriptions => Descriptions;

    public bool Process(OperationProcessorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var operation = context.OperationDescription.Operation;

        foreach (var (parameterInfo, parameter) in context.Parameters)
        {
            var description = parameterInfo.GetCustomAttribute<DescriptionAttribute>()?.Description;
            if (description is not null || Descriptions.TryGetValue(parameter.Name, out description))
            {
                parameter.Description = description;
            }

            if (parameterInfo.GetCustomAttribute<IdtaAllowedValuesAttribute>() is { } allowedValues)
            {
                RestrictValues(parameterInfo, parameter, allowedValues);
            }
        }

        if (operation.RequestBody?.Name is { } bodyName && RequestBodyDescriptions.TryGetValue(bodyName, out var bodyDescription))
        {
            operation.RequestBody.Description = bodyDescription;
        }

        // IDTA omits texts it does not define (e.g. the thumbnail summary), so empty ones are not emitted.
        operation.Summary = string.IsNullOrWhiteSpace(operation.Summary) ? null : operation.Summary;
        operation.Description = string.IsNullOrWhiteSpace(operation.Description) ? null : operation.Description;

        return true;
    }

    private static void RestrictValues(ParameterInfo parameterInfo, OpenApiParameter parameter, IdtaAllowedValuesAttribute allowedValues)
    {
        var schema = new JsonSchema
        {
            Type = JsonObjectType.String,
            Default = parameterInfo.GetCustomAttribute<DefaultValueAttribute>()?.Value is { } defaultValue
                ? Convert.ToString(defaultValue, CultureInfo.InvariantCulture)
                : null
        };

        foreach (var value in allowedValues.Values)
        {
            schema.Enumeration.Add(value);
        }

        parameter.Schema = schema;
    }
}
