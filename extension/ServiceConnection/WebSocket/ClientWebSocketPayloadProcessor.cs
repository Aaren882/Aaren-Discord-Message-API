using System.Net.WebSockets;
using System.Text.Json;
using Component.Websocket;
using Component.Websocket.PayloadProcessor;
using Components.Entity;
using Microsoft.Extensions.Logging;
using ServiceConnection.Background;

namespace ServiceConnection.WebSocket;

public class ClientWebSocketPayloadProcessor(
	ILogger<IWebSocketPayloadProcessor> logger,
	ServiceRequestHandler serviceRequestHandler
) : IWebSocketPayloadProcessor
{
	public event Action<Arma3Payload>? MessageReceived;
    public async ValueTask PostReceived(WebsocketWorker websocketWorker, Stream assembledStream, WebSocketMessageType messageType)
	{
		try
		{
			if (assembledStream.Length == 0)
			{
				logger.LogWarning("Received empty \"{MessageType}\" Message.", messageType);
				return;
			}

			var payload = JsonSerializer.Deserialize(
				assembledStream,
				Arma3PayloadJsonSerializerContext.Default.Arma3Payload
			)!;

			//- Processing Requests
			if (payload is Arma3PayloadServiceRequest request)
			{
				await serviceRequestHandler.AddRequestAsync(request);
			}

			logger.LogTrace("MessageReceived (message) => {Payload}", payload);
			MessageReceived?.Invoke(payload);
		}
		catch (Exception ex) when (ex is InvalidOperationException || ex is NotSupportedException)
		{
			logger.LogWarning(ex, "Failed to process message due to invalid operation or unsupported type.");
		}
		catch (Exception e) when (e is JsonException || e is OverflowException)
		{
			logger.LogWarning(e, "Something went wrong during/after parsing incoming payload.");
		}
		catch (Exception e)
		{
			logger.LogError(e, "Fatal Exception: ");
		}
	}
}
