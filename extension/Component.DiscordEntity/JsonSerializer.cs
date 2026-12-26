using System.Text.Json.Serialization;

namespace Component.DiscordEntity;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true, AllowOutOfOrderMetadataProperties = true)] // Optional: Add desired options
[
	JsonSerializable(typeof(DiscordMessageHeader)),
	JsonSerializable(typeof(DiscordMessage)),
	JsonSerializable(typeof(EmbedData)),
	JsonSerializable(typeof(ICollection<EmbedData>)),
	JsonSerializable(typeof(DiscordMessageDto))
]
public partial class MsgPayload_JsonContext : JsonSerializerContext;
