using System.Net;
using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Component.Websocket;

public class WebSocketStateMachine(
	ILogger<WebSocketStateMachine> logger,
	WebsocketWorker websocketWorker
) : IAsyncDisposable, IDisposable
{
	private Task? _mainLoop { get; set; }
	private WebSocket? _webSocket;
	private readonly ILogger<WebSocketStateMachine> Logger = logger;
	private readonly WebsocketWorker _websocketWorker = websocketWorker;
	public CancellationToken Ct => _websocketWorker.CancellationToken;
	private readonly Channel<OutboundMessage> _outBoundChannel = Channel.CreateBounded<OutboundMessage>(
		new BoundedChannelOptions(200)
		{
			SingleReader = true,
			SingleWriter = true,
			FullMode = BoundedChannelFullMode.Wait
		}
	);

	private Memory<byte>? BufferMemoryInternal { get; set; }
	private Memory<byte> BufferMemory
	{
		get => BufferMemoryInternal ?? throw new NullReferenceException("Websocket buffer is null.");
		set
		{
			BufferMemoryInternal = value;
		}
	}
	private bool _processing => BufferMemoryInternal is not null && BufferMemory.IsEmpty;

	public OperationalState State
	{
		get
		{
			return (_webSocket) switch
			{
				null => OperationalState.Empty,
				{ State: WebSocketState.Open } => _processing ? OperationalState.Working : OperationalState.Idle,
				_ => OperationalState.Abort
			};
		}
	}

	public Task StartAsync(WebSocket webSocket)
	{
		if (webSocket.State != WebSocketState.Open)
			throw new InvalidOperationException("WebSocket must not be in \"WebSocketState.None\" to start.");
		if (_mainLoop != null)
			throw new InvalidOperationException("The processing loop is still running.");

		_webSocket = webSocket;
		_mainLoop = Task.WhenAny(
			StartContinuousSendLoopAsync(Ct),
			StartContinuousReceiveLoopAsync(Ct)
		);

		return _mainLoop;
	}
	public async Task CloseAcknowledgedAsync(CancellationToken ct = default)
	{
		if (_webSocket is null) throw new Exception("WebSocket not initialized");
		await _webSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Acknowledged", ct);
	}
	public async Task CloseIntentionalAsync(CancellationToken ct = default)
	{
		if (_webSocket is null) throw new Exception("WebSocket not initialized");
		await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Intentional", ct);
	}
	public ValueTask SendMessageAsync(ReadOnlyMemory<byte> messageBytes, WebSocketMessageType messageType, bool endOfMessage)
		=> _outBoundChannel.Writer.WriteAsync
		(
			new(messageBytes, messageType, endOfMessage),
			Ct
		);
	public bool TrySendMessage(ReadOnlyMemory<byte> messageBytes, WebSocketMessageType messageType, bool endOfMessage)
		=> _outBoundChannel.Writer.TryWrite
		(
			new(messageBytes, messageType, endOfMessage)
		);

	/// <summary>
	/// Continuous SENDER Loop (Outbound)
	/// </summary>
	private async Task StartContinuousSendLoopAsync(CancellationToken ct)
	{
		try
		{
			// Continuously read as long as items are available or the channel isn't completed
			while (_webSocket?.State == WebSocketState.Open && !ct.IsCancellationRequested)
			{
				await foreach (var message in _outBoundChannel.Reader.ReadAllAsync(ct))
				{
					var (messageBytes, messageType, endOfMessage) = message;
					await _webSocket.SendAsync(messageBytes, messageType, endOfMessage, ct);
				}
			}
		}
		catch (OperationCanceledException)
		{
			// Normal execution pathway during shutdown/disposal
			Logger.LogDebug("-- [Send loop] OperationCanceled.");
		}
		catch (WebSocketException ex)
		{
			Logger.LogError(ex, "-- [Send loop] WebSocketException :");
		}
		catch (Exception ex)
		{
			// Log connection exceptions here (e.g., unexpected client drop)
			Logger.LogError(ex, "-- [Send loop] Exception :");
		}
	}

	/// <summary>
	/// Continuous RECEIVER Loop (Inbound)
	/// </summary>
	private async Task StartContinuousReceiveLoopAsync(CancellationToken ct)
	{
		try
		{
			// buffer for reading chunks.
			BufferMemory = (new byte[_websocketWorker.BufferSize]).AsMemory<byte>();
			while (_webSocket?.State == WebSocketState.Open && !ct.IsCancellationRequested)
			{
				var result = await _webSocket.ReceiveAsync(BufferMemory, ct);

				if (result.MessageType is WebSocketMessageType.Close)
				{
					if (_webSocket is
						{
							State: WebSocketState.CloseReceived,
							State: not WebSocketState.Closed
						}
					)
					{
						await CloseAcknowledgedAsync(default);
					}
					break;
				}
				var slice = BufferMemory[..result.Count];
				InboundMessage inboundMessage = new(slice, result.MessageType, result.EndOfMessage);

				await _websocketWorker.DoAssemble(inboundMessage);
				BufferMemory.Span.Clear(); //- Clear buffer
			}
		}
		catch (OperationCanceledException) { }
		catch (WebSocketException ex) when (ex.InnerException is HttpListenerException)
		{
			Logger.LogDebug(ex, "-- [Receive loop] WebSocketException : Client Force Disconnected Websocket.");
		}
		catch (WebSocketException ex)
		{
			Logger.LogWarning(ex, "-- [Receive loop] WebSocketException :");
		}
		catch (Exception ex)
		{
			Logger.LogError(ex, "-- [Receive loop] Exception :");
		}
		finally
		{
			Logger.LogInformation("Dropping Websocket Connection.");
			_outBoundChannel.Writer.TryComplete();
			Logger.LogInformation("Websocket Connection Dropped Successfully.");
		}
	}

	public ValueTask DisposeAsync()
	{
		// Cancel any active ReceiveAsync blocking calls
		// InternalCts.Cancel();
		// InternalCts.Dispose();

		// Dispose the native WebSocket resources
		_webSocket?.Dispose();
		_webSocket = null;
		_mainLoop = null;

		GC.SuppressFinalize(this); // Tell GC this is manual GC
		return ValueTask.CompletedTask;
	}

	public void Dispose()
	{
		// Dispose the native WebSocket resources
		_webSocket?.Dispose();
		_webSocket = null;
		_mainLoop = null;

		GC.SuppressFinalize(this); // Tell GC this is manual GC
	}
}
