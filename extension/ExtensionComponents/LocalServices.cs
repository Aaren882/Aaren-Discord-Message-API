using System.Text;
using ArmaExtension.NET.Helpers;
using ArmaExtension.NET.RV;
using ExtensionComponents.Entity;
using Microsoft.Extensions.Logging;

namespace ExtensionComponents;

public class LocalServices(ILogger<LocalServices> Logger, EntryDelegatesBase entryDelegates) : ILocalServices
{
	public unsafe void Output(nint destination, int outputSize, string data)
	{
		//- Execution Time: 0.1319 ms  |  Cycles: 7583/10000  (ORIGIN)
		//- Execution Time: 0.1290 ms  |  Cycles: 7751/10000  (Improved "output()")
		//- Execution Time: 0.1164 ms  |  Cycles: 8593/10000  (Improved "output()" + Improved Args parsing)
		//- Execution Time: 0.0664 ms  |  Cycles: 10000/10000 (Improved "output()" + Improved Args parsing + Improved RVContext parsing)
		//- Execution Time: 0.0293 ms  |  Cycles: 10000/10000 (Improved "output()" + Improved Args parsing + "RVFeature_ArgumentNoEscapeString" + "RVFeature_RvContextNoDefaultCall")
		//- Execution Time: 0.0084 ms  |  Cycles: 10000/10000 (Improved "output()" + Improved Args parsing + "RVFeature_ArgumentNoEscapeString" + NO RVExtensionContext)
		try
		{
			//- less overhead
			Span<byte> output = new((byte*)destination, outputSize);

			//- Empty buffer (clean up previous output)
			output.Clear();

			//- Write data into buffer
			int bytesWritten = Encoding.UTF8.GetBytes(data, output);
			output[bytesWritten] = 0; //- add "/0" C-String
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "Error occurred while writing data to output buffer.");
		}
	}
	public unsafe RVResult ExecuteArgsAction(in RVMethod method)
	{
		/* var functionSpan = method.GetFunctionBuffer();
		var argsStringArray = method.GetArgStringArray();

		if (!entryDelegates.ActionsDict.TryGetValue(functionSpan, out var actionPtr))
		{
			var functionString = method.GetFunctionString();
			throw new NullReferenceException($"Function \"{functionString}\" is not exist.");
		}

		Logger.LogDebug("Function Found! Passing arguments ({args}, {ArgsCount})", argsStringArray, argsStringArray.Length);

		var action = (delegate* managed<in RVMethod, string[], RVResult>)actionPtr;
		return action(in method, argsStringArray); */
		Logger.LogDebug("Check EntryDelegates: {args}", entryDelegates);
		return entryDelegates.Execute(in method);
	}
}
