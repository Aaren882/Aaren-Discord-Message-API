using System.Runtime.InteropServices;
using ArmaExtension.NET.RV;
using ArmaExtension.NET.Service;
using Components.Entity;

namespace ExtensionComponents.Services;

public class RVCallbackRegistry : IRVCallbackRegistry
{
	private RVExtensionCallback? CallbackRegister;

	public RVResult SetCallBack(in RVMethod method)
	{
		CallbackRegister = Marshal.GetDelegateForFunctionPointer<RVExtensionCallback>(method.CallbackPtr);
		return method.Ok();
	}
	public int Callback(string name, string function, string data)
	{
		if (CallbackRegister is null) return -1;
		return CallbackRegister(name, function, data);
	}
	public int Callback(Arma3Payload payloadCallBack, string customName = "DISCORD_API")
	{
		var data = payloadCallBack.ToJsonString();
		return Callback(customName, ((int)payloadCallBack.Type).ToString(), data);
	}
}
