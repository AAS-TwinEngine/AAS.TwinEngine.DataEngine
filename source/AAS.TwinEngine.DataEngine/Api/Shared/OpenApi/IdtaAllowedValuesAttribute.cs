namespace AAS.TwinEngine.DataEngine.Api.Shared.OpenApi;

/// <summary>
/// Restricts the values documented for an enum parameter to the subset the IDTA-01002 Part 2 specification allows for
/// the operation (e.g. <c>level=core</c> for the <c>$reference</c> content modifier). Documentation only: the values are
/// enforced at runtime by the request validation of the operation.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public sealed class IdtaAllowedValuesAttribute(params string[] values) : Attribute
{
    public IReadOnlyList<string> Values { get; } = values;
}
