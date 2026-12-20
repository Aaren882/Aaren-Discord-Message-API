using System.Text.Json;
using System.Text.RegularExpressions;
using ArmaExtension.NET.RV;
using DiscordMessageAPI.Discord;
using ExtensionComponents.Background;
using ExtensionComponents.Entity;
using ExtensionComponents.Tools;
using Microsoft.Extensions.Logging;
using static ExtensionComponents.ExtensionStartup;

namespace DiscordMessageAPI;

public sealed class EntryDelegates : EntryDelegatesBase
{
	private readonly DelegatesTaskResolver DelegatesTaskResolver;
	private readonly DiscordWorker DiscordWorker;

	public EntryDelegates(
		ILogger<EntryDelegates> logger,
		IServiceProvider serviceProvider,
		DiscordWorker discordWorker,
		DelegatesTaskResolver delegatesTaskResolver
	) : base(logger, serviceProvider)
	{
		GetActionsMap<EntryDelegates>();
		DelegatesTaskResolver = delegatesTaskResolver;
		DiscordWorker = discordWorker;
	}

	public override RVResult Execute(in RVMethod method)
	{
		var input = method.GetFunctionBuffer();
		var functionString = method.GetFunctionString();

		//- Trying find the action
		if (!base.Actions.TryGetValue(input, out var action))
		{
			throw new NullReferenceException($"Function \"{functionString}\" is not exist.");
		}

		var argsStringArray = method.GetArgStringArray();
		Logger.LogDebug("[{function}] Function Found! Passing arguments ([{args}], {ArgsCount})", functionString, argsStringArray, argsStringArray.Length);
		return action(base.ServiceProvider, in method, argsStringArray);
	}

	/// <summary>
	/// Initation for Clients (Players)
	/// </summary>
	/// <param name="output"></param>
	/// <param name="args"></param>
	/// <returns></returns>
	internal RVResult Init_Player(in RVMethod method, string[] args)
	{
		if (ExtensionWebhookInit)
		{
			Logger.LogWarning("Trying to re-invoke \"Init_Player\".");
		}
		InitTime = args[0]; //- From Server
		Logger.LogDebug("InitTime => \"{InitTime}\"", InitTime);

		return method.Ok();
	}

