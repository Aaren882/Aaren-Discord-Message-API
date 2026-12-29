using ArmaExtension.NET.RV;
using ArmaExtension.NET.Service;

namespace DiscordMessageAPIService.Service;

public class RVCallContextRegistry : IRVCallContextRegistry
{
	/// <summary>
	/// A <see cref="RVExtensionCallContext"/> copy in the heap, so we can lookup later.
	/// </summary>
	public RVExtensionCallContext? RVCallContext;

	public RVResult SetContext(in RVMethod method)
	{
		var callContextParser = method.GetCallContextParser();
		//- Create a copy
		RVCallContext = callContextParser.ParseFullContext();

		return method.Ok();
	}
}
