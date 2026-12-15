using System.Text;
using ArmaExtension.NET;
using ArmaExtension.NET.RV;
using Components.Entity;
using DiscordMessageAPIService.Service;
using ExtensionComponents;
using ExtensionComponents.Entity;
using ExtensionComponents.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ServiceConnection;
using ServiceConnection.WebService;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace DiscordMessageAPI
{
	class Program : IRVRuntimeStarter
	{
		public string Version => "Console";

		public void Configure(RVRuntimeBuilder builder)
		{
			builder.Services
				.AddSingleton<ServiceInteractions>()
				.AddSingleton<ServiceRequestHandler>()
				.AddSingleton<ILocalServices, LocalServices>()
				.AddSingleton<EntryDelegatesBase, EntryDelegates>()
				.AddSingleton<WebsocketClient>()
				.AddSingleton<RVCallContextRegistry>()
				.AddSingleton<RVCallbackRegistry>()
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
			serviceProvider.InitConfiguration();

			// var localServices = serviceProvider.GetRequiredService<ILocalServices>();
			var serviceInteractions = serviceProvider.GetRequiredService<ServiceInteractions>();

			//- THESE HAVEN'T UPDATED YET -//
			await ServiceStartup.InitializeAsync(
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
