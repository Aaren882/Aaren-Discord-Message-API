using System.Text;
using System.Text.Json;
using ExtensionComponents.Tools;
using Component.DiscordEntity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using DiscordMessageAPI.ServiceConnection.WebService;
using ExtensionComponents.Services;
using Components.Entity;

namespace DiscordMessageAPI.Discord;

public class DiscordWorker(
	ILogger<DiscordWorker> logger,
	RVCallbackRegistry callbackRegistry,
	IServiceScopeFactory scopeFactory
) : BackgroundService
{
	private readonly Channel<HandlerContext> channel = Channel.CreateBounded<HandlerContext>(
		new BoundedChannelOptions(100)
		{
			SingleReader = true,
			FullMode = BoundedChannelFullMode.Wait
		}
	);

	public bool TryAddTask(HandlerContext action)
	{
		return channel.Writer.TryWrite(action);
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		var asyncServiceScope = scopeFactory.CreateAsyncScope();
		logger.LogInformation("{Service} service started. HashCode : {HashCode}, Thread : {ThreadID}", nameof(DiscordWorker), channel.GetHashCode(), Environment.CurrentManagedThreadId);

		await foreach (var item in channel.Reader.ReadAllAsync(stoppingToken))
		{
			Exception? exception = null;
			HttpResponseMessage? response = null;
			try
			{
				var method = asyncServiceScope
					.ServiceProvider
					.GetRequiredKeyedService<IDiscordMethod>(item.MethodType);

				response = await SendRequest(item, method, stoppingToken);
			}
			catch (Exception ex)
			{
				exception = ex;
				logger.LogError(ex, "FATAL - Async Task Exception: ");
			}
			finally
			{
				if (response != null)
				{
					Arma3PayloadCallBack callBack = new(item.MethodType.ToString(), $"[{(int)response.StatusCode}]");
					callbackRegistry.Callback(callBack, DllEntry.AssemblyName);
				}
			}
		}
	}

	public static DiscordMessageHeader GetHeader(string header)
	{
		return JsonSerializer.Deserialize(
			header,
			MsgPayload_JsonContext.Default.DiscordMessageHeader
		) ?? throw new InvalidOperationException("The \"DiscordMessageHeader\" payload could not be deserialized.");
	}

	/* private Task<HttpResponseMessage> InternalExecute(HandlerContext handlerContext, IDiscordMethod discordMethod, CancellationToken ct = default)
	{
		var ctx = discordMethod.GetContext(handlerContext.Header, handlerContext.Content);
		logger.LogInformation("Starting execution for handler type \"{Type}\" with message content: \"{Message}\"", handlerContext.MethodType, ctx.Message);
		return SendRequest(ctx, ct);
	} */

	private async Task<HttpResponseMessage> SendRequest(HandlerContext handlerContext, IDiscordMethod discordMethod, CancellationToken ct = default)
	{
		var (HandlerPayload, messageContent) = discordMethod.GetContext(handlerContext.Header, handlerContext.Content);
		// var (HandlerPayload, messageContent) = discordContext;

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

			return await DiscordMsg(HandlerPayload, package, ct);
		}
		finally
		{
			fileStream?.Dispose(); //- Dispose after Task finished.
		}
	}

	private async Task<HttpResponseMessage> DiscordMsg(DiscordMessageHeader handlerPayload, MultipartFormDataContent package, CancellationToken ct = default)
	{
		logger.LogDebug("DiscordMsg => \"handlerPayload\": {data}", handlerPayload);
		logger.LogDebug("DiscordMsg => \"package\": {data}", package);

		try
		{
			var url = Util.DecryptString(handlerPayload.Url);
			var response = (handlerPayload!) switch
			{
				//- Http(s) (Patch) request for Editing Message 
				{ HandlerType: 1 } => await APIRequest.PatchRequest($"https://discord.com/api/webhooks/{url}/messages/{handlerPayload.MessageID}", package, null, ct),
				_ => await APIRequest.PostRequest($"https://discord.com/api/webhooks/{url}", package, null, ct)
			};

			return response;
		}
		catch (CryptographicException ex)
		{
			logger.LogError(ex, "ERROR: Cannot Send Message due to: ");
			throw;
		}
		catch (Exception)
		{
			logger.LogError("ERROR: Cannot Send Message.");
			throw;
		}
	}

	private string BuildEmbedsJson(List<EmbedData> embeds)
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


