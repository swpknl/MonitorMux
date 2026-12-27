using MonitorMux;
using Xunit;

public class Tests
{
    [Theory]
    [InlineData("0x11", 0x11)]
    [InlineData(" 0F ", 0x0F)]
    [InlineData("0XFF", 0xFF)]
    public void Parses_input_codes(string text, int expected)
    {
        Assert.True(InputCode.TryParse(text, out var value));
        Assert.Equal((uint)expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0x")]
    [InlineData("0x00")]
    [InlineData("0x100")]
    [InlineData("hdmi")]
    public void Rejects_bad_input_codes(string text) => Assert.False(InputCode.TryParse(text, out _));

    [Fact]
    public void Picks_remembered_monitor_even_if_silent() =>
        Assert.Equal(1, MonitorSelection.Pick([("a", true), ("b", false)], "b"));

    [Fact]
    public void Otherwise_picks_first_responding_monitor() =>
        Assert.Equal(2, MonitorSelection.Pick([("panel", false), ("x", false), ("y", true)], "gone"));

    [Fact]
    public void Falls_back_to_first_monitor() =>
        Assert.Equal(0, MonitorSelection.Pick([("a", false), ("b", false)], null));

    [Fact]
    public void Identical_models_keep_separate_codes_and_survive_a_reload()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "config.json");
        var config = new AppConfig { SelectedMonitor = "port1" };
        config.SetProfile("port1", "Model", new MonitorProfile { Hdmi1Code = 1 });
        config.SetProfile("port2", "Model", new MonitorProfile { Hdmi1Code = 2 });

        Assert.True(config.Save(path));
        var loaded = AppConfig.Load(path);
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);

        Assert.Equal("port1", loaded.SelectedMonitor);
        Assert.Equal(1, loaded.GetProfile("port1", "Model").Hdmi1Code);
        Assert.Equal(2, loaded.GetProfile("port2", "Model").Hdmi1Code);
        Assert.Equal(2, loaded.GetProfile("new-port", "Model").Hdmi1Code);
    }
}
