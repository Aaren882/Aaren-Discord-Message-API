using ExtensionComponents.Entity;
using ExtensionComponents.Tools;

namespace ExtensionComponents;

public static class ExtensionStartup
{
	private static string? _InitTime;
	public static string? InitTime
	{
		get => _InitTime;
		set {
			_InitTime = value;
			Util.RefreshKey();
		}
	}

	public static bool ExtensionWebhookInit { get; set; }
	public static WebhooksStorage? ALLWebhooks { get; set; }
}
