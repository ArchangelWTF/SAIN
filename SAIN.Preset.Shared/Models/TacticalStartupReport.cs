using System;

namespace SAIN.Preset.Shared.Models;

public class TacticalStartupReport
{
    public int Schema { get; set; }
    public Guid Launch { get; set; }
    public Guid Module { get; set; }
    public string Version { get; set; }
    public string Provider { get; set; }
    public string Step { get; set; }
    public string Error { get; set; }
}
