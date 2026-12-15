using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ExtensionComponents;
using ExtensionComponents.Entity;
using ExtensionComponents.Tools;
using Microsoft.Extensions.DependencyInjection;
using ServiceConnection;
using ServiceConnection.WebService;
using ArmaExtension.NET;
using ArmaExtension.NET.Service;
using ArmaExtension.NET.RV;
using ArmaExtension.NET.Interop;
using RVFeatureFlags = ArmaExtension.NET.RV.RVFeatureFlags;
using static ExtensionComponents.ExtensionStartup;
using DiscordMessageAPIService.Service;
using Microsoft.Extensions.Logging;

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
			.AddSingleton<EntryDelegatesBase, EntryDelegates>()
			.AddSingleton<ServiceInteractions>()
			.AddSingleton<ILocalServices, LocalServices>()
			.AddSingleton<ServiceRequestHandler>()
			.AddSingleton<WebsocketClient>()
			.AddSingleton<RVCallContextRegistry>()
			.AddSingleton<RVCallbackRegistry>();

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
		RVRuntime<DllEntry>
				.ServiceProvider
				.InitConfiguration();

		return method.Ok(InformationalVersion);
	}
	[ArmaExport(RVExport.RVExtensionArgs)]
	public static RVResult RVExtensionArgs(in RVMethod method)
	{
		var localServices = RVRuntime<DllEntry>
				.ServiceProvider
				.GetRequiredService<ILocalServices>();

		return localServices.ExecuteArgsAction(in method);
	}
	/* public static int RVExtensionArgs(nint outputPrt, int outputSize, nint functionPtr, nint argsPrt, int argCount)
	{
		return
			ExtensionStartup.LocalServices?.ExecuteArgsAction(outputPrt, outputSize, functionPtr, argsPrt, argCount)
			?? -1;
	} */

	/* [UnmanagedCallersOnly(
			EntryPoint = nameof(RVExtensionContext),
			CallConvs = new[] { typeof(CallConv) })]
	public static void RVExtensionContext(nint argsPtr, int argCount)
	{
		try
		{
            var context = ExtensionStartup.LocalServices?.GetCallContext(argsPtr, argCount)
            	?? throw new NullReferenceException("CallContext parse failed.");

			ContextInfo = context;
			LoggerBase.Trace(nameof(ContextInfo), ContextInfo.ToString());
		}
		catch (Exception ex)
		{
			LoggerBase.Log(ex, nameof(RVExtensionContext));
		}
	}

	/// <summary>
	/// Register callback for Arma
	/// </summary>
	/// <param name="functionPtr"></param>
	[UnmanagedCallersOnly(
			EntryPoint = nameof(RVExtensionRegisterCallback),
			CallConvs = new[] { typeof(CallConv) })]
	public static void RVExtensionRegisterCallback(nint functionPtr)
	{
		try
		{
			Callback = Marshal.GetDelegateForFunctionPointer<ExtensionCallback>(functionPtr);
			LoggerBase.Trace("RVExtensionRegisterCallback", "CallBack Initiated");
		}
		catch (Exception e)
		{
			LoggerBase.Log(e, "RVExtensionRegisterCallback");
		}
	}

	/// <summary>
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
		services.AddSingleton<EntryDelegatesBase, EntryDelegates>();
		services.AddSingleton<ServiceInteractions>();
		services.AddSingleton<ILocalServices, LocalServices>();
		services.AddSingleton<ServiceRequestHandler>();
		services.AddSingleton<WebsocketClient>();

		//- Assembly Info
		var assembly = typeof(DllEntry).GetTypeInfo().Assembly;
		var assemblyName = assembly.GetName().Name!;
		services.SetupFileLogger(assemblyName);

		var version = assembly
				.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
				.InformationalVersion;
		version = version[..(version.LastIndexOf('+') + 9)];


		// Centralize configuration and initialization via the shared components startup class
		var serviceProvider = services.BuildServiceProvider();
		serviceProvider.InitConfiguration(LoggerBase.Trace, LoggerBase.Log);

		LoggerBase.Log(null, $"\"{assemblyName}\" Extension Version : [{version}]");
		ExtensionStartup.LocalServices?.Output(outputPrt, outputSize, version);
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
