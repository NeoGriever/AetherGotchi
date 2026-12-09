using Dalamud.Configuration;

namespace AetherGotchi;

public sealed class PluginConfig : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public float Scale { get; set; } = 4f;
    public float Volume { get; set; } = 0.5f;
    public float X { get; set; } = 100f;
    public float Y { get; set; } = 100f;
    public string DesignFile { get; set; } = "Tiger_Classic_v1.png";
    public bool ClickableMenuIcons { get; set; }
    public bool PinToTop { get; set; }
    public List<string> FavoriteDesigns { get; set; } = new();
    public PetState Pet { get; set; } = new();
}
