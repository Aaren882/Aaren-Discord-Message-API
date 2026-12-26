using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ExtensionComponents.Background;

public class DelegatesTaskResolver(ILogger<DelegatesTaskResolver> logger) : BackgroundService
{
	private readonly Channel<Task> channel = Channel.CreateBounded<Task>(
		new BoundedChannelOptions(100)
		{
			SingleReader = true,
			FullMode = BoundedChannelFullMode.Wait
		}
	);

	public bool TryAddTask(Task action)
	{
		return channel.Writer.TryWrite(action);
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		logger.LogInformation("{Service} service started. HashCode : {HashCode}, Thread : {ThreadID}", nameof(DelegatesTaskResolver), channel.GetHashCode(), Environment.CurrentManagedThreadId);
		await foreach (var item in channel.Reader.ReadAllAsync(stoppingToken))
		{
			try
			{
				await item;
			}
			catch (Exception ex)
			{
				logger.LogError(ex, "FATAL - Async Task Exception: ");
			}
		}
	}
}
