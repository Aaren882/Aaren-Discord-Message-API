using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace ExtensionComponents.Tools;

public static class LoggerBase
{
	private const int LogLimitCount = 20;
	private static readonly string ExtFilePath = Util.AssemblyPath!;
	private static readonly string LogFilePath = Path.Combine(ExtFilePath, "logs");
	private static string? LogFileName;
	// private static ILogger? SystemLogger;
	public static void SetupFileLogger(this ServiceCollection services, string LogName = "")
	{
		LogFileName = Path.Combine(
			LogFilePath,
			$"{LogName}_{DateTime.Now:yyyy-MM-dd.HH-mm-ss}.log"
		);

		// SystemLogger = LoggerFactory.Create(builder => builder.UseDefaultFileLogger()).CreateLogger("SYSTEM");

		services.AddLogging(Builder =>
		{
			Builder.ClearProviders();
			Builder.UseDefaultFileLogger();
		});
		CleanLogs();
	}
	public static ILoggingBuilder UseDefaultFileLogger(this ILoggingBuilder Builder)
	{
#if DEBUG
		Builder.SetMinimumLevel(LogLevel.Trace);
#else
		Builder.SetMinimumLevel(LogLevel.Debug);
#endif
		Builder.AddZLoggerFile(
			LogFileName ?? throw new InvalidOperationException($"\"{nameof(SetupFileLogger)}()\" didn't setup correctly."),
			options =>
			{
				options.FileShared = true;
				options.UsePlainTextFormatter(formatter =>
				{
					formatter.SetPrefixFormatter($"{0} ({2}) [{1:short}] ", (in MessageTemplate template, in LogInfo info) => template.Format($"{info.Timestamp.Local.DateTime:HH-mm-ss}", info.LogLevel, info.Category));
					formatter.SetExceptionFormatter((writer, ex) => Utf8StringInterpolation.Utf8String.Format(writer, $"{ex}"));
				});
			}
		);

		return Builder;
	}

/* 	public static void Trace(string Name, string content)
	{
#if DEBUG
		SystemLogger?.LogTrace("({Name}) => {content}", Name, content);
#endif
	}

	public static void Log(Exception? e, string s = "")
	{
		if (e is null)
			SystemLogger?.LogInformation("{Log}", s);
		else
			SystemLogger?.LogError(e, "{Log}", s);
	} */

	public static void CleanLogs()
	{
		var files = Directory.GetFiles(LogFilePath);

		//- Check how many logs
		// Trace(nameof(CleanLogs), "Checking how many logs...");
		if (files.Length < LogLimitCount) return;

		Dictionary<string, DateTime> dict = [];
		foreach (var file in files)
		{
			var time = Directory.GetCreationTime(file);
			dict.Add(file, time);
		}

		var list = dict.OrderBy(x => x.Value).ToList();
		for (var i = 0; i < list.Count - LogLimitCount; i++)
		{
			var logFile = list[i].Key;
			File.Delete(logFile);
		}

		// Trace(nameof(CleanLogs), "Old logs are cleaned out.");
	}
}
