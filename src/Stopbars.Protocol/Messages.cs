using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stopbars.Protocol;

public enum Role { Controller, Pilot }

public enum StopbarState { On, Off }

/// <summary>Envelope shared by all messages. Unknown JSON fields are ignored (forward compatible).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", IgnoreUnrecognizedTypeDiscriminators = false)]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Auth), "auth")]
[JsonDerivedType(typeof(Subscribe), "subscribe")]
[JsonDerivedType(typeof(Snapshot), "snapshot")]
[JsonDerivedType(typeof(SetStopbar), "set_stopbar")]
[JsonDerivedType(typeof(StopbarStateChanged), "stopbar_state")]
[JsonDerivedType(typeof(ControllerStatus), "controller_status")]
[JsonDerivedType(typeof(ErrorMessage), "error")]
public abstract record Message
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("v")] public int V { get; init; } = CurrentVersion;
    public string Airport { get; init; } = "";
    public DateTimeOffset Ts { get; init; } = DateTimeOffset.UtcNow;
}

public record Hello(Role Role, string ClientVersion) : Message;
public record Auth(string Token, string Callsign) : Message;
public record Subscribe : Message;
public record StopbarEntry(string Id, StopbarState State);
public record Snapshot(int DataVersion, long Seq, List<StopbarEntry> Stopbars) : Message;
public record SetStopbar(string StopbarId, StopbarState State) : Message;
public record StopbarStateChanged(string StopbarId, StopbarState State, long Seq) : Message;
public record ControllerStatus(bool Online) : Message;
public record ErrorMessage(string Code, string Text) : Message;

public static class Codec
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowOutOfOrderMetadataProperties = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize(Message m) => JsonSerializer.Serialize(m, Options);

    /// <summary>Parses a message. Every kind of bad input (no/unknown type, wrong shape, null) ends as a JsonException, so callers need one catch.</summary>
    public static Message Deserialize(string json)
    {
        try { return JsonSerializer.Deserialize<Message>(json, Options) ?? throw new JsonException("null message"); }
        catch (NotSupportedException e) { throw new JsonException("unsupported message: " + e.Message, e); }   // missing/unknown type discriminator
    }
}
