using System.Net;
using System.Net.WebSockets;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Component.Websocket;

public class WebSocketStateMachine : IDisposable
{
	private Task? _mainLoop { get; set; }
	private WebSocket? _webSocket;
	private readonly ILogger Logger;
	private readonly IWebsocketWorker _websocketWorker;
	internal readonly CancellationTokenSource InternalCts;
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

	public WebSocketStateMachine(IWebsocketWorker websocketWorker, ILogger logger)
	{
		_websocketWorker = websocketWorker;
		Logger = logger;
		InternalCts = new();
	}
	public WebSocketStateMachine(IWebsocketWorker websocketWorker, ILogger logger, ReadOnlySpan<CancellationToken> cts)
	{
		_websocketWorker = websocketWorker;
		Logger = logger;
		InternalCts = CancellationTokenSource.CreateLinkedTokenSource(cts);
	}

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
		if (_mainLoop != null)
		{
			throw new InvalidOperationException("The processing loop is still running.");
		}
		_webSocket = webSocket;
		_mainLoop = Task.WhenAny(
			StartContinuousSendLoopAsync(InternalCts.Token),
			StartContinuousReceiveLoopAsync(InternalCts.Token)
		);

		return _mainLoop;
	}
	public async Task CloseAcknowledgedAsync()
	{
		if (_webSocket is null) throw new Exception("WebSocket not initialized");
		await _webSocket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Acknowledged", InternalCts.Token);
	}
	public async Task CloseIntentionalAsync()
	{
		if (_webSocket is null) throw new Exception("WebSocket not initialized");
		await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Intentional", InternalCts.Token);
	}
	public ValueTask SendMessageAsync(ReadOnlyMemory<byte> messageBytes, WebSocketMessageType messageType, bool endOfMessage)
		=> _outBoundChannel.Writer.WriteAsync
		(
			new(messageBytes, messageType, endOfMessage),
			InternalCts.Token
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
			while (
				_webSocket?.State == WebSocketState.Open &&
				await _outBoundChannel.Reader.WaitToReadAsync(ct)
			)
			{
				while (_outBoundChannel.Reader.TryRead(out var message))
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

			while (_webSocket?.State == WebSocketState.Open)
			{
				var result = await _webSocket.ReceiveAsync(BufferMemory, ct);

				if (result.MessageType is WebSocketMessageType.Close)
				{
					await CloseAcknowledgedAsync();
					break;
				}
				var slice = BufferMemory[..result.Count];
				_websocketWorker.DoAssemble(new(slice, result.MessageType, result.EndOfMessage));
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
			_websocketWorker.Dispose();
			_outBoundChannel.Writer.TryComplete();
			Logger.LogInformation("Websocket Connection Dropped Successfully.");
		}
	}

	public void Dispose()
	{
		if (!InternalCts.IsCancellationRequested)
		{
			// Cancel any active ReceiveAsync blocking calls
			InternalCts.Cancel();
			InternalCts.Dispose();

			// Dispose the native WebSocket resources
			_webSocket?.Dispose();
			_webSocket = null;
			_mainLoop = null;
		}

		GC.SuppressFinalize(this); // Tell GC this is manual GC
	}
}
