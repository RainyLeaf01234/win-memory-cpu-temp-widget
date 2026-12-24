using Xunit;

namespace WinMemoryCPUTempWidget.Tests;

public class InstallScriptTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "scripts", "install.ps1")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void InstallScript_RegistersDelayedRetryLogonTrigger_WithIgnoreNew()
    {
        string script = File.ReadAllText(Path.Combine(RepoRoot(), "scripts", "install.ps1"));
        Assert.Contains("$logonTrigger = New-ScheduledTaskTrigger -AtLogOn -User $userId", script);
        Assert.Contains("$retryTrigger = New-ScheduledTaskTrigger -AtLogOn -User $userId", script);
        Assert.Contains("$retryTrigger.Delay = 'PT1M'", script);
        Assert.Contains("-Trigger @($logonTrigger, $retryTrigger)", script);
        Assert.Contains("-MultipleInstances IgnoreNew", script);
        Assert.Contains("-RestartCount 3", script);
        Assert.Contains("-RestartInterval (New-TimeSpan -Minutes 1)", script);
    }

    [Fact]
    public void PowerShellScripts_AreAsciiOnly()
    {
        string root = RepoRoot();
        string[] scripts =
        {
            "scripts/install.ps1",
            "scripts/uninstall.ps1",
            "install.ps1",
            "install-prebuilt.ps1",
            "build.ps1",
            "test.ps1",
            "package.ps1",
        };
        foreach (string rel in scripts)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(root, rel));
            Assert.All(bytes, b => Assert.True(b <= 0x7F, $"{rel} contains a non-ASCII byte"));
        }
    }
}
