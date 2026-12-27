using System.Net.WebSockets;
using System.Text;
using Component.Websocket.Assembler;
using Component.Websocket.PayloadProcessor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Component.Websocket;

/// <summary>
/// A Scoped Service
/// </summary>
public class WebsocketWorker(
	IServiceProvider serviceProvider,
	IWebSocketDataAssembler dataAssembler,
	IWebSocketPayloadProcessor payloadProcessor
) : IAsyncDisposable, IDisposable
{
	public virtual int BufferSize => 64 * 1024;
	public IWebSocketDataAssembler DataAssembler => dataAssembler;
	public IWebSocketPayloadProcessor PayloadProcessor => payloadProcessor;
	private CancellationTokenSource Cts = new();
	public CancellationToken CancellationToken => Cts.Token;
	public WebSocketStateMachine? WebSocketStateMachine { get; protected set; }

	public bool HasConnection => (WebSocketStateMachine?.State) switch
	{
		OperationalState.Idle or OperationalState.Working => true,
		_ => false
	};

	protected WebSocketStateMachine CreateWebSocketStateMachine()
	{
		if (WebSocketStateMachine is not null) throw new InvalidOperationException("Websocket Connection is already Established...");

		//- Create new Scope for New connection
		// await using var serviceScope = ScopeFactory.CreateAsyncScope();
		// WebSocketStateMachine = serviceScope.ServiceProvider.GetRequiredService<WebSocketStateMachine>();

		return new(
			serviceProvider.GetRequiredService<ILogger<WebSocketStateMachine>>(),
			this
		);
	}
	public virtual Task StartAsync(WebSocket webSocket)
	{
		WebSocketStateMachine = CreateWebSocketStateMachine();
		return WebSocketStateMachine.StartAsync(webSocket);
	}
	public virtual Task StartAsync(WebSocket webSocket, params CancellationToken[] cts)
	{
		// WebSocketStateMachine = new(this, Logger, cts);
		Cts = CancellationTokenSource.CreateLinkedTokenSource(cts);
		WebSocketStateMachine = CreateWebSocketStateMachine();
		return WebSocketStateMachine.StartAsync(webSocket);
	}
	public virtual async Task CloseAsync(CancellationToken ct = default)
	{
		if (WebSocketStateMachine is null) throw new InvalidOperationException("No websocket Connection is Established...");
		await WebSocketStateMachine.CloseIntentionalAsync(ct);
		await Cts.CancelAsync();
	}

	public ValueTask SendAsync(string payload, WebSocketMessageType messageType, bool endOfMessage)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));
		return SendAsync(Encoding.UTF8.GetBytes(payload), messageType, endOfMessage);
	}
	public bool TrySend(string payload, WebSocketMessageType messageType, bool endOfMessage)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));
		return TrySend(Encoding.UTF8.GetBytes(payload), messageType, endOfMessage);
	}
	public ValueTask SendAsync(ReadOnlyMemory<byte> payload, WebSocketMessageType messageType, bool endOfMessage)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));
		return WebSocketStateMachine.SendMessageAsync(payload, messageType, endOfMessage);
	}
	public bool TrySend(ReadOnlyMemory<byte> payload, WebSocketMessageType messageType, bool endOfMessage)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));
		return WebSocketStateMachine.TrySendMessage(payload, messageType, endOfMessage);
	}

	public virtual async ValueTask DoAssemble(InboundMessage inboundMessage)
	{
		var assembledStream = DataAssembler.GetAssembleStream(WebSocketStateMachine?.State ?? OperationalState.Empty);
		if (!DataAssembler.TryAssemble(inboundMessage)) return;
		assembledStream.Position = 0;

		var (_, messageType, _) = inboundMessage;
		await PayloadProcessor.PostReceived(this, DataAssembler.AssembleStream!, messageType);

		DataAssembler.AssembleStream = null; //- Clean up written Stream
	}

	// public abstract ValueTask PostReceived(Stream assembledStream, WebSocketMessageType messageType);
	/* protected virtual void PostDisconnect()
	{
		WebSocketStateMachine = null;
	} */

	public async ValueTask DisposeAsync()
	{
		if (WebSocketStateMachine != null)
		{
			await WebSocketStateMachine.DisposeAsync();
			WebSocketStateMachine = null;
		}

		DataAssembler.Dispose();
		GC.SuppressFinalize(this);
	}

	public void Dispose()
	{
		WebSocketStateMachine?.Dispose();
		WebSocketStateMachine = null;

		DataAssembler.Dispose();
		GC.SuppressFinalize(this);
	}
}
