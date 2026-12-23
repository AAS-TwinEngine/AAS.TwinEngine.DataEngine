using System.Text.Json.Serialization;

namespace AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

/// <summary>
/// The IDTA-01002 Part 2 <c>Result</c> object returned with every failed request
/// (see "General Result Object", <c>https://admin-shell.io/aas/API/DataTypes/Result/3/1</c>).
/// </summary>
public sealed class Result
{
    [JsonPropertyName("messages")]
    public required IReadOnlyList<Message> Messages { get; init; }
}
