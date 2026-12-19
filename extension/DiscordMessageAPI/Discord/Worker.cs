using System.Text;
using System.Text.Json;
using DiscordMessageAPI.ServiceConnection.WebService;
using ExtensionComponents.Tools;
using Component.DiscordEntity;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;

namespace DiscordMessageAPI.Discord;

public class DiscordWorker(ILogger<DiscordWorker> logger)
{
	public record Context(
		MsgPayload HandlerPayload,
		DiscordMessage Message
	);
	public Context GetContext(string[] args)
	{
		//- [ Handler<int> , Required Payload<object> ]
		var handlerType = JsonSerializer.Deserialize(
			args[0],
			MsgPayload_JsonContext.Default.MsgPayload
		);

		// Build embeds array
		//- Turn Data into List<List<string>> e.g [ ["TITLE","DESC"] , ["11","22] ]
		ImmutableArray<EmbedData>? embeds = null;
		if (args.Length > 7)
		{
			var embedsData = ParseStringToList(args[6]);
			var fieldsData = ParseStringToList(args[7].Replace("[[]]", ""));

			foreach (var embed in embedsData)
			{
				Resize(embed, 11, "");
				foreach (var field in fieldsData)
				{
					Resize(field, 3, "");
					embed.AddRange(field);
				}
			}
			logger.LogDebug("GetContext (fieldsData): {data}", args[7]);
			//- pass Data into "class Types.EmbedData"
			embeds = embedsData.ConvertAll(data =>
				new EmbedData(data, fieldsData)
			).ToImmutableArray();
		}

		//- Deserialize message
		DiscordMessage msg = new()
		{
			Content = args[1],
			Username = args[2],
			Avatar_Url = args.Length > 3 ? args[3] : string.Empty,
			Tts = args.Length > 4 ? bool.Parse(args[4]) : false,
			File = args.Length > 5 ? args[5] : string.Empty,
			Embeds = embeds
		};

		return new(
			HandlerPayload: handlerType,
			Message: msg
		);
	}
	public async Task HandlerJson(string[] args)
	{
		// var (handlerPayload, message) = GetContext(args);
		// var content = message.Content;
		// var json = Util.ParseJsonMemory(
		// 	content ??
		// 	throw new FileLoadException("Cannot Found Empty File.")
		// );

		var handlerPayload = JsonSerializer.Deserialize(
			args[0],
			MsgPayload_JsonContext.Default.MsgPayload
		);

		//- ["url","json"]
		var json = Util.ParseJsonMemory(args[1]);

		using MultipartFormDataContent package = new();

		package.Add(new ReadOnlyMemoryContent(json), "payload_json");
		await DiscordMsg(handlerPayload, package);
	}
	public async Task HandlerJsonFormat(string[] args)
	{
		// var (handlerPayload, message, _, _) = GetContext(args);
		// var content = message.Content;
		var handlerPayload = JsonSerializer.Deserialize(
			args[0],
			MsgPayload_JsonContext.Default.MsgPayload
		);

		//- ["url","json"]
		var json = args[1];

		using MultipartFormDataContent package = new();
		logger.LogDebug("HandlerJsonFormat: {data}", json);
		package.Add(new StringContent(json, Encoding.UTF8), "payload_json");
		await DiscordMsg(handlerPayload, package);
	}
	public async Task HandleRequest(string[] args)
	{
		var context = GetContext(args);

		var HandlerPayload = context.HandlerPayload;
		var messageContent = context.Message;

		// var content = args[1];
		// var username = args[2];
		// var avatar = args[3];
		// var tts = args[4];

		//- File Stream
		// var filePath = args[5];

		// Discord 2000 character limit
		var content = messageContent.Content;
		var tts = messageContent.Tts;
		var username = messageContent.Username;
		var avatar_Url = messageContent.Avatar_Url;
		var filePath = messageContent.File;
		var embeds = messageContent.Embeds;
		if (content.Length > 1999) content = content[..1999];

		// // Build embeds array
		// //- Turn Data into List<List<string>> e.g [ ["TITLE","DESC"] , ["11","22] ]
		// var embedsData = ParseStringToList(args[6]);
		// var fieldsData = ParseStringToList(args[7].Replace("[[]]", ""));

		// foreach (var embed in embedsData)
		// {
		// 	Resize(embed, 11, "");
		// 	foreach (var field in fieldsData)
		// 	{
		// 		Resize(field, 3, "");
		// 		embed.AddRange(field);
		// 	}
		// }
		// logger.LogDebug("HandleRequest (fieldsData): {data}", args[7]);
		// //- pass Data into "class Types.EmbedData"
		// var embeds = embedsData.ConvertAll(data =>
		// 	new EmbedData(data, fieldsData)
		// ).ToList();

		// Bare bones
		using MultipartFormDataContent package = new();
		package.Add(new StringContent(content), "content");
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

			await DiscordMsg(HandlerPayload, package);
		}
		finally
		{
			fileStream?.Dispose(); //- Dispose after Task finished.
		}
	}

	private async Task DiscordMsg(MsgPayload handlerPayload, MultipartFormDataContent package)
	{
		logger.LogDebug("DiscordMsg => \"handlerPayload\": {data}", handlerPayload);
		logger.LogDebug("DiscordMsg => \"package\": {data}", package);

		//- [ Handler<int> , Required Payload<object> ]
		// var handlerType = JsonSerializer.Deserialize(handlerPayload, MsgPayload_JsonContext.Default.MsgPayload);

		logger.LogDebug("DiscordMsg: {data}", "========================");
		logger.LogDebug("DiscordMsg => \"Url\": {data}", handlerPayload!.Url);
		logger.LogDebug("DiscordMsg => \"HandlerType\": {data}", handlerPayload.HandlerType);
		logger.LogDebug("DiscordMsg => \"MessageID\": {data}", handlerPayload.MessageID!);
		var url = handlerPayload.Url;

		try
		{
			url = Util.DecryptString(url);
			_ = (handlerPayload!) switch
			{
				//- Http(s) (Patch) request for Editing Message 
				{ HandlerType: 1 } => await APIRequest.PatchRequest($"https://discord.com/api/webhooks/{url}/messages/{handlerPayload.MessageID}", package),
				_ => await APIRequest.PostRequest($"https://discord.com/api/webhooks/{url}", package)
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

	private void Resize<T>(List<T> list, int sz, T c)
	{
		var cur = list.Count;
		if (sz < cur)
		{
			list.RemoveRange(sz, cur - sz);
		}
		else if (sz > cur)
		{
			if (sz > list.Capacity) //this bit is purely an optimization, to avoid multiple automatic capacity changes.
				list.Capacity = sz;
			list.AddRange(Enumerable.Repeat(c, sz - cur));
		}
	}

	//- Translating Data
	private List<List<string>> ParseStringToList(string input)
	{
		List<List<string>> result = [];

		if (!input.StartsWith("[[") || !input.EndsWith("]]")) return result;

		input = input.Substring(2, input.Length - 4);
		var innerLists = input.Split(
			["],["],
			StringSplitOptions.None
		);

		foreach (var innerList in innerLists)
		{
			var elements = innerList.Split(',')
				.Select(e => e.Trim(' '));

			var innerResult = elements.Select(
				element => element.Trim('"', '[', ']')
			).ToList();

			result.Add(innerResult);
		}

		return result;
	}

	private string BuildEmbedsJson(ICollection<EmbedData> embeds)
	{
		StringBuilder embedsJson = new();
		embedsJson.Append("{ \"embeds\": ");
		logger.LogDebug("BuildEmbedsJson (embeds.Count): {data}", embeds.Count);
		embedsJson.Append(
			JsonSerializer.Serialize(
				embeds,
				MsgPayload_JsonContext.Default.ICollectionEmbedData
			)
		);
		embedsJson.Append('}');

		return embedsJson.ToString();
	}
}
