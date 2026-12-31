using Arma3WebService.Managers;
using Components;
using Components.Entity;

namespace Arma3WebService.Handler;

public sealed class DiscordBotRequestHandler(
	BinaryStreamManager binaryStreamManager,
	ILogger<DiscordBotRequestHandler> logger
)
{
	private delegate Task<A3Result> ReceivedAction(WebsocketServer connection, Arma3PayloadServiceRequest payload);
	public Task<A3Result> OnReceived(WebsocketServer connection, Arma3PayloadServiceRequest payload)
	{
		var ActionType = payload.ActionType;
		ReceivedAction action = (ActionType) switch
		{
			Arma3PayloadServiceRequest.RequestType.printLog => ReceiveRptLineAction,
			Arma3PayloadServiceRequest.RequestType.ExportLog => RptFileAction,
			_ => throw new IndexOutOfRangeException($"Received unknown ActionType: {ActionType}")
		};

		return action(connection, payload);
	}
	private async Task<A3Result> ReceiveRptLineAction(WebsocketServer connection, Arma3PayloadServiceRequest request)
	{
		if (request.Payload is not Arma3PayloadBinary binaryPayload)
			return request.Fail("Invalid Respond payload format");

		var payloadId = binaryPayload.GetIdentifier(connection.websocketContext.GetIdentity());

		if (!DiscordBotAdminSubmitHelper.SubmittedModalSockets
				.TryGetValue(request.RequestGuildId, out var modalSocket))
		{
			return request.Fail($"No submitted print log modal socket found\n RequestGuildId : {request.RequestGuildId}.");
		}

		//- Wait for binary complete
		var (_, WrittenContent) = await binaryStreamManager.AddBinaryAsync(payloadId, binaryPayload, new MemoryStream());
		var (metaData, writeStream, _) = WrittenContent;

		try
		{
			using (WrittenContent)
			{
				var content = "```ts\n";
				using (StreamReader sr = new(writeStream))
				{
					string? line;
					while ((line = await sr.ReadLineAsync()) is not null)
					{
						content += line.Trim(' ', '\r', '\n');
						content += "\n";
					}
				}
				content += "```";

				if (content.Length >= 2000)
					throw new OverflowException($"\"{nameof(ReceiveRptLineAction)}\" Content length exceeds 2000 characters.");

				await modalSocket.RespondAsync(text: content, ephemeral: true);
			}

			logger.LogInformation("{Function} - \"{FileName}\" uploaded.", nameof(ReceiveRptLineAction), metaData.FileName);
			return request.Ok();
		}
		catch (TimeoutException)
		{
			return request.Fail($"{nameof(ReceiveRptLineAction)} - SubmitModal Request timeout !!");
		}
		catch (OverflowException ex)
		{
			return request.Fail(ex.Message);
		}
		finally
		{
			DiscordBotAdminSubmitHelper.SubmittedModalSockets.Remove(request.RequestGuildId, out _);
		}
	}

	private async Task<A3Result> RptFileAction(WebsocketServer connection, Arma3PayloadServiceRequest request)
	{
		if (request.Payload is not Arma3PayloadBinary binaryPayload)
			return request.Fail("Invalid Respond payload format");

		try
		{
			var payloadId = binaryPayload.GetIdentifier(connection.websocketContext.GetIdentity());

			if (!DiscordBotAdminSubmitHelper.SubmittedModalSockets
					.TryGetValue(request.RequestGuildId, out var modalSocket))
			{
				return request.Fail($"No submitted print log modal socket found\n RequestGuildId : {request.RequestGuildId}.");
			}

			//- Wait for binary complete
			var (_, WrittenContent) = await binaryStreamManager.AddBinaryAsync(payloadId, binaryPayload, new MemoryStream());
			var (metaData, writeStream, _) = WrittenContent;

			using (WrittenContent)
			{
				await modalSocket.RespondWithFileAsync(
					fileStream: writeStream,
					fileName: binaryPayload.FileName,
					ephemeral: true
				);
			}

			logger.LogInformation("{Function} - RPT File \"{FileName}\" Uploaded.", nameof(RptFileAction), metaData.FileName);
			return request.Ok();
		}
		catch (TimeoutException)
		{
			return request.Fail($"{nameof(RptFileAction)} - SubmitModal Request timeout !!");
		}
		finally
		{
			DiscordBotAdminSubmitHelper.SubmittedModalSockets.Remove(request.RequestGuildId, out _);
		}
	}
}
