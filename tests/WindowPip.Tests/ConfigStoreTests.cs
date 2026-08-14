using WindowPip.Config;
using Xunit;

namespace WindowPip.Tests;

public class ConfigStoreTests
{
    [Fact]
    public void RoundTrips_NonDefaultValues()
    {
        var original = new AppConfig
        {
            SummonHotkey = "Ctrl+Shift+M",
            DetachHotkey = "Ctrl+Shift+N",
            GrabModifier = "Ctrl",
            ControlThresholdWidth = 321,
            MinFrameWidth = 64,
            Frame = new FrameGeometryConfig
            {
                X = 1440,
                Y = 780,
                Width = 320,
                Height = 180,
                DisplayId = @"\\?\DISPLAY#GSM5B08#5&1234abcd&0&UID4353",
            },
        };

        var restored = ConfigStore.Deserialize(ConfigStore.Serialize(original));

        Assert.Equal(original, restored);
    }

    [Fact]
    public void MissingFile_YieldsDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"windowpip-missing-{Guid.NewGuid():N}.json");

        var loaded = ConfigStore.Load(path);

        Assert.Equal(new AppConfig(), loaded);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{\"schemaVersion\": 1, \"summonHot")] // truncated mid-write
    [InlineData("not json at all")]
    public void MalformedInput_YieldsDefaultsWithoutThrowing(string json)
    {
        var loaded = ConfigStore.Deserialize(json);

        Assert.Equal(new AppConfig(), loaded);
    }

    [Fact]
    public void UnknownSchemaVersion_KeepsWhatItRecognises()
    {
        // A future version adds fields this build has never heard of. Loading must
        // keep the values it does understand rather than discarding the file.
        const string json = """
            {
              "schemaVersion": 99,
              "summonHotkey": "Ctrl+Alt+K",
              "someFutureSetting": { "nested": true }
            }
            """;

        var loaded = ConfigStore.Deserialize(json);

        Assert.Equal(99, loaded.SchemaVersion);
        Assert.Equal("Ctrl+Alt+K", loaded.SummonHotkey);
        Assert.Equal(new AppConfig().DetachHotkey, loaded.DetachHotkey);
    }

    [Fact]
    public void Save_IsAtomic_AndLeavesNoTempFileBehind()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"windowpip-{Guid.NewGuid():N}");
        var path = Path.Combine(dir, "config.json");

        try
        {
            ConfigStore.Save(new AppConfig { ControlThresholdWidth = 250 }, path);

            Assert.True(File.Exists(path));
            Assert.False(File.Exists(path + ".tmp"));
            Assert.Equal(250, ConfigStore.Load(path).ControlThresholdWidth);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Save_OverwritesExistingFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"windowpip-{Guid.NewGuid():N}");
        var path = Path.Combine(dir, "config.json");

        try
        {
            ConfigStore.Save(new AppConfig { MinFrameWidth = 80 }, path);
            ConfigStore.Save(new AppConfig { MinFrameWidth = 120 }, path);

            Assert.Equal(120, ConfigStore.Load(path).MinFrameWidth);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
