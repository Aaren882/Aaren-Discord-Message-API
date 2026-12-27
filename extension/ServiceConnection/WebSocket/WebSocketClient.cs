using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using Component.Websocket;
using Component.Websocket.Assembler;
using Components.Entity;
using Microsoft.Extensions.Logging;

namespace ServiceConnection.WebSocket;

public sealed class WebsocketClient(
	IServiceProvider serviceProvider,
	IWebSocketDataAssembler dataAssembler,
	ClientWebSocketPayloadProcessor payloadProcessor,
	ILogger<WebsocketClient> logger
) : WebsocketWorker(serviceProvider, dataAssembler, payloadProcessor)
{
	public event Action? Connected;
	public event Action? Disconnected;
	public ClientWebSocketPayloadProcessor ClientWebSocketPayloadProcessor => payloadProcessor;

	public async ValueTask SendBinaryAsync(string accessName, string filePath, Arma3PayloadBinary payloadBinary)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));

		if (!HasConnection)
		{
			logger.LogError("WebSocket is not connected. Cannot send message.");
			return;
		}

		logger.LogInformation("Sending Binary: \n File: {File} \n Header: {header}", filePath, payloadBinary);
		var totalChunks = payloadBinary.TotalChunks;
		if (totalChunks < 1)
		{
			FileInfo fileInfo = new(filePath);
			totalChunks = payloadBinary.TotalChunks = (int)Math.Ceiling((double)fileInfo.Length / BufferSize);
		}
		// Send Chunks (as binary messages)
		await using (FileStream fs = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, BufferSize))
		{
			var readBuffer = (new byte[BufferSize]).AsMemory<byte>();
			var identifier = payloadBinary.GetIdentifier(accessName);

			for (var i = 1; i < totalChunks + 1; i++)
			{
				int readLength = await fs.ReadAsync(readBuffer, CancellationToken);
				Arma3PayloadBinaryContent content = new(identifier, readBuffer[..readLength].ToArray(), i == totalChunks);

				logger.LogDebug("SendBinaryAsync (Progress): {i}/{TotalChunks}", i, totalChunks);
				var payload = content.ToJsonBytes();
				await WebSocketStateMachine.SendMessageAsync(payload, WebSocketMessageType.Binary, true);
			}
		}

		logger.LogInformation("Sent Binary: {File}", filePath);
	}
	public async ValueTask SendRptLinesAsync(string accessName, string filePath, Arma3PayloadBinary payloadBinary, int linesCount)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));

		if (!HasConnection)
		{
			logger.LogError("WebSocket is not connected. Cannot send message.");
			return;
		}

		logger.LogInformation("Sending RPT : {linesCount} lines", linesCount);

		var sw = Stopwatch.StartNew();
		await using var fileStream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

		var lastLines = await GetLastLinesAsync(fileStream, linesCount);

		var identifier = payloadBinary.GetIdentifier(accessName);
		var lineCount = lastLines.Count;
		var charCount = 0;

		Arma3PayloadBinaryContent content;
		ReadOnlyMemory<byte> bytes;
		foreach (var (line, i) in lastLines.Select((value, i) => (value, i)))
		{
			var wLine = line + "\n";
			charCount += wLine.Length;

			if (charCount > 1980)
			{
				logger.LogWarning("SendRptLines has reached limit: \"{line}\".", line);
				lineCount = i;
				break;
			}

			content = new(identifier, Encoding.UTF8.GetBytes(wLine), false);
			bytes = content.ToJsonBytes();
			await WebSocketStateMachine.SendMessageAsync(bytes, WebSocketMessageType.Binary, true);
		}
		logger.LogInformation("SendRptLines [{lineCount}]: {filePath}", lineCount, filePath);

		content = new(identifier, [], true);
		bytes = content.ToJsonBytes();
		await WebSocketStateMachine.SendMessageAsync(bytes, WebSocketMessageType.Binary, true);

		sw.Stop();
		logger.LogInformation("{Function} Execution took: {Milliseconds} ms", nameof(SendRptLinesAsync), sw.ElapsedMilliseconds);

		static async Task<List<string>> GetLastLinesAsync(FileStream stream, int count)
		{
			if (count <= 0) return [];
			using StreamReader reader = new(stream, Encoding.UTF8);
			Queue<string> queue = new(count);

			string? line;
			while ((line = await reader.ReadLineAsync()) is not null)
			{
				if (queue.Count == count) queue.Dequeue();
				queue.Enqueue(line);
			}
			return [.. queue];
		}
	}
	public async Task StartAsync(string uri, string? authToken)
	{
		if (WebSocketStateMachine is not null) throw new InvalidOperationException("Websocket Connection is already Established...");

		ClientWebSocket webSocket = new();
		if (authToken != null)
			webSocket.Options.SetRequestHeader("Authorization", "Bearer " + authToken);

		await webSocket.ConnectAsync(new(uri), CancellationToken);
		logger.LogInformation("Connected to server.");

		_ = base.StartAsync(webSocket) //- Don't block the thread (Client-Side)
			.ContinueWith(_ =>
			{
				logger.LogInformation("Disconnected from server.");
				try
				{
					Disconnected?.Invoke();
				}
				catch (Exception e)
				{
					logger.LogError(e, "WebSocket disconnected event threw an exception.");
				}
			});

		try
		{
			Connected?.Invoke();
		}
		catch (Exception e)
		{
			logger.LogError(e, "WebSocket connected event threw an exception.");
		}
	}
}
