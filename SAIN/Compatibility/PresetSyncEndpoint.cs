using System;

namespace SAIN.Compatibility;

public static class PresetSyncEndpoint
{
    public static Uri Build(string backendUrl, string advertisedUrl, string sessionId)
    {
        var backend = new Uri(backendUrl, UriKind.Absolute);
        if (backend.Scheme != Uri.UriSchemeHttp && backend.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Unsupported SPT backend scheme");
        if (string.IsNullOrEmpty(sessionId) || sessionId.Length != 24)
            throw new ArgumentException("An SPT profile session is required");
        foreach (char value in sessionId)
            if (!Uri.IsHexDigit(value)) throw new ArgumentException("Invalid SPT profile session");

        var endpoint = string.IsNullOrEmpty(advertisedUrl)
            ? new UriBuilder(backend) { Scheme = backend.Scheme == "https" ? "wss" : "ws" }
            : new UriBuilder(new Uri(advertisedUrl, UriKind.Absolute));
        if (endpoint.Scheme != "ws" && endpoint.Scheme != "wss")
            throw new ArgumentException("Unsupported preset socket scheme");
        if (!string.Equals(endpoint.Uri.IdnHost, backend.IdnHost, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(endpoint.UserName) || !string.IsNullOrEmpty(endpoint.Password)
            || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
            throw new ArgumentException("Preset socket must use the configured SPT host");
        if (backend.Scheme == "https" && endpoint.Scheme != "wss")
            throw new ArgumentException("Preset socket must preserve backend transport security");
        endpoint.Path = endpoint.Path.TrimEnd('/') + "/sain/websocket/" + sessionId;
        return endpoint.Uri;
    }
}
