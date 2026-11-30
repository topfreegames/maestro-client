using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

const string scheduler = "test-scheduler";
const string room = "test-room";
const string routePrefix = $"/scheduler/{scheduler}/rooms/{room}/";
const string metadata = """{"label":"ação"}""";
const string address = """{"host":"localhost","ports":[{"name":"tcp","port":12000}]}""";
const string success = """{"success":true}""";

using var socket = new TcpListener(IPAddress.Loopback, 0);
socket.Start();
var port = ((IPEndPoint)socket.LocalEndpoint).Port;
socket.Stop();

using var listener = new HttpListener();
var baseUrl = $"http://127.0.0.1:{port}";
listener.Prefixes.Add(baseUrl + "/");
listener.Start();
var requests = Channel.CreateUnbounded<Request>();
int rejectNextPing = 0;
var server = ServeRequests();

if (args.Contains("--auto-ping"))
{
    var elapsed = Stopwatch.StartNew();
    MaestroClient.Initialize(baseUrl, scheduler, room, pingInterval: 0.5f);
    using var automaticPing = await ExpectRequest("PUT", "ping");
    Check(elapsed.Elapsed >= TimeSpan.FromMilliseconds(400), "fractional auto-ping interval");
    Check(automaticPing.RootElement.GetProperty("status").GetString() == "pending", "initial room status");
}
else
{
    if (args.Contains("--environment"))
        MaestroClient.Initialize(baseUrl, autoPing: false);
    else
    {
        CheckThrows<NotSupportedException>(() =>
            MaestroClient.Initialize(baseUrl, scheduler, room, onTerminatingFunction: () => { }));
        CheckThrows<ArgumentOutOfRangeException>(() =>
            MaestroClient.Initialize(baseUrl, scheduler, room, pingInterval: 0));
        CheckThrows<InvalidOperationException>(() =>
            MaestroClient.Initialize(baseUrl, scheduler, "", autoPing: false));
        Check(MaestroClient.Address == null, "failed initialization must leave the client uninitialized");
        MaestroClient.Initialize(baseUrl, scheduler, room, autoPing: false, metadata: metadata);
    }

    Check(MaestroClient.Address == address, "address");
    using var addressRequest = await ExpectRequest("GET", "address");

    Interlocked.Exchange(ref rejectNextPing, 1);
    Check(!MaestroClient.TryPing(MaestroClient.Status.Ready, 0), "rejected ready acknowledgement");
    using var initialReady = await ExpectRequest("PUT", "ping");
    CheckRoomState(initialReady.RootElement, MaestroClient.Status.Ready, 0);

    Check(MaestroClient.TryPing(MaestroClient.Status.Ready, 0), "accepted ready acknowledgement");
    using var readyPing = await ExpectRequest("PUT", "ping");
    CheckRoomState(readyPing.RootElement, MaestroClient.Status.Ready, 0);

    Check(MaestroClient.TryPing(MaestroClient.Status.Occupied, 1, metadata), "occupied acknowledgement");
    using var occupiedPing = await ExpectRequest("PUT", "ping");
    CheckRoomState(occupiedPing.RootElement, MaestroClient.Status.Occupied, 1);
    CheckMetadata(occupiedPing.RootElement);

    MaestroClient.Ping();
    using var legacyPing = await ExpectRequest("PUT", "ping");
    Check(legacyPing.RootElement.GetProperty("status").GetString() == "pending", "explicit pings leave legacy state alone");
    Check(legacyPing.RootElement.GetProperty("running_matches").GetInt32() == 0, "legacy match count");

    MaestroClient.SetRunningMatches(7);
    foreach (var status in Enum.GetValues<MaestroClient.Status>())
    {
        MaestroClient.UpdateStatus(status);
        using var defaultStatus = await ExpectRequest("PUT", "status");
        CheckRoomState(defaultStatus.RootElement, status);
        Check(!defaultStatus.RootElement.GetProperty("metadata").EnumerateObject().Any(), "default status metadata");

        MaestroClient.UpdateStatus(status, metadata);
        using var statusWithMetadata = await ExpectRequest("PUT", "status");
        CheckRoomState(statusWithMetadata.RootElement, status);
        CheckMetadata(statusWithMetadata.RootElement);
    }

    MaestroClient.Ping();
    using var defaultPing = await ExpectRequest("PUT", "ping");
    CheckRoomState(defaultPing.RootElement, MaestroClient.Status.Terminated);
    if (!args.Contains("--environment"))
        CheckMetadata(defaultPing.RootElement);

    MaestroClient.Ping(metadata);
    using var pingWithMetadata = await ExpectRequest("PUT", "ping");
    CheckRoomState(pingWithMetadata.RootElement, MaestroClient.Status.Terminated);
    CheckMetadata(pingWithMetadata.RootElement);

    foreach (var (playerEvent, wireEvent) in new[]
    {
        (MaestroClient.Event.Join, "playerJoin"),
        (MaestroClient.Event.Left, "playerLeft")
    })
    {
        CheckResponse(MaestroClient.PlayerEvent(playerEvent));
        using var defaultEvent = await ExpectRequest("POST", "playerevent", wireEvent);
        Check(!defaultEvent.RootElement.GetProperty("metadata").EnumerateObject().Any(), "default player metadata");

        CheckResponse(MaestroClient.PlayerEvent(playerEvent, metadata));
        using var eventWithMetadata = await ExpectRequest("POST", "playerevent", wireEvent);
        CheckMetadata(eventWithMetadata.RootElement);
    }

    CheckResponse(MaestroClient.RoomEvent("matchEnd"));
    using var roomEvent = await ExpectRequest("POST", "roomevent", "matchEnd");
    Check(!roomEvent.RootElement.GetProperty("metadata").EnumerateObject().Any(), "default room event metadata");

    CheckResponse(MaestroClient.RoomEvent("matchEnd", metadata));
    using var roomEventWithMetadata = await ExpectRequest("POST", "roomevent", "matchEnd");
    CheckMetadata(roomEventWithMetadata.RootElement);
}

