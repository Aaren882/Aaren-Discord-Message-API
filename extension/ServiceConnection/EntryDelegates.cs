using System.Text.Json;
using System.Threading.Channels;
using ArmaExtension.NET.RV;
using Components.Entity;
using DiscordMessageAPIService.Service;
using ExtensionComponents.Entity;
using ExtensionComponents.Tools;
using Microsoft.Extensions.Logging;
using ServiceConnection.WebService;
using ServiceConnectionUtil = ServiceConnection.Tools.Util;

#pragma warning disable CA1822
namespace ServiceConnection;

public sealed class EntryDelegates : EntryDelegatesBase
{
	private readonly Channel<Func<Task>> channel = Channel.CreateBounded<Func<Task>>(100);
	private readonly ServiceStartup ServiceStartup;
	private readonly ServiceInteractions ServiceInteractions;
	private readonly RVCallbackRegistry CallbackRegistry;
	private string RptDir => ServiceInteractions.RPTFileDirectory;

	public EntryDelegates(
		ILogger<EntryDelegates> logger,
		IServiceProvider serviceProvider,
		ServiceStartup serviceStartup,
		ServiceInteractions serviceInteractions,
		RVCallbackRegistry callbackRegistry
	) : base(logger, serviceProvider)
	{
		GetActionsMap<EntryDelegates>();
		ServiceStartup = serviceStartup;
		ServiceInteractions = serviceInteractions;
		CallbackRegistry = callbackRegistry;
		Task.Run(() => ChannelExecuteLoopAsync());
	}

	private async Task ChannelExecuteLoopAsync()
	{
		await foreach (var item in channel.Reader.ReadAllAsync())
		{
			await item();
		}
	}
	private bool TryAddTask(Func<Task> action)
	{
		return channel.Writer.TryWrite(action);
	}

