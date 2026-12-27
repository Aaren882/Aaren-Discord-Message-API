using Component.Websocket.Assembler;
using DiscordMessageAPIService.Service;
using ExtensionComponents.Entity;
using ExtensionComponents.Services;
using Microsoft.Extensions.DependencyInjection;
using ServiceConnection.Background;
using ServiceConnection.WebService;
using ServiceConnection.WebSocket;

namespace ServiceConnection;

public static class Configure
{
    public static IServiceCollection AddConnectionServices(this IServiceCollection services)
	{
		return services
			//- RV Registries
			.AddSingleton<RVCallContextRegistry>()
			.AddSingleton<RVCallbackRegistry>()

			//- Method Entries for RV calls
			.AddSingleton<EntryDelegatesBase, EntryDelegates>()

			//- Interaction Services
			.AddSingleton<ServiceInteractions>()
			.AddSingleton<ServiceRequestHandler>()
			.AddSingleton<HostedServiceHandler>()

			//- Websocket
			.AddScoped<WebsocketClient>()
			.AddScoped<IWebSocketDataAssembler, BackgroundWebSocketDataAssembler>()
			.AddScoped<ClientWebSocketPayloadProcessor>()

			.AddSingleton<ServiceStartup>()
			.AddHostedService<ServiceRequestHandler>(sp =>
				sp.GetRequiredService<ServiceRequestHandler>()
			);
	}
}
