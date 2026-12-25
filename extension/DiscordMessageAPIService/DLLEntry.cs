using System.Reflection;
using ExtensionComponents.Entity;
using ExtensionComponents.Tools;
using Microsoft.Extensions.DependencyInjection;
using ServiceConnection;
using ArmaExtension.NET;
using ArmaExtension.NET.RV;
using ArmaExtension.NET.Interop;
using DiscordMessageAPIService.Service;
using Microsoft.Extensions.Logging;
using ExtensionComponents.Services;
using ExtensionComponents.Background;

namespace DiscordMessageAPIService;

public class DllEntry : IRVRuntimeStarter
{
	private static string InformationalVersion = string.Empty;
	public string Version {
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
				.AddSingleton<RVCallContextRegistry>()
				.AddSingleton<RVCallbackRegistry>()
				.AddSingleton<HostedServiceHandler>()
				.AddSingleton<DelegatesTaskResolver>()
				.AddConnectionServices()
				.AddHostedService<DelegatesTaskResolver>(sp =>
					sp.GetRequiredService<DelegatesTaskResolver>()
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
	}

	[ArmaExport(RVExport.RVExtensionContext)]
	public static RVResult RVExtensionContext(in RVMethod method)
	{
		if (!method.HasCallContext)
			return method.Fail("CallContext pointer is 0.");

		var callContextRegistry = RVRuntime<DllEntry>
				.ServiceProvider
				.GetRequiredService<RVCallContextRegistry>();

		// ContextInfo = context;
		return callContextRegistry.SetContext(in method);
	}

	[ArmaExport(RVExport.RVExtensionRegisterCallback)]
	public static RVResult RVExtensionRegisterCallback(in RVMethod method)
	{
		if (!method.HasCallbackPtr)
			return method.Fail("CallBack pointer is 0.");

		var callbackRegistry = RVRuntime<DllEntry>
				.ServiceProvider
				.GetRequiredService<RVCallbackRegistry>();

		return callbackRegistry.SetCallBack(in method);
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
		var localServices = RVRuntime<DllEntry>
				.ServiceProvider
				.GetRequiredService<EntryDelegatesBase>();

		return localServices.Execute(in method);
	}
}
