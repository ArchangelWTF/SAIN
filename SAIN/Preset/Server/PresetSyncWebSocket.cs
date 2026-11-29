using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
#if SPT5_IL2CPP
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
#else
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using WebSocketSharp;
#endif
using SAIN.Preset.Shared.Models.WS;

namespace SAIN.Preset.Server;

public sealed class PresetSyncWebSocket
{
    private const int RECONNECT_DELAY_MS = 10_000;

#if !SPT5_IL2CPP
    private static readonly JsonSerializerSettings _settings = new() { Converters = { new StringEnumConverter() } };
#endif
    private static readonly ConcurrentQueue<SAINPresetSyncMessage> _pending = new();

    public static PresetSyncWebSocket Instance { get; private set; }

    private static bool _startAttempted;
    private static volatile bool _resyncRequested;

    public static void Start()
    {
        if (_startAttempted)
        {
            return;
        }
        _startAttempted = true;
        try
        {
            _ = new PresetSyncWebSocket();
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"[SAIN] Preset sync unavailable: {ex.Message}");
        }
    }

#if SPT5_IL2CPP
    private readonly CancellationTokenSource _closed = new();
    private volatile bool _connected;

    public bool Connected => _connected;

    public PresetSyncWebSocket()
    {
        var endpoint = SAIN.Compatibility.PresetSyncEndpoint.Build(
            RequestHandler.Host, ServerConfigClient.WebSocketUrl, RequestHandler.SessionId);
        Instance = this;
        _ = ReceiveUpdates(endpoint, _closed.Token);
    }

    public void Close() => _closed.Cancel();

    private async Task ReceiveUpdates(Uri endpoint, CancellationToken closed)
    {
        var receiveBuffer = new byte[4096];
        while (!closed.IsCancellationRequested)
        {
            using var socket = new ClientWebSocket();
            socket.Options.SetRequestHeader("Cookie", "PHPSESSID=" + RequestHandler.SessionId);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(closed);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                // Reuse SPT's configured transport for its local server certificate.
                await socket.ConnectAsync(endpoint, RequestHandler.HttpClient.HttpClient, timeout.Token).ConfigureAwait(false);
                _connected = true;
                _resyncRequested = true;
                Logger.LogInfo("[SAIN] Preset sync socket connected; resyncing custom presets.");

                using var content = new MemoryStream();
                while (socket.State == WebSocketState.Open && !closed.IsCancellationRequested)
                {
                    var fragment = await socket.ReceiveAsync(receiveBuffer.AsMemory(), closed).ConfigureAwait(false);
                    if (fragment.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, closed).ConfigureAwait(false);
                        break;
                    }
                    if (fragment.MessageType != WebSocketMessageType.Text)
                        throw new InvalidDataException("Unexpected preset sync message type");
                    if (content.Length + fragment.Count > 256 * 1024)
                        throw new InvalidDataException("Preset sync message exceeds its size limit");

                    content.Write(receiveBuffer, 0, fragment.Count);
                    if (fragment.EndOfMessage)
                    {
                        QueueUpdate(Encoding.UTF8.GetString(content.GetBuffer(), 0, (int)content.Length));
                        content.SetLength(0);
                    }
                }
            }
            catch (OperationCanceledException) when (closed.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Logger.LogDebug($"[SAIN] Preset sync socket error: {ex.Message}");
            }
            finally
            {
                _connected = false;
            }

            try
            {
                await Task.Delay(RECONNECT_DELAY_MS, closed).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (closed.IsCancellationRequested)
            {
                return;
            }
        }
    }
#else
    private readonly WebSocket _webSocket;
    private bool _reconnecting;
    private bool _closing;

    public bool Connected
    {
        get { return _webSocket != null && _webSocket.ReadyState == WebSocketState.Open; }
    }

    public PresetSyncWebSocket()
    {
        Instance = this;

        string host = RequestHandler.Host.Replace("http", "ws");
        string url = $"{host}/sain/websocket/";

        _webSocket = new WebSocket(url) { WaitTime = TimeSpan.FromSeconds(15), EmitOnPing = true };

        _webSocket.OnMessage += onMessage;
        _webSocket.OnError += (sender, e) => Logger.LogDebug($"[SAIN] Preset sync socket error: {e.Message}");
        _webSocket.OnOpen += (sender, e) =>
        {
            _resyncRequested = true;
            Logger.LogInfo("[SAIN] Preset sync socket connected; resyncing custom presets.");
        };
        _webSocket.OnClose += (sender, e) =>
        {
            if (_closing || _reconnecting)
            {
                return;
            }
            Task.Run(reconnect);
        };

        try
        {
            _webSocket.ConnectAsync();
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"[SAIN] Could not open the preset sync socket, live updates disabled: {ex.Message}");
        }
    }

    public void Close()
    {
        _closing = true;
        try
        {
            _webSocket?.Close();
        }
        catch (Exception ex)
        {
            Logger.LogDebug($"[SAIN] Error closing preset sync socket: {ex.Message}");
        }
    }

    private void onMessage(object sender, MessageEventArgs e)
    {
        if (e == null || e.IsPing || string.IsNullOrEmpty(e.Data))
        {
            return;
        }
        QueueUpdate(e.Data);
    }
#endif

    private static void QueueUpdate(string json)
    {
        if (string.IsNullOrEmpty(json)) return;
        try
        {
#if SPT5_IL2CPP
            var message = Spt5Json.Deserialize<SAINPresetSyncMessage>(json);
#else
            var message = JsonConvert.DeserializeObject<SAINPresetSyncMessage>(json, _settings);
#endif
            if (message == null)
            {
                return;
            }

            if (message.Change != EPresetSyncChange.ConfigChanged && string.IsNullOrEmpty(message.PresetName))
            {
                return;
            }
            _pending.Enqueue(message);
        }
        catch (Exception ex)
        {
            Logger.LogError($"[SAIN] Malformed preset sync message: {ex.Message}");
        }
    }

    public static void Resync()
    {
        if (_resyncRequested)
        {
            _resyncRequested = false;
            try
            {
                PresetSync.ResyncCustomPresets();
            }
            catch (Exception ex)
            {
                Logger.LogError($"[SAIN] Preset resync after connect failed: {ex.Message}");
            }
        }

        // A change that happened in raid is applied once the raid ends.
        PresetSync.ProcessDeferred();

        while (_pending.TryDequeue(out var message))
        {
            try
            {
                if (message.Change == EPresetSyncChange.ConfigChanged)
                {
                    PresetSync.ApplyRemoteConfigChange();
                }
                else
                {
                    PresetSync.ApplyRemoteChange(message);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"[SAIN] Failed to apply pushed change '{message.PresetName}': {ex}");
            }
        }
    }

#if !SPT5_IL2CPP
    private async Task reconnect()
    {
        _reconnecting = true;
        while (_reconnecting && !_closing)
        {
            if (_webSocket.ReadyState == WebSocketState.Open)
            {
                break;
            }
            if (_webSocket.ReadyState != WebSocketState.Connecting)
            {
                try
                {
                    _webSocket.Connect();
                }
                catch (Exception ex)
                {
                    Logger.LogDebug($"[SAIN] Preset sync reconnect failed: {ex.Message}");
                }
            }

            await Task.Delay(RECONNECT_DELAY_MS);

            if (_webSocket.ReadyState == WebSocketState.Open)
            {
                break;
            }
        }
        _reconnecting = false;
    }
#endif
}
