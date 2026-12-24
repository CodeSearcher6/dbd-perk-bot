using Xunit;

namespace DBDPerkBot.Tests;

public class FontLockTests
{
    [Fact]
    public void FontFilesCanBeReplacedWhileBotIsRunning()
    {
        using var env = new TestEnv();
        var composer = new ImageComposer(env.Store());

        if (OperatingSystem.IsWindows())
        {
            foreach (var font in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "assets", "Fonts"), "*.ttf"))
                File.WriteAllBytes(font, File.ReadAllBytes(font));
        }
        else if (OperatingSystem.IsLinux())
        {
            Assert.DoesNotContain("Montserrat", File.ReadAllText("/proc/self/maps"));
        }

        GC.KeepAlive(composer);
    }
}
