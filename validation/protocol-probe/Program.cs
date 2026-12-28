using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;

// Compatibility probe only. Uses Palantir's public, anonymous protocol v2.
// It never logs tokens or account identifiers and never invokes Report/SetInDungeon.
const string root = "https://palantir.puni.sh";
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

var meta = await http.GetFromJsonAsync<ServerMetadata>($"{root}/metadata", json);
if (meta is null) throw new Exception("metadata was empty");
Console.WriteLine($"metadata: protocol={meta.ProtocolVersion} name={meta.Name}");
if (meta.ProtocolVersion != 2) throw new Exception($"unexpected protocol {meta.ProtocolVersion}");

var authResponse = await http.PostAsJsonAsync($"{root}/auth", new AuthRequest(null), json);
Console.WriteLine($"auth: HTTP {(int)authResponse.StatusCode}");
if (!authResponse.IsSuccessStatusCode) throw new Exception("authentication failed");
var auth = await authResponse.Content.ReadFromJsonAsync<AuthResponse>(json);
if (auth is null || string.IsNullOrEmpty(auth.Token) || auth.AccountId == Guid.Empty)
    throw new Exception("authentication returned no usable token");
Console.WriteLine($"auth: anonymous token received (length {auth.Token.Length}), account hidden");

var received = new List<Marker>();
var presence = new PresenceStats(0, 0);
await using var hub = new HubConnectionBuilder()
    .WithUrl($"{root}/hub", options => options.AccessTokenProvider = () => Task.FromResult<string?>(auth.Token))
    .WithAutomaticReconnect()
    .Build();
hub.On<Marker>("ReceiveMarker", marker => { lock (received) received.Add(marker); });
hub.On<PresenceStats>("ReceivePresence", stats => presence = stats);
await hub.StartAsync();
Console.WriteLine($"signalr: state={hub.State} transport=negotiated");
presence = await hub.InvokeAsync<PresenceStats>("GetPresence");
Console.WriteLine($"presence: online={presence.Online} inDungeon={presence.InDungeon}");

var territoryIds = args.Length > 0 ? args.Select(ushort.Parse).ToArray() : new ushort[]
{
    561,562,563,564,565,593,594,595,596,597,598,599,600,601,602,603,604,605,606,607,
    770,771,772,782,773,783,774,784,775,785,
    1099,1100,1101,1102,1103,1104,1105,1106,1107,1108,
    1281,1282,1283,1284,1285,1286,1287,1288,1289,1290,
};

var results = new List<TerritoryResult>();
foreach (var territory in territoryIds)
{
    try
    {
        var markers = await hub.InvokeAsync<Marker[]>("Subscribe", territory);
        var bad = markers.Where(m => m.Territory != territory || m.Type is not (1 or 2) || !float.IsFinite(m.X) || !float.IsFinite(m.Y) || !float.IsFinite(m.Z)).ToArray();
        var traps = markers.Count(m => m.Type == 1);
        var hoards = markers.Count(m => m.Type == 2);
        var r = new TerritoryResult(territory, markers.Length, traps, hoards, markers.Count(m => m.Type == 1 && m.Confirmations >= 4), markers.Count(m => m.Type == 2 && m.Confirmations >= 2), bad.Length, null);
        results.Add(r);
        Console.WriteLine($"territory {territory}: total={r.Total} trap={r.Traps} hoard={r.Hoards} traps>=4={r.TrapThreshold} hoards>=2={r.HoardThreshold} invalid={r.Invalid}");
    }
    catch (Exception ex)
    {
        results.Add(new TerritoryResult(territory, 0, 0, 0, 0, 0, 0, ex.GetType().Name));
        Console.WriteLine($"territory {territory}: ERROR {ex.GetType().Name}: {ex.Message}");
    }
    await Task.Delay(80);
}

await hub.StopAsync();
var report = new
{
    CheckedAtUtc = DateTime.UtcNow,
    Metadata = meta.Name,
    Protocol = meta.ProtocolVersion,
    SignalRState = "Connected",
    presence.Online,
    presence.InDungeon,
    TerritoriesWithMarkers = results.Count(r => r.Total > 0),
    Territories = results,
    PushedMarkersDuringProbe = received.Count,
};
var output = args.Length > 0 ? null : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "live-probe-results.json");
if (output is not null)
    await File.WriteAllTextAsync(Path.GetFullPath(output), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"SUMMARY: territories={results.Count} withMarkers={results.Count(r => r.Total > 0)} markers={results.Sum(r => r.Total)} errors={results.Count(r => r.Error is not null)}");
if (results.Any(r => r.Error is not null)) Environment.ExitCode = 1;

record Marker(Guid Id, ushort Territory, byte Type, float X, float Y, float Z, int Confirmations = 0);
record PresenceStats(int Online, int InDungeon);
record ServerMetadata(string Name, string Motd, int ProtocolVersion);
record AuthRequest(Guid? AccountId);
record AuthResponse(Guid AccountId, string Token);
record TerritoryResult(ushort Territory, int Total, int Traps, int Hoards, int TrapThreshold, int HoardThreshold, int Invalid, string? Error);
