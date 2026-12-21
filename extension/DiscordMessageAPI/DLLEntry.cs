using System.Reflection;
using ArmaExtension.NET;
using ArmaExtension.NET.Interop;
using ArmaExtension.NET.RV;
using DiscordMessageAPI.Discord;
using ExtensionComponents;
using ExtensionComponents.Entity;
using ExtensionComponents.Services;
using ExtensionComponents.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RVFeatureFlags = ArmaExtension.NET.RV.RVFeatureFlags;

namespace DiscordMessageAPI;

public class DllEntry : IRVRuntimeStarter
{
	private static string InformationalVersion = string.Empty;
	public string Version
	{
		get
		{
			if (!string.IsNullOrEmpty(InformationalVersion))
				return InformationalVersion;

			var assembly = typeof(DllEntry).GetTypeInfo().Assembly;
			return assembly
				.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
				.InformationalVersion;
		}
	}

	public void Configure(RVRuntimeBuilder builder)
	{
		builder.Services
				// .AddSingleton<ILocalServices, LocalServices>()
				.AddSingleton<EntryDelegatesBase, EntryDelegates>()
				.AddSingleton<HostedServiceHandler>()

				//- Scoped Services
				.AddKeyedScoped<DiscordMethod, JsonDiscordMethod>(DiscordMethod.MethodType.Json)
				.AddKeyedScoped<DiscordMethod, JsonFormatDiscordMethod>(DiscordMethod.MethodType.JsonFormat)
				.AddKeyedScoped<DiscordMethod, RequestDiscordMethod>(DiscordMethod.MethodType.Request)

				.AddSingleton<DiscordWorker>()
				.AddHostedService<DiscordWorker>(sp =>
					sp.GetRequiredService<DiscordWorker>()
				);
		//- Assembly Info
		var assembly = typeof(DllEntry).GetTypeInfo().Assembly;

		//- Add Loggers
		var assemblyName = assembly.GetName().Name!;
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

		try
		{
			// Create Template Files (Check on each initiation)
			var basicDir = Path.Combine(Util.AssemblyPath, "CLICK ME !! (Basic Files)");

			if (!Directory.Exists(basicDir))
				Directory.CreateDirectory(basicDir);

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
					// LoggerBase.Log(null, $"[Create] default templates file \"{path}\".");
				}
				catch (IOException)
				{
					// LoggerBase.Log(null, $"[Skip] existing default templates file \"{path}\".");
				}
			}
		}
		catch (Exception ex)
		{
			// LoggerBase.Log(ex, $"[Error] creating default templates: {ex.Message}");
		}
	}

	[ArmaExport(RVExport.RVExtensionVersion)]
	public static RVResult RVExtensionVersion(in RVMethod method)
	{
		InformationalVersion = RVRuntime<DllEntry>.Version[..(method.OutputSize - 1)];

		//- Start Background Services
		RVRuntime<DllEntry>
			.ServiceProvider
			.GetRequiredService<HostedServiceHandler>()
			.Start();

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

	/* /// <summary>
	/// Gets called when Arma starts up and loads all extension.
	/// It's perfect to load in static objects in a separate thread so that the extension doesn't need any separate initialization
	/// </summary>
	/// <param name="outputPrt"></param>
	/// <param name="outputSize"></param>
	[UnmanagedCallersOnly(
			EntryPoint = nameof(RVExtensionVersion),
			CallConvs = new[] { typeof(CallConv) })]
	public static void RVExtensionVersion(nint outputPrt, int outputSize)
	{
		ServiceCollection services = new();
		services.AddSingleton<ILocalServices, LocalServices>();
		services.AddSingleton<EntryDelegatesBase, EntryDelegates>();

		//- Assembly Info
		var assembly = typeof(DllEntry).GetTypeInfo().Assembly;
		var assemblyName = assembly.GetName().Name!;
		services.SetupFileLogger(assemblyName);

		var version = assembly
			.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
			.InformationalVersion;
		version = version[..(version.LastIndexOf('+') + 9)];

		//- Setup Service Configuration
		var serviceProvider = services.BuildServiceProvider();
		serviceProvider.InitConfiguration();

		//- Print Version
		LoggerBase.Log(null, $"\"{assemblyName}\" Extension Version : [{version}]");
		ExtensionStartup.LocalServices?.Output(outputPrt, outputSize, version);

		try
		{
			// Create Template Files (Check on each initiation)
			var basicDir = Path.Combine(Util.AssemblyPath, "CLICK ME !! (Basic Files)");

			if (!Directory.Exists(basicDir))
				Directory.CreateDirectory(basicDir);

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
					LoggerBase.Log(null, $"[Create] default templates file \"{path}\".");
				}
				catch (IOException)
				{
					LoggerBase.Log(null, $"[Skip] existing default templates file \"{path}\".");
				}
			}
		}
		catch (Exception ex)
		{
			LoggerBase.Log(ex, $"[Error] creating default templates: {ex.Message}");
		}
	}

	/// <summary>
	/// The entry point for the default callExtension command.
	/// </summary>
	/// <param name="outputPrt">The string builder object that contains the result of the function</param>
	/// <param name="outputSize">The maximum size of bytes that can be returned</param>
	/// <param name="function">The string argument that is used along with callExtension</param>
	[UnmanagedCallersOnly(
			EntryPoint = nameof(RVExtension),
			CallConvs = new[] { typeof(CallConv) })]
	public static void RVExtension(nint outputPrt, int outputSize, nint function)
	{
		// var inputKey = Marshal.PtrToStringUTF8(function)!;
		// ServiceStartup.localServices.Output(outputPrt, outputSize, inputKey);
	}

	/// <summary>
	/// The entry point for the callExtensionArgs command.
	/// </summary>
	/// <param name="outputPrt"></param>
	/// <param name="outputSize"></param>
	/// <param name="functionPtr"></param>
	/// <param name="argsPrt"></param>
	/// <param name="argCount"></param>
	/// <returns>
	///     numbers
	/// </returns>
	[UnmanagedCallersOnly(
			EntryPoint = nameof(RVExtensionArgs),
			CallConvs = new[] { typeof(CallConv) })]
	public static int RVExtensionArgs(nint outputPrt, int outputSize, nint functionPtr, nint argsPrt, int argCount)
	{
		return
			ExtensionStartup.LocalServices?.ExecuteArgsAction(outputPrt, outputSize, functionPtr, argsPrt, argCount)
			?? -1;
	} */
}
