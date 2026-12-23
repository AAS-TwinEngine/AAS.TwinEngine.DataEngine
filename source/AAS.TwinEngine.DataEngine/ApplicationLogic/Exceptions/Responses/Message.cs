using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AAS.TwinEngine.DataEngine.ApplicationLogic.Exceptions.Responses;

/// <summary>
/// The IDTA-01002 Part 2 <c>Message</c> describing why a request failed
/// (<c>https://admin-shell.io/aas/API/DataTypes/Message/3/1</c>).
/// </summary>
public sealed class Message
{
    public const int CodeMaxLength = 32;
    public const int CorrelationIdMaxLength = 128;

    /// <summary>Technology-dependent status code. DataEngine uses the HTTP status code.</summary>
    [JsonPropertyName("code")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [StringLength(CodeMaxLength, MinimumLength = 1)]
    public string? Code { get; init; }

    /// <summary>Identifier relating this message to logs and traces (the W3C trace id of the request).</summary>
    [JsonPropertyName("correlationId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [StringLength(CorrelationIdMaxLength, MinimumLength = 1)]
    public string? CorrelationId { get; init; }

    [JsonPropertyName("messageType")]
    public required MessageType MessageType { get; init; }

    [JsonPropertyName("text")]
    public required string Text { get; init; }

    [JsonPropertyName("timestamp")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Timestamp { get; init; }
}
