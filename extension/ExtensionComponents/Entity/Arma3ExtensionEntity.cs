using System.Text.Json.Serialization;

namespace ExtensionComponents.Entity;

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true, AllowOutOfOrderMetadataProperties = true)] // Optional: Add desired options
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class ExtensionSerializable : JsonSerializerContext;
