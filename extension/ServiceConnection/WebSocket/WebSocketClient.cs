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
	public async ValueTask SendRptLinesAsync(string accessName, string filePath, Arma3PayloadBinary payloadBinary, int requestLinesCount)
	{
		ArgumentNullException.ThrowIfNull(WebSocketStateMachine, nameof(WebSocketStateMachine));

		if (!HasConnection)
		{
			logger.LogError("WebSocket is not connected. Cannot send message.");
			return;
		}

		logger.LogInformation("Sending RPT : {requestLinesCount} lines", requestLinesCount);

		var sw = Stopwatch.StartNew();
		await using var fileStream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

		var lastLines = await GetLastLinesAsync(fileStream, requestLinesCount);

		var identifier = payloadBinary.GetIdentifier(accessName);
		var lineCount = lastLines.Length;
		var charCount = 0;

		Arma3PayloadBinaryContent content;
		ReadOnlyMemory<byte> bytes;
		for (int i = 0; i < lineCount; i++)
		{
			var line = lastLines[i];
			charCount += line.Length;

			content = new(identifier, Encoding.UTF8.GetBytes(line), false);
			bytes = content.ToJsonBytes();
			await WebSocketStateMachine.SendMessageAsync(bytes, WebSocketMessageType.Binary, true);
		}

		//- Send finish payload
		content = new(identifier, [], true);
		bytes = content.ToJsonBytes();
		await WebSocketStateMachine.SendMessageAsync(bytes, WebSocketMessageType.Binary, true);
		sw.Stop();

		if (lineCount != requestLinesCount)
		{
			var lastLine = lastLines[0].Trim('\n');
			logger.LogWarning("SendRptLines has reached limit: \"{lastLine}\".", lastLine);
		}
		logger.LogInformation("SendRptLines [{lineCount}]: {filePath}", lineCount, filePath);
		logger.LogInformation("{Function} Execution took: {Milliseconds} ms", nameof(SendRptLinesAsync), sw.ElapsedMilliseconds);

		static async Task<string[]> GetLastLinesAsync(FileStream stream, int count)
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

			//- From the last line
			const int lengthRestrict = 1950;
			var charCount = 0;

			Stack<string> stack = new (queue);
			queue.Clear(); //- Clear queue

			for (int i = 0; i < stack.Count; i++)
			{
				var lastLine = stack.Pop();
				var wLine = lastLine + '\n';
				queue.Enqueue(wLine);

				charCount += wLine.Length;
				if (charCount > lengthRestrict)
				{
					queue.TrimExcess();
					break;
				}
			}
			return [.. queue.Reverse()];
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
