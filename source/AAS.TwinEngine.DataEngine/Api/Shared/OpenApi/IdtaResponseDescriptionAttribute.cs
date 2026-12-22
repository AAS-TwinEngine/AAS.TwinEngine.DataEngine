namespace AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;

/// <summary>
/// Overrides the generic IDTA-01002 Part 2 description of an error response for operations whose IDTA specification
/// defines an operation-specific text (e.g. 405 for the Submodel Repository attachment download).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class IdtaResponseDescriptionAttribute(int statusCode, string description) : Attribute
{
    public int StatusCode { get; } = statusCode;

    public string Description { get; } = description;
}
