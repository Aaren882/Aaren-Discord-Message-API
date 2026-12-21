using System.Text;
using System.Text.Json;
using ExtensionComponents.Tools;
using Component.DiscordEntity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;

namespace DiscordMessageAPI.Discord;

public class DiscordWorker(
	ILogger<DiscordWorker> logger,
	IServiceScopeFactory scopeFactory
) : BackgroundService
{
	private readonly Channel<HandlerContext> channel = Channel.CreateBounded<HandlerContext>(
		new BoundedChannelOptions(100)
		{
			SingleReader = true,
			FullMode = BoundedChannelFullMode.Wait
		}
	);

	public bool TryAddTask(HandlerContext action)
	{
		return channel.Writer.TryWrite(action);
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		var asyncServiceScope = scopeFactory.CreateAsyncScope();
		logger.LogInformation("{Service} service started. HashCode : {HashCode}, Thread : {ThreadID}", nameof(DiscordWorker), channel.GetHashCode(), Environment.CurrentManagedThreadId);

		await foreach (var item in channel.Reader.ReadAllAsync(stoppingToken))
		{
			try
			{
				var method = asyncServiceScope
					.ServiceProvider
					.GetRequiredKeyedService<DiscordMethod>(item.MethodType);

				await method.InternalExecute(item, stoppingToken);
			}
			catch (Exception ex)
			{
				logger.LogError(ex, "FATAL - Async Task Exception: ");
			}
		}
	}
}

public class JsonDiscordMethod(ILogger<JsonDiscordMethod> logger) : DiscordMethod(logger)
{
	protected override DiscordContext GetContext(string header, string content)
	{
		var json = Util.ParseJsonMemory(content);

		var message = JsonSerializer.Deserialize(
			json.Span,
			MsgPayload_JsonContext.Default.DiscordMessage
		) ?? throw new InvalidOperationException("The \"DiscordMessage\" payload could not be deserialized.");

		return new(
			HeaderPayload: GetHeader(header),
			Message: message
		);
	}
	protected override Task Execute(DiscordContext discordContext, CancellationToken ct = default)
	{
		return SendRequest(discordContext, ct);
	}
}
public class JsonFormatDiscordMethod(ILogger<JsonFormatDiscordMethod> logger) : DiscordMethod(logger)
{
	protected override DiscordContext GetContext(string header, string content)
	{
		//- ["url","json"]
		var message = JsonSerializer.Deserialize(
			content,
			MsgPayload_JsonContext.Default.DiscordMessage
		) ?? throw new InvalidOperationException("The \"DiscordMessage\" payload could not be deserialized.");

		return new(
			HeaderPayload: GetHeader(header),
			Message: message
		);
	}
	protected override Task Execute(DiscordContext discordContext, CancellationToken ct = default)
	{
		return SendRequest(discordContext, ct);
	}
}
public class RequestDiscordMethod(ILogger<RequestDiscordMethod> logger) : DiscordMethod(logger)
{
	protected override DiscordContext GetContext(string header, string content)
	{
		//- [ Handler<int> , Required Payload<object> ]
		var message = JsonSerializer.Deserialize(
			content,
			MsgPayload_JsonContext.Default.DiscordMessage
		) ?? throw new InvalidOperationException("The \"DiscordMessage\" payload could not be deserialized.");

		return new(
			HeaderPayload: GetHeader(header),
			Message: message
		);
	}
	protected override Task Execute(DiscordContext discordContext, CancellationToken ct = default)
	{
		logger.LogDebug("{Message}", discordContext.Message);
		return SendRequest(discordContext, ct);
	}
}
