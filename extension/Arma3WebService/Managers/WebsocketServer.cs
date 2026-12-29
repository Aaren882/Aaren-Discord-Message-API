using Arma3WebService.Entity;
using Arma3WebService.Factory;
using Arma3WebService.Models;
using Component.Websocket;
using Component.Websocket.Assembler;
using Components.Entity;

namespace Arma3WebService.Managers;

public sealed class WebsocketServer
(
	IWebSocketService service,
	ILogger<WebsocketServer> Logger,
	IServiceProvider serviceProvider,
	IWebSocketDataAssembler dataAssembler,
	WebSocketPayloadProcessor payloadProcessor,
	WebsocketContextEntityFactory wsContextEntityFactory
) : WebsocketWorker(serviceProvider, dataAssembler, payloadProcessor)
{
	public record ActionPayload(WebsocketServer Connection, Arma3Payload Payload);
	public record BinaryPayload(WebsocketServer Connection, Arma3Payload Payload);
	public required WebsocketContextEntity websocketContext;

	public override async ValueTask DoAssemble(InboundMessage inboundMessage)
	{
		var assembledStream = base.DataAssembler.GetAssembleStream(WebSocketStateMachine?.State ?? OperationalState.Empty);
		if (!base.DataAssembler.TryAssemble(inboundMessage)) return;
		var (_, messageType, _) = inboundMessage;

		if (assembledStream.Length == 0)
		{
			Logger.LogTrace("\"{Identity}\" : Received empty \"{MessageType}\" Message.", websocketContext.GetIdentity(), messageType.ToString());
			return;
		}

		assembledStream.Position = 0;
		await payloadProcessor.PostReceived(this, base.DataAssembler.AssembleStream!, messageType);

		base.DataAssembler.AssembleStream = null; //- Clean up written Stream
	}

	public async Task StartAsync(HttpContext context, params CancellationToken[] cts)
	{
		WebsocketContextEntity contextEntity = wsContextEntityFactory.CreateJsonStringContext(context);

		if (!service.TryAddConnection(contextEntity, this)) return;

		var webSocket = await context.WebSockets.AcceptWebSocketAsync(subProtocol: null);
		websocketContext = contextEntity;

		await base.StartAsync(webSocket, cts);
		service.RemoveConnection(websocketContext);
	}
}