	internal RVResult Init_Server(in RVMethod method, string[] args)
	{
		// var webhooksCount = Refresh_Webhooks(output, ["-1"], argCount); //- Get Webhooks

		return Refresh_Webhooks(in method, ["-1"]);
	}
	/// <summary>
	/// Fetch discord webhooks from `Webhooks.json`
	/// </summary>
	/// <param name="output"></param>
	/// <param name="args"></param>
	/// <returns></returns>
	internal RVResult Refresh_Webhooks(in RVMethod method, string[] args)
	{
		var webhookJson = Util.ParseJsonMemory("Webhooks.json");

		ALLWebhooks = JsonSerializer.Deserialize(
			webhookJson.Span,
			WebhooksStorage_JsonContext.Default.WebhooksStorage
        ) ?? throw new InvalidDataException("Failed to deserialize webhooks from \"Webhooks.json.\"");

		// Tracer("Refresh_Webhooks", ALLWebhooks.ToString());
		Logger.LogDebug("[Refresh_Webhooks]: \"{webhooks}\"", ALLWebhooks);

		var webhooksCount = ALLWebhooks.Webhooks.Length;
		var webhookSel = Math.Min(int.Parse(args[0]), webhooksCount - 1);
		ExtensionWebhookInit = true;

		//- Exit if there's no Webhook
		if (webhooksCount == 0)
		{
			throw new Exception("NO WEBHOOK EXIST.");
		}

		// output.Append(webhookSel < 0 // output can be like ["ww", "ww"]
		// 	? $"[[\"{string.Join("\",\"", ALLWebhooks.Webhooks)}\"],\"{InitTime}\"]"
		// 	: $"[\"{ALLWebhooks.Webhooks[webhookSel]}\",\"{InitTime}\"]");

		var result = webhookSel < 0 // output can be like ["ww", "ww"]
			? $"[[\"{string.Join("\",\"", ALLWebhooks.Webhooks)}\"],\"{InitTime}\"]"
			: $"[\"{ALLWebhooks.Webhooks[webhookSel]}\",\"{InitTime}\"]";

		return method.Ok(result, code: webhooksCount);
	}

	/// <summary>
	/// Parses the first JSON string in the specified arguments, converts it to a UTF-32 code point array, and
	/// appends the result to the output.
	/// </summary>
	/// <param name="output">The output builder to which the UTF-32 code point array representation will be appended.</param>
	/// <param name="args">An array of strings containing the arguments. The first element is expected to be a JSON string to
	/// parse.</param>
	/// <param name="argCount">The number of arguments provided in the args array.</param>
	/// <returns>Always returns 1 to indicate successful processing of the first argument.</returns>
	internal RVResult ParseJson(in RVMethod method, string[] args)
	{
		var json = Util.ParseJson(args[0]);
		// output.Append(json);
		return method.Ok(json);
	}

	/// <summary>
	/// Handles a JSON-related command using the specified arguments.
	/// </summary>
	/// <param name="output">The output builder used to construct the command's response. This parameter is not modified by this
	/// method.</param>
	/// <param name="args">An array of command-line arguments to process.</param>
	/// <param name="argCount">The number of arguments provided in the <paramref name="args"/> array.</param>
	/// <returns>Always returns 1 to indicate successful handling of the command.</returns>
	internal RVResult HandlerJson(in RVMethod method, string[] args)
	{
		if (!DelegatesTaskResolver.TryAddTask(DiscordWorker.HandlerJson(args)))
			return method.Fail($"[{nameof(HandlerJson)}] Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
	/// <summary>
	/// Formats the first argument as a JSON string, converts it to a UTF-32 code point array, and appends the
	/// result to the specified output.
	/// </summary>
	/// <param name="output">The output builder to which the formatted UTF-32 code point array will be appended.</param>
	/// <param name="args">An array of arguments, where the first element is expected to be a JSON-formatted string to process.</param>
	/// <param name="argCount">The number of arguments provided in the <paramref name="args"/> array.</param>
	/// <returns>Always returns 1 to indicate successful processing.</returns>
	internal RVResult HandlerJsonFormat(in RVMethod method, string[] args)
	{
		if (!DelegatesTaskResolver.TryAddTask(DiscordWorker.HandlerJsonFormat(args)))
			return method.Fail($"[{nameof(HandlerJsonFormat)}] Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
	/// <summary>
	/// Processes and sends a message using the specified arguments and output builder.
	/// </summary>
	/// <remarks>If the sixth argument contains multiple Unicode code points enclosed in
	/// brackets, they are converted to their corresponding characters before sending the message. This method
	/// does not expect a reply and is intended for asynchronous use.</remarks>
	/// <param name="output">The output builder used to append status or error messages during processing.</param>
	/// <param name="args">An array of strings containing the arguments required to construct and send the message. The array must
	/// contain at least six elements, with the sixth element representing code points or message content.</param>
	/// <param name="argCount">The number of arguments provided in the <paramref name="args"/> array. Must be exactly 8.</param>
	/// <returns>An integer value of 1 if the message is processed and sent successfully.</returns>
	/// <exception cref="Exception">Thrown if <paramref name="argCount"/> is not equal to 8.</exception>
	internal RVResult SendMessage(in RVMethod method, string[] args)
	{
		if (method.Argc != 8) // async without await because we don't expect a reply
			throw new Exception("INCORRECT NUMBER OF ARGUMENTS");

		var codePointStrings = Regex.Replace(args[5], @"[\[\]]", "").Split(',');

		if (codePointStrings.Length > 1)
			args[5] = string.Concat(codePointStrings.Select(cp => char.ConvertFromUtf32(int.Parse(cp))));

		if (!DelegatesTaskResolver.TryAddTask(DiscordWorker.HandleRequest(args)))
			return method.Fail($"[{nameof(SendMessage)}] Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
}
