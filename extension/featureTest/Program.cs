using ArmaExtension.NET;
using ArmaExtension.NET.RV;
using Components.Entity;
using DiscordMessageAPIService.Service;
using ExtensionComponents.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ServiceConnection;
using ServiceConnection.WebService;

namespace DiscordMessageAPI
{
	class Program : IRVRuntimeStarter
	{
		public string Version => "Console";

		public void Configure(RVRuntimeBuilder builder)
		{
			builder.Services
				.AddSingleton<RVCallContextRegistry>()
				.AddSingleton<RVCallbackRegistry>()
				.AddConnectionServices()
				.AddLogging(builder =>
				{
					builder
						.AddConsole()
						// .UseDefaultFileLogger()
						.SetMinimumLevel(LogLevel.Debug);
				});
		}

		static async Task Main(string[] args)
		{
			var serviceProvider = RVRuntime<Program>.ServiceProvider;
			// serviceProvider.InitConfiguration();

			// var localServices = serviceProvider.GetRequiredService<ILocalServices>();
			var serviceInteractions = serviceProvider.GetRequiredService<ServiceInteractions>();
			var serviceStartup = serviceProvider.GetRequiredService<ServiceStartup>();

			//- Start All Hosted Services
			serviceProvider
				.GetRequiredService<HostedServiceHandler>()
				.Start();

			//- THESE HAVEN'T UPDATED YET -//
			await serviceStartup.InitializeAsync(
				"FeatureTest", "default"
			);

			Arma3PayloadFlatJsonString payload = new(new Dictionary<string, string>
			{
				{ "{MISSION_NAME}", "AAAAAA" }
			});
			var message = payload.ToJsonBytes();
			await serviceInteractions.SendWebSocketMessage(message);

			Console.ReadKey();
		}
	}
}
