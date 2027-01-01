using System.Threading.Channels;
using Arma3WebService.Models;
using Components.Entity;
using static Arma3WebService.Managers.WebsocketServer;

namespace Arma3WebService.Managers;

public interface IArma3ActionManager
{
	ValueTask EnqueueActionAsync(WebsocketServer connection, Arma3Payload payload);
	bool TryEnqueueAction(WebsocketServer connection, Arma3Payload payload);
}

public sealed class Arma3ActionManager(
	ILogger<Arma3ActionManager> Logger,
	ServiceActionManager ServiceAction,
	IDiscordBotService DiscordBotService
) : BackgroundService, IArma3ActionManager
{
	private readonly Channel<ActionPayload> _ActionChannel = Channel.CreateBounded<ActionPayload>(
		new BoundedChannelOptions(1000)
		{
			SingleReader = false,
			SingleWriter = true,
			FullMode = BoundedChannelFullMode.Wait
		}
	);
	public ValueTask EnqueueActionAsync(WebsocketServer connection, Arma3Payload payload)
	{
		Logger.LogTrace("[Writer] Start writing Channel. Channel Hash: {Hash}", _ActionChannel.GetHashCode());
		return _ActionChannel.Writer.WriteAsync(new(connection, payload));
	}
	public bool TryEnqueueAction(WebsocketServer connection, Arma3Payload payload)
	{
		Logger.LogTrace("[Writer] Start writing Channel. Channel Hash: {Hash}", _ActionChannel.GetHashCode());
		var success = _ActionChannel.Writer.TryWrite(new(connection, payload));
		Logger.LogTrace("[Writer] TryWrite Result: {Success}。Item Counts: {Count}", success, _ActionChannel.Reader.Count);
		return success;
	}

	private async ValueTask GetAction(ActionPayload action)
	{
		var (connection, payload) = action;
		try
		{
			var result = payload switch
			{
				Arma3PayloadText payloadText =>
					ServiceAction.TextAction(connection, payloadText),
				Arma3PayloadCallBack payloadCallBack =>
					ServiceAction.CallBackAction(connection, payloadCallBack),
				Arma3PayloadUpdateDB payloadUpdateDB =>
					ServiceAction.UpdateDBAction(connection, payloadUpdateDB),
				Arma3PayloadServiceRequest payloadServiceRequest =>
					ServiceAction.ServiceRequestAction(connection, payloadServiceRequest),
				Arma3PayloadJson payloadJson =>
					ServiceAction.JsonStringAction(connection, payloadJson),
				Arma3PayloadFlatJsonString payloadFlatJsonString =>
					ServiceAction.FlatJsonStringAction(connection, payloadFlatJsonString),

				_ => throw new NotSupportedException($"Unsupported payload type encountered: {payload.GetType().Name}")
			};
			await result;
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "An error occurred while processing the action.");
			var id = DiscordBotService.GetPresetMessageChannelId(DiscordBotChannel.Logging);
			var channel = await DiscordBotService.GetMessageChannelAsync(id);
			await channel.SendMessageAsync($"```diff\n- {ex.Message}\n```");
		}
	}
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		Logger.LogInformation("{Service} service started. HashCode : {HashCode}, Thread : {ThreadID}", nameof(Arma3ActionManager), _ActionChannel.GetHashCode(), Environment.CurrentManagedThreadId);

		try
		{
			await Parallel.ForEachAsync<ActionPayload>(
				_ActionChannel.Reader.ReadAllAsync(stoppingToken),
				new ParallelOptions()
				{
					MaxDegreeOfParallelism = 16,
					CancellationToken = stoppingToken
				},
				async (action, ct) => await GetAction(action)
			);
		}
		catch (OperationCanceledException)
		{
			Logger.LogInformation("{Service} shutdown gracefully.", nameof(Arma3ActionManager));
		}
		catch (Exception ex)
		{
			Logger.LogCritical(ex, "Binary stream processing loop terminated.");
		}
	}
}
