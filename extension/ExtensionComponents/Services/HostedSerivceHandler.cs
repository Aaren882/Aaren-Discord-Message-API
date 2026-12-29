using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ExtensionComponents.Services;

public class HostedServiceHandler(
	ILogger<HostedServiceHandler> logger,
	IServiceProvider serviceProvider
) : IDisposable
{
	private readonly CancellationTokenSource Cts = new();

	/// <summary>
	/// Retrieves all background hosted services registered in the service provider.
	/// </summary>
	/// <returns>An array of <see cref="IHostedService"/> instances.</returns>
	private IHostedService[] GetHostedServices()
	{
		return [.. serviceProvider.GetServices<IHostedService>()];
	}

	public async Task StartAsync()
	{
		var hostedServices = GetHostedServices();
		logger.LogInformation("Starting Hosted Services. Count: {Count}", hostedServices.Length);

		// Start all Hosted Services
		try
		{
			foreach (var service in hostedServices)
			{
				await service.StartAsync(Cts.Token);
			}
		}
		catch (OperationCanceledException) when (Cts.IsCancellationRequested)
		{ }
		catch (Exception ex)
		{
			logger.LogError(ex, "FATAL Exception: {Message}", ex.Message);
		}
	}

	/// <summary>
	/// Start all IHostedService synchronously.
	/// </summary>
	public void Start()
		=> StartAsync().GetAwaiter().GetResult();

	public async Task StopAsync(CancellationToken cancellationToken = default)
	{
		await Cts.CancelAsync();

		var hostedServices = GetHostedServices();
		logger.LogInformation("Stopping Hosted Services. Count: {Count}", hostedServices.Length);

		foreach (var service in hostedServices.Reverse())
		{
			await service.StopAsync(cancellationToken);
		}
	}

	/// <summary>
	/// Stop all IHostedService synchronously.
	/// </summary>
	/// <param name="cancellationToken">Cancellation token for canceling this operation.</param>
	public void Stop(CancellationToken cancellationToken = default)
		=> StopAsync(cancellationToken).GetAwaiter().GetResult();

	public void Dispose()
	{
		Cts.Dispose();
		GC.SuppressFinalize(this);
	}
}
