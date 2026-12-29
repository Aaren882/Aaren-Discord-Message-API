using Microsoft.Extensions.DependencyInjection;

namespace Component.Websocket;

public static class Configure
{
    /* public static IServiceCollection AddConnectionServices(this IServiceCollection services)
	{
		return services
			.AddSingleton<ServiceRequestHandler>()
			.AddHostedService<ServiceRequestHandler>(sp =>
				sp.GetRequiredService<ServiceRequestHandler>()
			);
	} */
}
