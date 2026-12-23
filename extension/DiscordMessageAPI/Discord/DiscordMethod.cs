using System.Text.Json;
using Component.DiscordEntity;
using ExtensionComponents.Tools;

namespace DiscordMessageAPI.Discord;

public enum MethodType
{
	SendJson,
	SendJsonFormat,
	SendMessage
}

public record HandlerContext(MethodType MethodType, string Header, string Content);
public record DiscordContext(DiscordMessageHeader HeaderPayload, DiscordMessage Message);

public interface IDiscordMethod
{
	/// <summary>
	/// Retrieves the context from the provided <see cref="HandlerContext"/> header and content for <see cref="DiscordWorker"/>.
	/// </summary>
	/// <param name="header">The action header that is paring into <see cref="DiscordMessageHeader"/>.</param>
	/// <param name="content">The discord message content that is paring into <see cref="DiscordMessage"/>.</param>
	/// <returns><see cref="DiscordMessage"/> that contents parsed <c>header</c> and <c>content</c>.</returns>
	DiscordContext GetContext(string header, string content);
}

public class JsonDiscordMethod : IDiscordMethod
{
	public DiscordContext GetContext(string header, string content)
	{
		var json = Util.ParseJsonMemory(content);

		var message = JsonSerializer.Deserialize(
			json.Span,
			MsgPayload_JsonContext.Default.DiscordMessage
		) ?? throw new InvalidOperationException("The \"DiscordMessage\" payload could not be deserialized.");

		return new(
			HeaderPayload: DiscordWorker.GetHeader(header),
			Message: message
		);
	}
}
public class JsonFormatDiscordMethod : IDiscordMethod
{
	public DiscordContext GetContext(string header, string content)
	{
		//- ["url","json"]
		var message = JsonSerializer.Deserialize(
			content,
			MsgPayload_JsonContext.Default.DiscordMessage
		) ?? throw new InvalidOperationException("The \"DiscordMessage\" payload could not be deserialized.");

		return new(
			HeaderPayload: DiscordWorker.GetHeader(header),
			Message: message
		);
	}
}
public class RequestDiscordMethod : IDiscordMethod
{
	public DiscordContext GetContext(string header, string content)
	{
		//- [ Handler<int> , Required Payload<object> ]
		var message = JsonSerializer.Deserialize(
			content,
			MsgPayload_JsonContext.Default.DiscordMessage
		) ?? throw new InvalidOperationException("The \"DiscordMessage\" payload could not be deserialized.");

		return new(
			HeaderPayload: DiscordWorker.GetHeader(header),
			Message: message
		);
	}
}
