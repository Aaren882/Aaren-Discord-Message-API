namespace Component.Websocket.Assembler;

public class BackgroundWebSocketDataAssembler : IWebSocketDataAssembler
{
	private readonly Lock _assembleLock = new();
	private Stream? _assembleStream;
	public Stream? AssembleStream
	{
		get => _assembleStream;
		set
		{
			if (value == null)
			{
				_assembleStream?.Dispose();
				_assembleStream = null;
			}
			_assembleStream = value;
		}
	}

	public bool TryAssemble(in InboundMessage inboundMessage)
	{
		var (bytes, _, endOfMessage) = inboundMessage;

		lock (_assembleLock)
		{
			this.AssembleStream?.Write(bytes.Span);
		}
		return endOfMessage;
	}
	/* internal async ValueTask DoAssemble(InboundMessage inboundMessage)
	{
		if (!TryAssemble(inboundMessage)) return;
		var (_, messageType, _) = inboundMessage;

		AssembleStream!.Position = 0;
		await PostReceived(this.AssembleStream!, messageType);

		this.AssembleStream = null; //- Clean up written Stream
	} */

	public Stream GetAssembleStream(OperationalState state)
	{
		if (AssembleStream != null)
			return AssembleStream;

		AssembleStream = state switch
		{
			OperationalState.Idle or OperationalState.Working => new MemoryStream(),
			_ => throw new NotImplementedException($"State \"{state}\" is not supported for assembly.")
		};
		return AssembleStream;
	}

	public void Dispose()
	{
		this.AssembleStream = null;
		GC.SuppressFinalize(this);
	}
}
