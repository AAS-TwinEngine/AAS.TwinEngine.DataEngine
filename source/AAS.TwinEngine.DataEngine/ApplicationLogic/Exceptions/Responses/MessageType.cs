using System.Text.Json.Serialization;

namespace AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

/// <summary>
/// The IDTA-01002 Part 2 <c>MessageTypeEnum</c>.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<MessageType>))]
public enum MessageType
{
    Undefined,
    Info,
    Warning,
    Error,
    Exception
}
