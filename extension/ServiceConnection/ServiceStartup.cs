using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using ServiceConnection.Tools;
using ServiceConnection.WebService;

namespace ServiceConnection;

public class ServiceStartup(
	ILogger<ServiceStartup> logger,
	ServiceInteractions serviceInteractions
)
{
	public static bool ExtensionInit { get; private set; }
	internal static DateTime ExtensionInitTime = DateTime.Now;
	/* private string? _RptFileDirectory = serviceInteractions.GetCurrentRpt();
	public string RptFileDirectory
	{
		get => _RptFileDirectory ?? throw new NullReferenceException($"{nameof(RptFileDirectory)} has not been set.");
		set => _RptFileDirectory = value;
	} */

	/* private ServiceInteractions? _ServiceInteractions { get; set; }
	public ServiceInteractions ServiceInteractions
	{
		get => _ServiceInteractions ?? throw new NullReferenceException("ServiceInteractions has not been set.");
		private set => _ServiceInteractions = value;
	} */

	public async Task InitializeAsync(string accessName, string profileName)
	{
		ArgumentNullException.ThrowIfNull(accessName);
		ArgumentNullException.ThrowIfNull(profileName);

		ExtensionInit = true;

		//- Start the Initial Connection
		try
		{
			logger.LogInformation(null, "Initializing WebSocket Connection");
			await serviceInteractions.EstablishWebSocketConnection(accessName, profileName);
		}
		catch (Exception e) when (e is SocketException or HttpRequestException)
		{
			logger.LogWarning(e, "No Backend Connection.");
		}
	}

	public async Task ShutdownAsync()
	{
		if (serviceInteractions == null)
			throw new InvalidOperationException("ServiceInteractions not initialized. Call InitConfiguration first.");

		logger.LogInformation("Shutting down WebSocket Connection");
		await serviceInteractions.DisconnectWebSocket();
		ExtensionInit = false;
	}
}
