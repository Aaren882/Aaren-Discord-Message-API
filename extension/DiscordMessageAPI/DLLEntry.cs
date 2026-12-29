using System.Reflection;
using ArmaExtension.NET;
using ArmaExtension.NET.Interop;
using ArmaExtension.NET.RV;
using DiscordMessageAPI.Discord;
using ExtensionComponents.Entity;
using ExtensionComponents.Services;
using ExtensionComponents.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DiscordMessageAPI;

public class DllEntry : IRVRuntimeStarter
{
	private static Assembly Assembly => typeof(DllEntry).GetTypeInfo().Assembly;
	private static string InformationalVersion = string.Empty;
	internal static string AssemblyName = Assembly.GetName().Name!;
	public string Version
	{
		get
		{
			if (!string.IsNullOrEmpty(InformationalVersion))
				return InformationalVersion;

			return Assembly
				.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
				.InformationalVersion;
		}
	}

	public void Configure(RVRuntimeBuilder builder)
	{
		builder.Services
				.AddSingleton<EntryDelegatesBase, EntryDelegates>()
				.AddSingleton<HostedServiceHandler>()
				.AddSingleton<RVCallbackRegistry>()

				//- Scoped Services
				.AddKeyedScoped<IDiscordMethod, JsonDiscordMethod>(MethodType.SendJson)
				.AddKeyedScoped<IDiscordMethod, JsonFormatDiscordMethod>(MethodType.SendJsonFormat)
				.AddKeyedScoped<IDiscordMethod, RequestDiscordMethod>(MethodType.SendMessage)

				.AddSingleton<DiscordWorker>()
				.AddHostedService<DiscordWorker>(sp =>
					sp.GetRequiredService<DiscordWorker>()
				);

		//- Add Loggers
		var assemblyName = Assembly.GetName().Name!;
		builder.Services
			.SetupFileLogger(assemblyName);

		builder
			.UseLogger(builder =>
			{
				builder.ClearProviders();
				builder.UseDefaultFileLogger();
			})
			.SetFeatureFlags(
				RVFeatureFlags.ArgumentNoEscapeString |
				RVFeatureFlags.ContextNoDefaultCall |
				RVFeatureFlags.ContextArgumentsVoidPtr
			);
	}

	[ArmaExport(RVExport.RVExtensionVersion)]
	public static RVResult RVExtensionVersion(in RVMethod method)
	{
		var version = RVRuntime<DllEntry>.Version;
		int outputSize = Math.Min(version.Length, method.OutputSize);
		InformationalVersion = version[..(outputSize - 1)];

		//- Start Background Services
		RVRuntime<DllEntry>
			.ServiceProvider
			.GetRequiredService<HostedServiceHandler>()
			.Start();

		try
		{
			// Create Template Files (Check on each initiation)
			var basicDir = Path.Combine(Util.AssemblyPath, "CLICK ME !! (Basic Files)");

			if (!Directory.Exists(basicDir))
				Directory.CreateDirectory(basicDir);

			var assembly = Assembly;
			var resourceNames = assembly.GetManifestResourceNames();
			foreach (var name in resourceNames)
			{
				using var stream = assembly.GetManifestResourceStream(name);
				if (stream == null) continue;

				var fileName = string.Join(
						'.',
						name.Split('.').TakeLast(2)
					);
				var path = Path.GetFullPath($"{basicDir}/{fileName}");

				//- Create default templates files
				try
				{
					using FileStream fileStream = new(path, FileMode.CreateNew);
					stream.CopyTo(fileStream);
					method.LogInformation($"[Create] default templates file \"{path}\".");
				}
				catch (IOException)
				{
					method.LogInformation($"[Skip] existing default templates file \"{path}\".");
				}
			}
		}
		catch (Exception ex)
		{
			method.LogInformation($"[Error] creating default templates: {ex.Message}");
		}

		return method.Ok(InformationalVersion);
	}

	[ArmaExport(RVExport.RVExtensionArgs)]
	public static RVResult RVExtensionArgs(in RVMethod method)
	{
		var entryDelegates = RVRuntime<DllEntry>
				.ServiceProvider
				.GetRequiredService<EntryDelegatesBase>();

		return entryDelegates.Execute(in method);
	}

	[ArmaExport(RVExport.RVExtensionRegisterCallback)]
	public static RVResult RVExtensionRegisterCallback(in RVMethod method)
	{
		if (!method.HasCallbackPtr)
			return method.Fail("Callback pointer is 0.");

		var callbackRegistry = RVRuntime<DllEntry>
				.ServiceProvider
				.GetRequiredService<RVCallbackRegistry>();

		return callbackRegistry.SetCallBack(method);
	}
}
