using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using kitchenOS_Scada.Api.Features.Devices;
using kitchenOS_Scada.Api.Features.Devices.Contracts;
using kitchenOS_Scada.Api.Tests.Security;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace kitchenOS_Scada.Api.Tests.SystemTests;

// Run against a disposable Docker Compose stack, not the in-process test host.
[TestClass]
[TestCategory("System")]
[DoNotParallelize]
public sealed class KitchenOsSystemTests
{
    private readonly CookieContainer cookies = new();
    private HttpClient? client;
    private string? deviceId;

    [TestInitialize]
    public async Task Login()
    {
        string? url = Environment.GetEnvironmentVariable("KITCHENOS_SYSTEM_URL");
        if (string.IsNullOrWhiteSpace(url))
            Assert.Inconclusive("Set KITCHENOS_SYSTEM_URL to run against a local test stack.");

        string? email = Environment.GetEnvironmentVariable("KITCHENOS_SYSTEM_ADMIN_EMAIL");
        string? password = Environment.GetEnvironmentVariable("KITCHENOS_SYSTEM_ADMIN_PASSWORD");
        Assert.IsFalse(string.IsNullOrWhiteSpace(email), "Set the test administrator email.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(password), "Set the test administrator password.");

        client = new HttpClient(new HttpClientHandler
        {
            CookieContainer = cookies,
            AllowAutoRedirect = false
        })
        {
            BaseAddress = new Uri(url!),
            Timeout = TimeSpan.FromSeconds(15)
        };

        using var health = await client.GetAsync("/health");
        Assert.AreEqual(HttpStatusCode.OK, health.StatusCode);
        await TestIdentityProvider.RefreshCsrfAsync(client);
        using var login = await client.PostAsJsonAsync("/auth/login", new { email, password });
        Assert.AreEqual(HttpStatusCode.NoContent, login.StatusCode, "Test administrator login failed.");
        await TestIdentityProvider.RefreshCsrfAsync(client);
        using var database = await client.GetAsync("/health/database");
        Assert.AreEqual(HttpStatusCode.OK, database.StatusCode);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        try
        {
            if (client is not null && deviceId is not null)
            {
                using var deleted = await client.DeleteAsync("/devices/" + deviceId);
                Assert.IsTrue(deleted.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound,
                    "Could not remove the temporary test device.");
            }
        }
        finally
        {
            client?.Dispose();
        }
    }

    [TestMethod]
    public async Task RegisterReadAndRemoveMixer_UpdatesPersistedActiveInventory()
    {
        var created = await RegisterMixer();
        using var detail = await client!.GetAsync("/devices/" + created.DeviceId);
        Assert.AreEqual(HttpStatusCode.OK, detail.StatusCode);
        var found = await detail.Content.ReadFromJsonAsync<DeviceInventoryResponse>();
        Assert.IsNotNull(found);
        Assert.AreEqual(created.DeviceId, found.DeviceId);
        Assert.AreEqual(created.DeviceName, found.DeviceName);
        Assert.AreEqual("MIXER", found.DeviceType);
        Assert.IsTrue(found.IsActive);

        var inventory = await client.GetFromJsonAsync<List<DeviceInventoryResponse>>("/devices");
        Assert.IsTrue(inventory!.Any(device => device.DeviceId == created.DeviceId));

        using var removed = await client.DeleteAsync("/devices/" + created.DeviceId);
        Assert.AreEqual(HttpStatusCode.NoContent, removed.StatusCode);
        using var missing = await client.GetAsync("/devices/" + created.DeviceId);
        Assert.AreEqual(HttpStatusCode.NotFound, missing.StatusCode);
        inventory = await client.GetFromJsonAsync<List<DeviceInventoryResponse>>("/devices");
        Assert.IsFalse(inventory!.Any(device => device.DeviceId == created.DeviceId));
        deviceId = null;
    }

    [TestMethod]
    public async Task StartAndStopMixer_ReturnsLiveCommandResultsAndPersistsMotorTelemetry()
    {
        var created = await RegisterMixer();

        // Wait for real simulator telemetry to reach PostgreSQL before sending commands.
        await WaitForMotor(created.DeviceId, null);
        using var socket = new ClientWebSocket();
        socket.Options.Cookies = cookies;
        var endpoint = new UriBuilder(client!.BaseAddress!)
        {
            Scheme = client.BaseAddress!.Scheme == "https" ? "wss" : "ws",
            Path = "/ws"
        };
        using (var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            await socket.ConnectAsync(endpoint.Uri, connectTimeout.Token);

        await SendAndVerify(socket, created.DeviceId, "start", "on");
        await SendAndVerify(socket, created.DeviceId, "stop", "off");
    }

    private async Task<DeviceInventoryResponse> RegisterMixer()
    {
        string name = "System Test Mixer " + Guid.NewGuid().ToString("N");
        using var response = await client!.PostAsJsonAsync("/devices",
            new RegisterDeviceRequest(name, 4, "Temporary automated test device"));
        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<DeviceInventoryResponse>();
        Assert.IsNotNull(created);
        deviceId = created.DeviceId;
        Assert.AreEqual(name, created.DeviceName);
        return created;
    }

    private async Task SendAndVerify(ClientWebSocket socket, string id, string command, string motor)
    {
        using var response = await client!.PostAsJsonAsync("/devices/" + id + "/commands",
            new SendDeviceCommandRequest { CommandName = command });
        Assert.AreEqual(HttpStatusCode.Accepted, response.StatusCode);
        var queued = await response.Content.ReadFromJsonAsync<QueuedDeviceCommandResponse>();
        Assert.IsNotNull(queued);
        Assert.AreEqual(id, queued.DeviceId);
        Assert.AreEqual("queued", queued.Status);

        // Ignore unrelated telemetry/alarms and match the exact command ID.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            using var message = await ReadMessage(socket, timeout.Token);
            var root = message.RootElement;
            if (root.GetProperty("deviceId").GetString() != id ||
                root.GetProperty("eventName").GetString() != "command_result")
                continue;
            var body = root.GetProperty("message");
            if (body.GetProperty("commandId").GetString() != queued.CommandId)
                continue;
            Assert.AreEqual("acknowledged", body.GetProperty("status").GetString());
            break;
        }

        await WaitForMotor(id, motor);
    }

    private async Task WaitForMotor(string id, string? expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        while (!timeout.IsCancellationRequested)
        {
            var device = await client!.GetFromJsonAsync<DeviceInventoryResponse>(
                "/devices/" + id, timeout.Token);
            var motor = device?.ReadPoints?.FirstOrDefault(point => point.Name == "motor");
            if (motor?.Value is JsonElement value && value.ValueKind == JsonValueKind.String &&
                (expected is null || value.GetString() == expected))
                return;
            await Task.Delay(250, timeout.Token);
        }
        Assert.Fail("Expected motor telemetry was not persisted.");
    }

    private static async Task<JsonDocument> ReadMessage(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];
        using var stream = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            Assert.AreEqual(WebSocketMessageType.Text, result.MessageType);
            stream.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        return JsonDocument.Parse(stream.ToArray());
    }
}
