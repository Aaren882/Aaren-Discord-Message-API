using System.Runtime.InteropServices;
using ArmaExtension.NET.RV;
using ArmaExtension.NET.Service;
using Components.Entity;

namespace DiscordMessageAPIService.Service;

public class RVCallbackRegistry : IRVCallbackRegistry
{
	private RVExtensionCallback? _CallbackRegister;
	private RVExtensionCallback CallbackRegister
	{
		get => _CallbackRegister ?? throw new InvalidOperationException($"{nameof(RVExtensionCallback)} has not been set.");
		set => _CallbackRegister = value;
	}

	public RVResult SetCallBack(in RVMethod method)
	{
		CallbackRegister = Marshal.GetDelegateForFunctionPointer<RVExtensionCallback>(method.CallbackPtr);
		return method.Ok();
	}
	public int Callback(string name, string function, string data)
		=> CallbackRegister(name, function, data);
	public int Callback(Arma3Payload payloadCallBack)
	{
		var data = payloadCallBack.ToJsonString();
		return Callback("DISCORD_API", ((int)payloadCallBack.Type).ToString(), data);
	}
}