listener.Stop();
await server;
Console.WriteLine("Maestro .NET integration checks passed.");

async Task ServeRequests()
{
    try
    {
        while (listener.IsListening)
        {
            var context = await listener.GetContextAsync();
            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var path = context.Request.Url!.AbsolutePath;
            var body = await reader.ReadToEndAsync();
            var request = new Request(context.Request.HttpMethod, path, body);

            string payload = success;
            if (path.EndsWith("/address"))
                payload = address;
            else if (path.EndsWith("/ping") && Interlocked.Exchange(ref rejectNextPing, 0) == 1)
                payload = """{"success":false}""";
            var response = Encoding.UTF8.GetBytes(payload);
            context.Response.ContentLength64 = response.Length;
            await context.Response.OutputStream.WriteAsync(response);
            context.Response.Close();
            await requests.Writer.WriteAsync(request);
        }
    }
    catch (Exception error) when (!listener.IsListening &&
                                  (error is HttpListenerException or ObjectDisposedException))
    {
    }
}

async Task<JsonDocument> ExpectRequest(string method, string route, string? eventName = null)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var request = await requests.Reader.ReadAsync(timeout.Token);
    Check(request.Method == method && request.Path == routePrefix + route,
        $"expected {method} {routePrefix + route}, got {request.Method} {request.Path}");

    var json = JsonDocument.Parse(string.IsNullOrEmpty(request.Body) ? "{}" : request.Body);
    if (method != "GET")
        Check(json.RootElement.GetProperty("timestamp").TryGetInt64(out _), "numeric timestamp");
    if (eventName != null)
        Check(json.RootElement.GetProperty("event").GetString() == eventName, "event name");
    return json;
}

static void CheckRoomState(JsonElement payload, MaestroClient.Status status, int runningMatches = 7)
{
    Check(payload.GetProperty("status").GetString() == status.ToString().ToLowerInvariant(), "room status");
    Check(payload.GetProperty("running_matches").GetInt32() == runningMatches, "running match count");
}

static void CheckMetadata(JsonElement payload)
{
    Check(payload.GetProperty("metadata").GetProperty("label").GetString() == "ação", "UTF-8 metadata");
}

static void CheckResponse(string response)
{
    using var json = JsonDocument.Parse(response);
    Check(json.RootElement.GetProperty("code").GetInt32() == 200, "event response code");
    Check(json.RootElement.GetProperty("body").GetString() == success, "event response body");
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void CheckThrows<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}");
}

record Request(string Method, string Path, string Body);
