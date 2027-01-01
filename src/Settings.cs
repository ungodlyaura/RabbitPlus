using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Reloaded.Mod.Interfaces;

namespace RabbitSteel.ShopReroll;

public sealed class Settings : IUpdatableConfigurable {
    [Category("Discord"),DisplayName("Rich Presence"),DefaultValue(true)]
    public bool DiscordEnabled {get;set;}=true;
    [Category("Discord"),DisplayName("Allow joining my Steam lobby"),DefaultValue(false)]
    public bool DiscordJoin {get;set;}
    [Category("Discord"),DisplayName("Show character"),DefaultValue(true)]
    public bool DiscordClass {get;set;}=true;
    [Category("Discord"),DisplayName("Show level"),DefaultValue(true)]
    public bool DiscordLevel {get;set;}=true;
    [Category("Discord"),DisplayName("Show health"),DefaultValue(true)]
    public bool DiscordHealth {get;set;}=true;
    [Category("Discord"),DisplayName("Show stage"),DefaultValue(true)]
    public bool DiscordStage {get;set;}=true;
    [Category("Discord"),DisplayName("GitHub button"),DefaultValue(true)]
    public bool DiscordGithub {get;set;}=true;
    [Category("Controls"), DisplayName("Teammate opacity when faded (%)"), DefaultValue(25)]
    public int TeammateOpacity {get;set;}=25;
    [Category("Controls"), DisplayName("Normalize keyboard and controller"), DefaultValue(false)]
    [Description("Use one local player. Switch devices with a key, controller button or stick. Leave off for local co-op. Restart to apply.")]
    public bool NormalizeInput { get; set; }
    [Category("Shop"), DisplayName("Refresh shop"), DefaultValue(true)]
    public bool Refresh { get; set; } = true;
    [Category("Shop"), DisplayName("Freeze upgrade or potion"), DefaultValue(true)]
    public bool Freeze { get; set; } = true;
    [Category("Loot"), DisplayName("Reroll chests"), DefaultValue(true)]
    public bool Chest { get; set; } = true;
    [Category("Multiplayer"), DisplayName("Late join"), DefaultValue(true)]
    [Description("Experimental. Use a Friends Only lobby with matching Rabbit+ versions.")]
    public bool Join { get; set; } = true;
    [Category("Multiplayer"), DisplayName("Missed chests (host)"), DefaultValue(RewardMode.Choose)]
    public RewardMode Rewards { get; set; } = RewardMode.Choose;
    [Category("Run"), DisplayName("Continue Run"), DefaultValue(true)]
    public bool Continue { get; set; } = true;
    [Category("Results"), DisplayName("Support statistics"), DefaultValue(true)]
    public bool Support { get; set; } = true;
    [Category("Run"), DisplayName("Endless mode"), DefaultValue(true)]
    public bool Endless { get; set; } = true;
    [Category("Loot"), DisplayName("Allow shared chest picks"), DefaultValue(true)]
    public bool SharedLoot { get; set; } = true;
    [Category("Inventory"), DisplayName("Show DPS estimates"), DefaultValue(true)]
    [Description("Start with DPS estimates enabled. Toggle during play with the preview panel.")]
    public bool ShowDps { get; set; } = true;
    [Category("Multiplayer"), DisplayName("Allow reconnects"), DefaultValue(true)]
    public bool Reconnect {get;set;}=true;
    [Category("Loot"),DisplayName("Ten-item opening chest"),DefaultValue(true)]
    public bool BigChest {get;set;}=true;
    [Category("Loot"),DisplayName("Unlimited equipment"),DefaultValue(true)]
    public bool UnlimitedLoot {get;set;}=true;
    [Category("Shop"),DisplayName("Permanent potions at double price"),DefaultValue(true)]
    public bool LongPotions {get;set;}=true;
    [Category("Run"),DisplayName("Endless protection limits"),DefaultValue(true)]
    public bool ProtectionLimits {get;set;}=true;
    [Category("Run"),DisplayName("Half gold in Endless"),DefaultValue(true)]
    public bool HalfGold {get;set;}=true;
    [Category("Run"),DisplayName("Allow host debug menu"),DefaultValue(false)]
    public bool HostDebug {get;set;}
    [Browsable(false)] public int PickSeconds {get;set;}=-1;
    [Browsable(false)] public int StartSpeed {get;set;}=100;
    [Browsable(false)] public int StartHearts {get;set;}
    [Browsable(false)] public int LobbySize {get;set;}
    internal bool Capture => Join || Reconnect || Continue;

    internal byte Flags => (byte)((Refresh ? 1 : 0) | (Freeze ? 2 : 0) | (Chest ? 4 : 0) | (Join ? 8 : 0) | (Continue ? 16 : 0) | (Endless ? 32 : 0) | (SharedLoot ? 64 : 0));
    [Browsable(false), JsonIgnore] public string ConfigName => "Rabbit+ (restart game to apply)";
    [Browsable(false), JsonIgnore] public string FilePath { get; private set; } = "";
    [Browsable(false), JsonIgnore] public Action Save => Write;
    public event Action<IUpdatableConfigurable>? ConfigurationUpdated;
    public void DisposeEvents() => ConfigurationUpdated = null;

    private void Write() {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented=true }));
        ConfigurationUpdated?.Invoke(this);
    }

    internal static Settings Load(string directory) {
        var path = Path.Combine(directory, "Config.json");
        Settings settings;
        try {
            settings = File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new();
        } catch (JsonException) { settings = new(); }
        catch (IOException) { settings = new(); }
        if(!LobbyRules.Seconds.Contains(settings.PickSeconds))settings.PickSeconds=-1;
        if(!LobbyRules.Speeds.Contains(settings.StartSpeed))settings.StartSpeed=100;
        if(settings.StartHearts is <0 or >63)settings.StartHearts=0;
        settings.FilePath = path;
        return settings;
    }
}

public sealed class Configurator : IConfiguratorV3 {
    private string directory = "";
    private Settings? settings;
    public void SetConfigDirectory(string configDirectory) { directory = configDirectory; settings = null; }
    public void SetContext(in ConfiguratorContext context) { }
    public void SetModDirectory(string modDirectory) { }
    public void Migrate(string oldDirectory, string newDirectory) { }
    public bool TryRunCustomConfiguration() => false;
    public IUpdatableConfigurable[] Configurations => [settings ??= Settings.Load(directory)];
    public IConfigurable[] GetConfigurations() => Configurations;
}
