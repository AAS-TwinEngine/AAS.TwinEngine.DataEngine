using System.Text.Json.Serialization;

namespace AAS.TwinEngine.DataEngine.Api.Description.Responses;

public class ServiceDescriptionDto
{
    [JsonPropertyName("profiles")]
    public IList<string>? Profiles { get; init; }
}
