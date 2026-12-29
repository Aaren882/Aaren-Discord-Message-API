using System.Net.WebSockets;
using System.Text.Json;
using Arma3WebService.Broker;
using Component.Websocket;
using Component.Websocket.PayloadProcessor;
using Components.Entity;

namespace Arma3WebService.Managers;

public class WebSocketPayloadProcessor(
	ILogger<IWebSocketPayloadProcessor> Logger,
	IArma3ActionManager arma3ActionManager,
	BinaryPayloadBroker binaryPayloadBroker
) : IWebSocketPayloadProcessor
{
	public ValueTask PostReceived(WebsocketWorker websocketWorker, Stream assembledStream, WebSocketMessageType messageType)
	{
		return ValueTask.CompletedTask;
	}
	public async ValueTask PostReceived(WebsocketServer websocketWorker, Stream assembledStream, WebSocketMessageType messageType)
	{
		try
		{
			var payload = JsonSerializer.Deserialize(
				assembledStream,
				Arma3PayloadJsonSerializerContext.Default.Arma3Payload
			)!;

			var enqueueTask = (messageType) switch
			{
				WebSocketMessageType.Text => arma3ActionManager.EnqueueActionAsync(websocketWorker, payload),
				WebSocketMessageType.Binary => binaryPayloadBroker.EnqueueActionAsync(websocketWorker, payload),
				_ => throw new NotSupportedException($"Unsupported WebSocketMessageType: {messageType}")
			};

			await enqueueTask;
		}
		catch (Exception ex) when (ex is InvalidOperationException || ex is NotSupportedException)
		{
			Logger.LogWarning(ex, "Failed to process message due to invalid operation or unsupported type.");
		}
		catch (JsonException e)
		{
			Logger.LogWarning(e, "JsonException: ");
		}
		catch (Exception e)
		{
			Logger.LogError(e, "Fatal Exception: ");
		}
	}
}
