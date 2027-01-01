using System.Net.WebSockets;
using System.Threading.Channels;
using Components.Entity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ServiceConnection.WebService;

namespace ServiceConnection.Background;

public class ServiceRequestHandler(
	ILogger<ServiceRequestHandler> logger,
	ServiceInteractions ServiceInteractions
) : BackgroundService
{
	private readonly Channel<Arma3PayloadServiceRequest> channel = Channel.CreateBounded<Arma3PayloadServiceRequest>(
		new BoundedChannelOptions(100)
		{
			SingleReader = false,
			SingleWriter = true,
			FullMode = BoundedChannelFullMode.Wait
		}
	);

	internal ValueTask AddRequestAsync(Arma3PayloadServiceRequest request)
	{
		ArgumentNullException.ThrowIfNull(ServiceInteractions.WsClient);
		return channel.Writer.WriteAsync(request);
	}
	internal bool TryAddRequest(Arma3PayloadServiceRequest request)
	{
		ArgumentNullException.ThrowIfNull(ServiceInteractions.WsClient);
		return channel.Writer.TryWrite(request);
	}

	private async ValueTask GetRespond(Arma3PayloadServiceRequest request)
	{
		ArgumentNullException.ThrowIfNull(ServiceInteractions.WsClient);

		var RptDir = ServiceInteractions.RPTFile;
		ArgumentNullException.ThrowIfNull(RptDir);

		FileInfo RPTFileInfo = new(RptDir);

		//- which action should do
		Func<ValueTask>? task = null;
		switch (request.ActionType)
		{
			case Arma3PayloadServiceRequest.RequestType.printLog: //- Send Rpt lines
				Arma3PayloadBinary RptLineMetaData = new
				(
					RPTFileInfo.Name,
					RPTFileInfo.Length,
					RPTFileInfo.CreationTime
				);
				request = request with { Payload = RptLineMetaData };
				task = () => ServiceInteractions.WsClient.SendRptLinesAsync(ServiceInteractions!.AccessName, RptDir, RptLineMetaData, 50);
				break;
			case Arma3PayloadServiceRequest.RequestType.ExportLog: //- RequestRpt

				// Send Metadata (as text message)
				Arma3PayloadBinary BinaryMetaData = new
				(
					RPTFileInfo.Name,
					RPTFileInfo.Length,
					RPTFileInfo.CreationTime
				);

				request = request with { Payload = BinaryMetaData };
				task = () => ServiceInteractions.WsClient.SendBinaryAsync(ServiceInteractions!.AccessName, RptDir, BinaryMetaData);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(request), $"Unsupported Request: {request}");
		}

		//- Put respond into websocket queue first
		logger.LogInformation("Processing request: {request}", request);

		//- Send MetaData
		var payload = request.ToJsonBytes();
		await ServiceInteractions.WsClient.SendAsync(payload, WebSocketMessageType.Text, true);
		await task.Invoke();
	}

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		logger.LogInformation("{Service} service started. HashCode : {HashCode}, Thread : {ThreadID}", nameof(ServiceRequestHandler), channel.GetHashCode(), Environment.CurrentManagedThreadId);

		try
		{
			await Parallel.ForEachAsync<Arma3PayloadServiceRequest>(
				channel.Reader.ReadAllAsync(stoppingToken),
				new ParallelOptions()
				{
					MaxDegreeOfParallelism = 5,
					CancellationToken = stoppingToken
				},
				async (request, ct) =>
				{
					try
					{
						await GetRespond(request);
					}
					catch (ArgumentNullException ex)
					{
						logger.LogWarning(ex, "Request processing failed due to null argument.");
					}
					catch (ArgumentOutOfRangeException ex)
					{
						logger.LogWarning(ex, "Invalid request.");
					}
					catch (Exception ex)
					{
						logger.LogError(ex, "An error occurred while processing the request.");
					}
				}
			);
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			logger.LogInformation("{Service} shutdown gracefully.", nameof(ServiceRequestHandler));
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "FATAL: \"{Service}\" Something went wrong.", nameof(ServiceRequestHandler));
		}
	}
}
