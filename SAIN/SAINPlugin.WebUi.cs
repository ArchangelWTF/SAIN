using System;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using SPT.Common.Http;
using UnityEngine;

namespace SAIN;

public partial class SAINPlugin
{
    private ConfigEntry<KeyboardShortcut> _webUiShortcut;

    private void BindWebUiShortcut()
    {
        if (Application.isBatchMode || Chainloader.PluginInfos.ContainsKey(AssemblyInfoClass.FikaHeadlessGUID))
        {
            return;
        }

        // Keep the original config key so players retain their custom binding.
        _webUiShortcut = Config.Bind(
            "SAIN Editor",
            "Open Editor Shortcut",
            new KeyboardShortcut(KeyCode.F6),
            "Open the current server's SAIN presets page in your default browser."
        );
    }

    private void UpdateWebUiShortcut()
    {
        if (_webUiShortcut == null || !_webUiShortcut.Value.IsDown() || !Application.isFocused)
        {
            return;
        }

        try
        {
            if (
                !Uri.TryCreate(RequestHandler.Host, UriKind.Absolute, out var server)
                || (server.Scheme != Uri.UriSchemeHttp && server.Scheme != Uri.UriSchemeHttps)
                || server.UserInfo.Length != 0
            )
            {
                Logger.LogWarning("Cannot open the SAIN WebUI because the server address is unavailable.");
                return;
            }

            Application.OpenURL(server.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/sain/presets");
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Could not open the SAIN WebUI: {ex.Message}");
        }
    }
}