	internal RVResult GetDirectoryFileNames(in RVMethod method, string[] args)
	{
		// var path = args[0];
		Logger.LogDebug("Getting directory file names for path: {Path}", args);

		var fileNames = ServiceConnectionUtil.GetDirectoryFileNames("profiles");

		return method.Ok($"[\"{string.Join("\",\"", fileNames)}\"]", code: fileNames.Count);
	}

	internal RVResult GetDirectoryFilesDateTime(in RVMethod method, string[] args)
	{
		var fileInfos = ServiceConnectionUtil.GetFilesFileInfos(args)
			.Select(x =>
				((DateTimeOffset)x.LastWriteTime).ToUnixTimeSeconds()
			).ToArray();

		return method.Ok($"[\"{string.Join("\",\"", fileInfos)}\"]", code: fileInfos.Length);
	}
	internal RVResult UpdateRptDirectory(in RVMethod method, string[] args)
	{
		var profileName = args[0] ?? throw new ArgumentException("Profile name must be provided.");
		var profileConfig = ServiceInteractions.GetServiceProfile(profileName);

		var rptDir = profileConfig.RPT_Directory
			?? ServiceInteractions.DefaultRPTFileDirectory
			?? throw new NullReferenceException("RPT_Directory must be defined in the profile configuration or the default settings (Secret.json).");

		ServiceInteractions.RPTFileDirectory = rptDir;
		ServiceInteractions.RPTFile = ServiceInteractions.GetCurrentRpt();
		// ServiceStartup.RptFileDirectory = ServiceInteractions.GetCurrentRpt();
		Logger.LogInformation("Update RPT File : {RptDir}", RptDir);

		//- Callback
		var configString = JsonSerializer.Serialize(
			profileConfig,
			ProfileConfigurationJsonSerializerContext.Default.ProfileConfiguration
		);

		Arma3PayloadCallBack profileUpdated = new(
			Function: "RptDirectoryUpdated",
			Data: configString
		);
		CallbackRegistry.Callback(profileUpdated);
		// CallExtensionCallback(profileUpdated);

		return method.Ok(rptDir);
	}
	internal RVResult GetCurrentRpt(in RVMethod method, string[] args)
	{
		return method.Ok(ServiceInteractions.RPTFile);
	}

	/// <summary>
	/// Setup Websocket Connection to backend service
	/// </summary>
	/// <param name="output"></param>
	/// <param name="args"></param>
	/// <param name="argCount"></param>
	/// <returns></returns>
	/// <exception cref="Exception"></exception>
	internal RVResult ConnectWebSocket(in RVMethod method, string[] args)
	{
		var accessName = args[0];
		var profileName = args[1];

		ArgumentNullException.ThrowIfNull(accessName);
		ArgumentNullException.ThrowIfNull(profileName);

		if (!TryAddTask(() => ServiceStartup.InitializeAsync(accessName, profileName)))
			return method.Fail("Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
	/// <summary>
	/// Disrupt current WebSocket connection
	/// </summary>
	/// <param name="output"></param>
	/// <param name="args"></param>
	/// <param name="argCount"></param>
	/// <returns></returns>
	internal RVResult DisconnectWebSocket(in RVMethod method, string[] args)
	{
		if (!TryAddTask(() => ServiceStartup.ShutdownAsync()))
			return method.Fail("Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
	/// <summary>
	/// Reconnect Websocket relay
	/// </summary>
	/// <param name="output"></param>
	/// <param name="args"></param>
	/// <param name="argCount"></param>
	/// <returns></returns>
	internal RVResult ReconnectWebSocket(in RVMethod method, string[] args)
	{
		var profilePayload = args[0];

		if (!TryAddTask(() => ServiceInteractions.ReconnectWebSocket(profilePayload)))
			return method.Fail("Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}

	/// <summary>
	/// Sends a message via WebSocket to the backend service.
	/// </summary>
	/// <param name="output"></param>
	/// <param name="args"></param>
	/// <param name="argCount"></param>
	/// <returns></returns>
	internal RVResult SendWebSocketMessage(in RVMethod method, string[] args)
	{
		var message = args[0];

		if (!TryAddTask(async () => await ServiceInteractions.SendWebSocketMessage(message)))
			return method.Fail("Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
	/*internal RVResult SendWebSocketRPT(in RVMethod method, string[] args)
	{
		var lastestRpt= Util.GetLatestFile(ServiceInteractions.RPTDirectory);
		output.Append(lastestRpt); //- Return lastest Rpt directory

		ServiceInteractions.SendWebSocketBinary(lastestRpt, args[0]);
		ServiceInteractions.WebSocketTrafficWriter(task);

		return 1;
	}*/
	internal RVResult SendWebSocketBinaries(in RVMethod method, string[] args)
	{
		if (string.IsNullOrEmpty(args[0]))
		{
			throw new NullReferenceException("Argument [0] cannot be null or empty.");
		}

		var binaryDict = JsonSerializer.Deserialize(args[0], ExtensionSerializable.Default.DictionaryStringString)
			?? throw new NullReferenceException("Binary dictionary is null");

		if (!TryAddTask(() => ServiceInteractions.SendWebSocketBinaries(binaryDict)))
			return method.Fail("Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
	internal RVResult SendWebSocketRptLines(in RVMethod method, string[] args)
	{
		if (!method.TryParseArg<int>(0, out var linesCount))
			throw new Exception("INCORRECT NUMBER OF ARGUMENTS");

		ServiceInteractions.SendWebSocketRptLines(RptDir, linesCount);

		return method.Ok();
	}
	internal RVResult SendWebSocketBinariesFromAssemblyDirectory(in RVMethod method, string[] args)
	{
		var binaryDict = JsonSerializer.Deserialize(args[0], ExtensionSerializable.Default.DictionaryStringString)
			?? throw new Exception("INVALID ARGUMENT. (Dictionary for binaries is null)");

		foreach (var (key, value) in binaryDict)
			binaryDict[key] = Path.Combine(Util.AssemblyPath, value);

		if (!TryAddTask(() => ServiceInteractions.SendWebSocketBinaries(binaryDict)))
			return method.Fail("Cannot Add a new request to EntryDelegates.Channel");

		return method.Ok();
	}
}
