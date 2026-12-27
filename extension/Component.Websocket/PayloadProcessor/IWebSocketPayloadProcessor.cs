using System.Net.WebSockets;

namespace Component.Websocket.PayloadProcessor;

public interface IWebSocketPayloadProcessor
{
    ValueTask PostReceived(WebsocketWorker websocketWorker, Stream assembledStream, WebSocketMessageType messageType);
}
