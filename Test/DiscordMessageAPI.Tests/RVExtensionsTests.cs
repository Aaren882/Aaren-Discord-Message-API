using Xunit;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using System.Net;

namespace DiscordMessageAPI.Tests;

public class RVExtensionsTests : IDisposable
{
	private readonly ExtensionHost _arma;
	private const string ExtensionFile = "discordmessageapiv2_x64";

    public RVExtensionsTests()
    {
        // #NOTE - "ExampleApp/Logs/..." still creates .log
        // Arma 3 naming convention: .dll on Windows, .so on Linux
        string libName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? Path.Join(GetTestCsprojPath(), "..", "..", $"{ExtensionFile}.dll")
            : Path.Join(GetTestCsprojPath(), "..", "..", $"{ExtensionFile}.so");

        _arma = new (libName);
    }

    private static string GetTestCsprojPath()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "ProjectFullPath")?.Value
            ?? throw new InvalidOperationException("Cannot found ProjectFullPath attribute.");
    }

    [Theory]
    [InlineData("RVExtensionFeatureFlags")]
    [InlineData("RVExtensionVersion")]
    [InlineData("RVExtensionArgs")]
    [InlineData("RVExtensionRegisterCallback")]
    public void RequiredArmaExports_Exist(string entryPoint)
    {
        Assert.True(_arma.HasExport(entryPoint), $"Missing Arma 3 entry point: {entryPoint}");
    }

    [Fact]
    public async Task RVExtensionArgs_ParsesArgumentsAndReturnsExpectedResult()
	{
		//- Initialize Extension
		_arma.CallVersion();

		const string parentDir = "Discord_Message_API";
		const string webhooksFile = $"{parentDir}/Webhooks.json";

		//- Create parentDir (Linux)
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !Directory.Exists(parentDir))
		{
			const string runtimeDir = $"/usr/share/dotnet/{parentDir}";
			if (!Directory.Exists(runtimeDir))
				Directory.CreateDirectory(runtimeDir);

			Directory.CreateSymbolicLink(parentDir, runtimeDir);
		}

		//- Create "Webhooks.json" from Env
		if (!File.Exists(webhooksFile))
		{
			string webhooksStr = Environment.GetEnvironmentVariable("DiscordMessageAPI_Webhooks")
				?? throw new InvalidOperationException("The required \"DiscordMessageAPI_Webhooks\" environment variable was not found.");
			// const string webhooksStr= "[\"123/aaa\",\"456/bbb\"]";

			var obj = new JsonObject
			{
				["Webhooks"] = JsonArray.Parse(webhooksStr)
			};

			//- Create and Write into the file
			await using var fs = File.Create(webhooksFile);
			fs.Write(Encoding.UTF8.GetBytes(obj.ToJsonString()));
		}

		var bytes = File.ReadAllBytes(webhooksFile);
		var jsonNode = JsonObject.Parse(bytes) ?? throw new JsonException("Failed to parse webhooks.json content.");;
		var webhooksArray = jsonNode["Webhooks"]?.AsArray();

        // Simulates SQF: "discordmessageapiv2" callExtension ["Init_Server", []]
		var (code, output) = _arma.CallExtensionArgs("Init_Server");
		Assert.True(webhooksArray?.Count == code, output);

		//- Try sending message
		var outputParser = JsonObject.Parse(output);
		var encrypted = outputParser?[0]?.AsArray() ?? throw new FormatException("Could not parse array from extension output.");
		const string message =
		"""
		{
			"Content":"Hello Discord!",
			"Avatar_Url":"",
			"Username":"Arma 3 Server",
			"Tts":false,
			"File":"",
			"Embeds":[
				{
					"fields":[
						{
							"name":"Field1",
							"inline":true,
							"value":"Value1"
						},
						{
							"name":"Field2",
							"inline":true,
							"value":"Value2"
						}
					],
					"color":"",
					"description":"Description",
					"timestamp":"true",
					"thumbnail":{
						"Url":""
					},
					"title":"Title",
					"image":{
						"Url":""
					},
					"footer":{
						"Text":"",
						"Icon_url":""
					},
					"author":{
						"Url":"",
						"Icon_url":"",
						"Name":""
					}
				}
			]
		}
		""";
		foreach (var item in encrypted)
		{
			var url = item?.ToJsonString();
			var (msgCode, msgOutput) = _arma
				.CallExtensionArgs(
					"SendMessage",
					$$"""
					{
						"MessageID":"",
						"Url":{{url}},
						"HandlerType":0
					}
					""",
					message
				);
			Assert.True(msgCode == 0, msgOutput);

			//-- Callback
			JsonNode? expectAnswer = JsonNode.Parse(
			$$"""
			{
				"type":3,
				"Function":"SendMessage",
				"Data":"[{{(int)HttpStatusCode.NoContent}}]"
			}
			""");
			JsonNode? responseAnswer = await GetRVCallbackData();

			//- Check callback
			Assert.Equal(
				expectAnswer?.ToJsonString(),
				responseAnswer?.ToJsonString()
			);
		}
	}

	private static async Task<JsonNode?> GetRVCallbackData()
	{
		JsonNode? expectAnswer = null;
		for (int i = 0; i < 5; i++)
		{
			await Task.Delay(TimeSpan.FromSeconds(i ^ 2));

			var callbacks = ExtensionHost.callbacks;
			if (callbacks.Count == 0) continue;

			var callbackMessage = callbacks.Dequeue();
			expectAnswer = JsonNode.Parse(callbackMessage.Data);
			break;
		}
		return expectAnswer;
	}

    public void Dispose() => _arma.Dispose();
}
