using System.Net.Http.Headers;
using System.Net.Mime;
using System.Net.WebSockets;
using System.Text.Json;
using Components.Entity;
using DiscordMessageAPI.ServiceConnection.WebService;
using Microsoft.Extensions.Logging;
using Util = ServiceConnection.Tools.Util;
using ExtensionUtil = ExtensionComponents.Tools.Util;
using ExtensionComponents.Services;
using ServiceConnection.WebSocket;
using Microsoft.Extensions.DependencyInjection;

namespace ServiceConnection.WebService;

#pragma warning disable CDT1004
public sealed class ServiceInteractions
{
	private const string Secret = "secret.json";
	private readonly ILogger<ServiceInteractions> Logger;
	private readonly RVCallbackRegistry CallbackRegistry;
	private readonly IServiceScopeFactory ScopeFactory;
	private AsyncServiceScope? ServiceScope;
	private WebsocketClient? _WsClient;
	public bool HasConnection => _WsClient?.HasConnection is true;
	public WebsocketClient? WsClient
	{
		get => _WsClient;
		set
		{
			if (value == null)
			{
				// Only dispose the client if it has connection/is active, 
				// to prevent protocol-close exceptions on unstarted clients.
				if (_WsClient?.HasConnection is true)
					_WsClient?.Dispose();

				// Always dispose the ServiceScope and clear references.
				ServiceScope?.Dispose();
				ServiceScope = null;
				_WsClient = null;
			}
			_WsClient = value;
		}
	}
	private Arma3ServiceSecret? _ServiceSecret;
	private Arma3ServiceSecret ServiceSecret
	{
		get => _ServiceSecret ?? throw new InvalidOperationException("ServiceSecret has not been initialized.");
		set
		{
			_ServiceSecret = value ?? throw new ArgumentNullException(nameof(value), "The ServiceSecret value provided must not be null.");
			RPTFileDirectory = Path.GetFullPath(value.RPT_Directory);
		}
	}

	internal string AccessName { get; private set; } = "";

	public event Action<RVCallbackRegistry, ProfileConfiguration, IdentityRolesReturnPayload> ServiceAccessResult = (callbackRegistry, configuration, authTokenPayload) =>
	{
		var returnPayloadString = JsonSerializer.Serialize(
			authTokenPayload,
			IdentityRolesPayloadJsonSerializerContext.Default.IdentityRolesReturnPayload
		);

		Arma3PayloadCallBack serviceAccessResult = new(
			Function: "ServiceAccessResult",
			Data: $$"""
			{
				"Success": "{{authTokenPayload is not { AuthToken: null }}}",
				"Return": {{returnPayloadString}},
			}
			"""
		);
		callbackRegistry.Callback(serviceAccessResult);

		var configString = JsonSerializer.Serialize(
			configuration,
			ProfileConfigurationJsonSerializerContext.Default.ProfileConfiguration
		);

		Arma3PayloadCallBack profileUpdated = new(
			Function: "ProfileUpdated",
			Data: configString
		);
		callbackRegistry.Callback(profileUpdated);
	};

	public string? RPTFile;
	private string? _RPTFileDirectory;
	public string RPTFileDirectory
	{
		get => _RPTFileDirectory ?? DefaultRPTFileDirectory;
		set => _RPTFileDirectory = value;
	}

	public string DefaultRPTFileDirectory
	{
		get => ServiceSecret.RPT_Directory
			?? throw new DirectoryNotFoundException("The \"RPTDirectory\" path was not initialized or found correctly.");
	}

