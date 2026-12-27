namespace Component.Websocket.Assembler;

public interface IWebSocketDataAssembler: IDisposable
{
	Stream? AssembleStream { get; set; }
	bool TryAssemble(in InboundMessage inboundMessage);
	Stream GetAssembleStream(OperationalState state);
}
