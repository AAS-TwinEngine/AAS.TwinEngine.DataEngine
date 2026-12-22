namespace AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;

/// <summary>
/// Declares the error status codes that the IDTA-01002 Part 2 specification lists for an operation. Each of them,
/// plus the IDTA <c>default</c> response, is documented in the OpenAPI document with the IDTA description and the
/// IDTA <c>Result</c> schema.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class IdtaErrorResponsesAttribute(params int[] statusCodes) : Attribute
{
    public IReadOnlyList<int> StatusCodes { get; } = statusCodes;
}