	public ServiceInteractions(
		ILogger<ServiceInteractions> logger,
		RVCallbackRegistry callbackRegistry,
		IServiceScopeFactory scopeFactory
	)
	{
		Logger = logger;
		CallbackRegistry = callbackRegistry;
		ScopeFactory = scopeFactory;

		//- Try to parse secret
		try
		{
			ServiceSecret = GetServiceSecret();
			RPTFile = GetCurrentRpt(); //- Set RPT directory
			logger.LogInformation("Registered RPT File : {Directory}", RPTFile);
		}
		catch (FileNotFoundException ex)
		{
			logger.LogError("Cannot parse \"{Secret}\". Please make sure it's setup properly: {message}.", Secret, ex.Message);
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Something went wrong when parsing \"{Secret}\": ", Secret);
		}
	}

	public async Task EstablishWebSocketConnection(string accessName, string profilePayload)
	{
		if (HasConnection)
		{
			Logger.LogWarning("WebSocket connection already established.");
			return;
		}
		//- Fetch secret
		ServiceSecret = GetServiceSecret();

		//- Create new Scope for new WebSocket connection
		ServiceScope = ScopeFactory.CreateAsyncScope();
		WsClient = ServiceScope.Value.ServiceProvider.GetRequiredService<WebsocketClient>();

		WsClient.Connected += () =>
		{
			Arma3PayloadCallBack callBack = new(
				Function: "ConnectionChanged",
				Data: "[true]"
			);
			CallbackRegistry.Callback(callBack);
		};
		WsClient.Disconnected += () =>
		{
			Arma3PayloadCallBack callBack = new(
				Function: "ConnectionChanged",
				Data: "[false]"
			);
			CallbackRegistry.Callback(callBack);
		};
		WsClient.ClientWebSocketPayloadProcessor.MessageReceived += (message) => CallbackRegistry.Callback(message);

		var (profileConfig, tokenPayload) = await GetAccessToken(accessName, profilePayload);
		await WsClient.StartAsync(ServiceSecret.WebSocketServiceUri, tokenPayload.AuthToken);

		//- Send Profile Configs
		if (tokenPayload.IsDifferent || tokenPayload.IsDifferent)
		{
			await SendWebSocketUpdateAndSaveProfile(profileConfig.Configuration);
		}
	}
	public async Task DisconnectWebSocket()
	{
		if (!HasConnection)
		{
			Logger.LogWarning("WebSocket connection not established, skipping disconnection.");
			return;
		}
		await WsClient!.CloseAsync();
		WsClient = null;
	}
	public async Task ReconnectWebSocket(string profilePayload)
	{
		await DisconnectWebSocket();
		await EstablishWebSocketConnection(AccessName, profilePayload);
	}
	public ValueTask SendWebSocketMessage(string messageJson)
		=> SendWebSocketMessageAsync(messageJson);

	internal ValueTask SendWebSocketMessageAsync(string messageJson)
	{
		ArgumentNullException.ThrowIfNull(WsClient);
		return WsClient.SendAsync(messageJson, WebSocketMessageType.Text, true);
	}

	public ValueTask SendWebSocketMessage(ReadOnlyMemory<byte> message)
		=> SendWebSocketMessageAsync(message);

	internal ValueTask SendWebSocketMessageAsync(ReadOnlyMemory<byte> message)
	{
		ArgumentNullException.ThrowIfNull(WsClient);
		return WsClient.SendAsync(message, WebSocketMessageType.Text, true);
	}

	public async Task SendWebSocketBinaries(Dictionary<string, string> binaryDict)
	{
		Logger.LogInformation("Start Sending binaries.");
		foreach (var (directoryPrefix, filePath) in binaryDict)
		{
			Logger.LogInformation("Binary : [Prefix - {Prefix}, {Path}]", directoryPrefix, filePath);
			await SendWebSocketBinary(filePath, directoryPrefix);
		}
		Logger.LogInformation("End of Sending binaries.");
	}
	private async Task SendWebSocketUpdateAndSaveProfile(Arma3ClientProfileConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(WsClient);
		Logger.LogInformation("Sending profileConfig.");

		var fileList = configuration.GetTemplateFileList(ExtensionUtil.AssemblyPath);
		var payloadBinaries = configuration.ToPayloadBinaryList(ExtensionUtil.AssemblyPath);
		Arma3PayloadUpdateDB payloadUpdateDB = new(
			new UpdateAndSaveProfile(payloadBinaries, configuration)
		);

		var configByte = payloadUpdateDB.ToJsonBytes();
		await WsClient.SendAsync(configByte, WebSocketMessageType.Text, true);

		foreach (var (payloadBinary, index) in payloadBinaries.Select((v, i) => (v, i)))
		{
			var filePath = fileList[index];
			await WsClient.SendBinaryAsync(AccessName, filePath, payloadBinary);
		}
		Logger.LogInformation("profileConfig Sent.");
	}

	public void SendWebSocketRptLines(string filePath, int linesCount)
	{
		Logger.LogInformation("Sending RPT \"{LinesNum}\" lines", linesCount);
		var fileInfo = new FileInfo(filePath);
		var metadata = new Arma3PayloadRptLine
		(
			fileInfo.Name,
			fileInfo.CreationTime
		);

		/* SocketLocalWorker.WebSocketTrafficWriter(
			metadata,
			() => WsClient.SendRptLinesAsync(filePath, linesCount)
		); */
	}
	public async Task SendWebSocketBinary(string filePath, string directoryPrefix)
	{
		ArgumentNullException.ThrowIfNull(WsClient);
		FileInfo fileInfo = new(filePath);
		Logger.LogInformation("Sending binary file \"{FileName}\"", fileInfo.Name);

		// Send Metadata (as text message)
		Arma3PayloadBinary metadata = new
		(
			fileInfo.Name,
			fileInfo.Length,
			fileInfo.CreationTime,
			directoryPrefix
		);

		var bytes = metadata.ToJsonBytes();
		await WsClient.SendAsync(bytes, WebSocketMessageType.Binary, true);
		await WsClient.SendBinaryAsync(AccessName, filePath, metadata);
	}

	/// <summary>
	/// This method securely authenticates with a backend service using credentials from a configuration file to obtain a temporary access token for making further API calls.
	/// </summary>
	private async Task<(ProfileConfiguration, IdentityRolesReturnPayload)> GetAccessToken(string accessName, string profileName)
	{
		if (string.IsNullOrEmpty(AccessName) || accessName != AccessName)
			AccessName = accessName;

		var profileConfig = GetServiceProfile(profileName);

		//- Send Request for access token
		var payload = new IdentityRolesPayload
		{
			Identity = new IdentityInfo
			{
				AccessName = AccessName,
				Role = Role.GameServer
			},
			ExpireMinute = 15,
			ProfileDateOffsets = profileConfig.GetDateOffsets()
		};
		var jsonPayload = JsonSerializer.SerializeToUtf8Bytes(
			payload,
			IdentityRolesPayloadJsonSerializerContext.Default.IdentityRolesPayload
		);

		const int MaxRetry = 5;
		for (int i = 1; i < MaxRetry + 1; i++)
		{
			var retrySeconds = Math.Pow(i, 2);
			var nextRetrySeconds = Math.Pow(i + 1, 2);

			var waitSpan = TimeSpan.FromSeconds(retrySeconds);
			await Task.Delay(waitSpan);

			byte[]? ResponseContentBytes = null;
			try
			{
				using ReadOnlyMemoryContent content = new(jsonPayload);
				content.Headers.ContentType = new(MediaTypeNames.Application.Json);
				using var response = await APIRequest.PostRequest(
					ServiceSecret.ServiceUri + "/api/token",
					content: content,
					authHeader: new AuthenticationHeaderValue(
						"Bearer",
						ServiceSecret.Secret.ApiKey
					)
				);

				if (!response.IsSuccessStatusCode)
				{
					Logger.LogWarning(
						"({Retry}/{MaxRetry}) API request failed with status code: {StatusCode}({ReasonPhrase}). Retrying after {RetrySeconds} Seconds...",
						i,
						MaxRetry,
						response.StatusCode,
						response.ReasonPhrase,
						nextRetrySeconds
					);
					continue;
				}

				//- Get the response content
				ResponseContentBytes = await response.Content.ReadAsByteArrayAsync();
				ArgumentNullException.ThrowIfNull(ResponseContentBytes);
			}
			catch (ArgumentNullException)
			{
				Logger.LogError(
					"({Retry}/{MaxRetry}) API empty response Content. Retrying after {RetrySeconds} Seconds...",
					i,
					MaxRetry,
					nextRetrySeconds
				);
				continue;
			}
			catch (HttpRequestException ex)
			{
				Logger.LogError(
					"({Retry}/{MaxRetry}) API request failed due to \"{Reason}\".\n Retrying after {RetrySeconds} Seconds...",
					i,
					MaxRetry,
					ex.Message,
					nextRetrySeconds
				);
				continue;
			}

			//- Get the Token
			var authTokenPayload = JsonSerializer.Deserialize(
				ResponseContentBytes,
				IdentityRolesPayloadJsonSerializerContext.Default.IdentityRolesReturnPayload
			);
			Logger.LogTrace("Token Manager (result) : {TokenPayload}", authTokenPayload);
			Logger.LogTrace("profileConfig (result) : {profileConfig}", profileConfig);

			//- Established Socket Connection
			ServiceAccessResult.Invoke(CallbackRegistry, profileConfig, authTokenPayload);

			return (profileConfig, authTokenPayload);
		}

		throw new InvalidOperationException("All retry failed.");
	}
	public ProfileConfiguration GetServiceProfile(string profileName)
	{
		var filePath = Path.Combine(ExtensionUtil.AssemblyPath, "profiles", profileName + ".json");
		Logger.LogInformation("Profile \"{Profile}\" file - {Path}", profileName, Path.GetFullPath(filePath));

		var profileString = ExtensionUtil.ParseJson(filePath)
			?? throw new FileNotFoundException($"Profile file '{filePath}' not found or could not be parsed.");

		Logger.LogTrace("UpdateServiceProfile : {Profile}", profileString);

		var profileConfiguration = JsonSerializer.Deserialize(
			profileString,
			ProfileConfigurationJsonSerializerContext.Default.ProfileConfiguration
		);
		Logger.LogInformation("Profile : {FullProfile}", profileConfiguration);

		//- Add Assembly Prefix
		string[] clientProfileConfig = profileConfiguration.Configuration.GetTemplateFileList(ExtensionUtil.AssemblyPath);
		Logger.LogInformation("clientProfileConfig : Length - {Length}, Configuration - {Config}", clientProfileConfig.Length, profileConfiguration.Configuration);

		profileConfiguration = profileConfiguration with
		{
			Configuration = Arma3ClientProfileConfiguration.CreateWithFiles(clientProfileConfig)
		};
		Logger.LogTrace("UpdateServiceProfile : {ProfileConfig}", profileConfiguration);

		return profileConfiguration;
	}
	private Arma3ServiceSecret GetServiceSecret()
	{
		var secretString = ExtensionUtil.ParseJson(Secret);
		var tokenPayload = JsonSerializer.Deserialize(
			secretString,
			Arma3PayloadJsonSerializerContext.Default.Arma3ServiceSecret
		)!;

		Logger.LogTrace("GetServiceSecret : {Secret}", secretString);
		return tokenPayload;
	}

	public string GetCurrentRpt()
	{
		var dateTimeOffset = ServiceStartup.ExtensionInitTime;

		Logger.LogDebug("[{Method}] RPTFileDirectory : {path}, StartTimeOffset : {dateTimeOffset:F}", nameof(GetCurrentRpt), RPTFileDirectory, dateTimeOffset);

		var fileInfo = Util.GetDirectoryFiles(RPTFileDirectory)
			.Where(
				x => x.Extension == ".rpt" && dateTimeOffset > x.CreationTime
			)
			.MaxBy(x => x.CreationTime);

		return fileInfo?.FullName ?? throw new FileNotFoundException($"No file exist in : {RPTFileDirectory}");
	}
}
