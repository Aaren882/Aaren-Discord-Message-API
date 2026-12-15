using ExtensionComponents.Entity;
using Microsoft.Extensions.DependencyInjection;
using ServiceConnection.WebService;

namespace ServiceConnection;

public static class Configure
{
    public static IServiceCollection AddConnectionServices(this IServiceCollection services)
	{
		return services
			.AddSingleton<EntryDelegatesBase, EntryDelegates>()
			.AddSingleton<ServiceInteractions>()
			.AddSingleton<ServiceRequestHandler>()
			.AddSingleton<WebsocketClient>()
			.AddSingleton<ServiceStartup>();
	}
}
