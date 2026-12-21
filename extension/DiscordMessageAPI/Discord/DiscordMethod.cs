using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Component.DiscordEntity;
using DiscordMessageAPI.ServiceConnection.WebService;
using ExtensionComponents.Tools;
using Microsoft.Extensions.Logging;

namespace DiscordMessageAPI.Discord;

public record HandlerContext(DiscordMethod.MethodType MethodType, string Header, string Content);
public record DiscordContext(DiscordMessageHeader HeaderPayload, DiscordMessage Message);
public abstract class DiscordMethod(ILogger<DiscordMethod> logger)
{
	public enum MethodType
	{
		Json,
		JsonFormat,
		Request
	}

	protected abstract DiscordContext GetContext(string header, string content);
	protected static DiscordMessageHeader GetHeader(string header)
	{
		return JsonSerializer.Deserialize(
			header,
			MsgPayload_JsonContext.Default.DiscordMessageHeader
		) ?? throw new InvalidOperationException("The \"DiscordMessageHeader\" payload could not be deserialized.");
	}

	protected abstract Task Execute(DiscordContext discordContext, CancellationToken ct = default);
	public Task InternalExecute(HandlerContext handlerContext, CancellationToken ct = default)
	{
		return Execute(GetContext(handlerContext.Header, handlerContext.Content), ct);
	}

	protected async Task SendRequest(DiscordContext discordContext, CancellationToken ct = default)
	{
		var (HandlerPayload, messageContent) = discordContext;

		// Discord 2000 character limit
		var content = messageContent.Content;
		var tts = messageContent.Tts;
		var username = messageContent.Username;
		var avatar_Url = messageContent.Avatar_Url;
		var filePath = messageContent.File;
		var embeds = messageContent.Embeds;
		if (content?.Length > 1999) content = content[..1999];

		// Bare bones
		using MultipartFormDataContent package = new();
		package.Add(new StringContent(content ?? ""), "content");
		package.Add(new StringContent($"{tts}"), "tts");

		if (username?.Length > 0) package.Add(new StringContent(username), "username");
		if (avatar_Url?.Length > 0) package.Add(new StringContent(avatar_Url), "avatar_url");
		if (embeds?.Count > 0)
		{
			// Prepare the embeds JSON data
			var embedsJson = BuildEmbedsJson(embeds);
			logger.LogDebug("HandleRequest (embedsJson): {data}", embedsJson);
			package.Add(new StringContent(embedsJson, Encoding.UTF8), "payload_json");
		}

		//- Send File .png
		FileStream? fileStream = null;
		try
		{
			if (filePath?.Length > 0)
			{
				logger.LogDebug("HandleRequest [filePath]: {data}", filePath);
				filePath = Path.GetFullPath(filePath);

				fileStream = new(filePath, new FileStreamOptions
				{
					Mode = FileMode.Open,
					Access = FileAccess.Read,
					Share = FileShare.ReadWrite,
					Options = FileOptions.Asynchronous,
					BufferSize = 4 * 1024
				});
				package.Add(new StreamContent(fileStream), "file", filePath);
			}

			await DiscordMsg(HandlerPayload, package, ct);
		}
		finally
		{
			fileStream?.Dispose(); //- Dispose after Task finished.
		}
	}

	private async Task DiscordMsg(DiscordMessageHeader handlerPayload, MultipartFormDataContent package, CancellationToken ct = default)
	{
		logger.LogDebug("DiscordMsg => \"handlerPayload\": {data}", handlerPayload);
		logger.LogDebug("DiscordMsg => \"package\": {data}", package);

		try
		{
			var url = Util.DecryptString(handlerPayload.Url);
			_ = (handlerPayload!) switch
			{
				//- Http(s) (Patch) request for Editing Message 
				{ HandlerType: 1 } => await APIRequest.PatchRequest($"https://discord.com/api/webhooks/{url}/messages/{handlerPayload.MessageID}", package, null, ct),
				_ => await APIRequest.PostRequest($"https://discord.com/api/webhooks/{url}", package, null, ct)
			};
		}
		catch (CryptographicException ex)
		{
			logger.LogError(ex, "ERROR: Cannot Send Message due to: ");
		}
		catch (Exception)
		{
			logger.LogError(null, "ERROR: Cannot Send Message.");
		}
	}

	protected string BuildEmbedsJson(List<EmbedData> embeds)
	{
		StringBuilder embedsJson = new();
		embedsJson.Append("{ \"embeds\": ");
		logger.LogDebug("BuildEmbedsJson (embeds.Count): {data}", embeds.Count);
		embedsJson.Append(
			JsonSerializer.Serialize(
				embeds,
				MsgPayload_JsonContext.Default.ListEmbedData
			)
		);
		embedsJson.Append('}');

		return embedsJson.ToString();
	}
}
