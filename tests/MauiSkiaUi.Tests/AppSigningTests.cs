using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace MauiSkiaUi.Tests;

/// <summary>
/// The signing of the released demo and samples apps (docs/CodeSigning.md): the choices demo-publish.yml makes in its first
/// job, run as the workflow runs them, and scripts/android_signing_key.sh with stand-ins for gh and keytool.
/// </summary>
public class AppSigningTests : IDisposable
{
    private const string KeystoreSecret = "ANDROID_KEYSTORE_BASE64";

    /// <summary>Never the real one: should the real gh run in place of the stand-in, it has no secrets to overwrite.</summary>
    private const string Repository = "skiaui-tests.invalid/none";

    private static readonly string Root = FindRoot();

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("skiaui-signing-");

    public void Dispose()
    {
        _folder.Delete(recursive: true);
    }

    [Theory]
    [InlineData("v1.24.0", "", "org", "true", "release-signing")]
    [InlineData("v1.24.0", "true", "org", "true", "release-signing")]
    [InlineData("", "true", "org", "true", "test-signing")]
    [InlineData("", "false", "org", "false", "test-signing")]
    [InlineData("v1.24.0", "", "", "false", "release-signing")]
    public void OnlyReleasesAreSignedWithTheReleaseCertificate(string tag, string signWindows, string organization, string signed, string policy)
    {
        var (exitCode, output, outputs) = Select(tag, signWindows, organization, "Release");

        Assert.True(exitCode == 0, output);
        Assert.Contains($"sign-windows={signed}\n", outputs);
        Assert.Contains($"signing-policy={policy}\n", outputs);
    }

    [Fact]
    public void DebugBuildsAreNotSigned()
    {
        Assert.NotEqual(0, Select("", "true", "org", "Debug").ExitCode);
        Assert.Equal(0, Select("", "false", "org", "Debug").ExitCode);
    }

    /// <summary>The approval of the Windows apps can take hours: what attaches the other apps must not need it.</summary>
    [Fact]
    public void TheOtherAppsDoNotWaitForTheSigningOfTheWindowsApps()
    {
        var workflow = Workflow();

        Assert.DoesNotContain("sign-windows", Needs(workflow, "release-assets"));
        Assert.Contains("sign-windows", Needs(workflow, "release-signed-windows"));
    }

    [Fact]
    public void TheKeyScriptKeepsTheKeyTheRepositoryHas()
    {
        var (exitCode, output) = MakeKey($"{KeystoreSecret}\t2027-01-02T00:00:00Z");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("already has a key", output);
        Assert.False(File.Exists(Path.Combine(_folder.FullName, "gh.log")), "Secrets were set.");
        Assert.False(Directory.Exists(KeyFolder), "A key was made.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(KeystoreSecret, "--replace")]
    public void TheKeyScriptSetsAllSecrets(string secrets, params string[] options)
    {
        var (exitCode, output) = MakeKey(secrets, options);

        Assert.True(exitCode == 0, output);
        var set = File.ReadAllText(Path.Combine(_folder.FullName, "gh.log"));
        foreach (var name in new[] { KeystoreSecret, "ANDROID_KEYSTORE_PASSWORD", "ANDROID_KEY_ALIAS", "ANDROID_KEY_PASSWORD" })
            Assert.Contains($"secret set {name} -R {Repository}\n", set);
    }

    [Fact]
    public void TheKeyScriptShowsWhyKeytoolFailed()
    {
        var (exitCode, output) = MakeKey("", keytool: "echo 'Unable to locate a Java Runtime.' >&2; exit 1");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("Unable to locate a Java Runtime.", output);
        Assert.Empty(Directory.GetFiles(KeyFolder));
    }

    private string KeyFolder => Path.Combine(_folder.FullName, "key");

    private (int ExitCode, string Output, string Outputs) Select(string tag, string signWindows, string organization, string configuration)
    {
        var script = Path.Combine(_folder.FullName, "select.sh");
        File.WriteAllText(script, RunScript(Workflow(), "Select apps and platforms"));
        var outputs = Path.Combine(_folder.FullName, "outputs.txt");
        File.WriteAllText(outputs, "");
        var (exitCode, output) = Bash([script], new()
        {
            ["EVENT"] = "workflow_dispatch", ["APP"] = "demo", ["PLATFORMS"] = "windows", ["RELEASE_TAG"] = tag, ["SIGN_WINDOWS"] = signWindows,
            ["SIGNPATH_ORGANIZATION_ID"] = organization, ["CONFIG"] = configuration, ["GITHUB_OUTPUT"] = Slashes(outputs),
        });
        return (exitCode, output, File.ReadAllText(outputs));
    }

    private (int ExitCode, string Output) MakeKey(string secrets, string[]? options = null, string keytool = "while [[ $1 != -keystore ]]; do shift; done; echo key > \"$2\"")
    {
        var tools = _folder.CreateSubdirectory("tools").FullName;
        WriteTool(tools, "gh", "if [[ \"$2\" == list ]]; then echo \"$FAKE_SECRETS\"; else cat > /dev/null; echo \"$*\" >> \"$FAKE_LOG\"; fi");
        WriteTool(tools, "keytool", keytool);
        return Bash([Path.Combine(Root, "scripts", "android_signing_key.sh"), "-o", Slashes(KeyFolder), "-R", Repository, .. options ?? []], new()
        {
            ["FAKE_SECRETS"] = secrets, ["FAKE_LOG"] = Slashes(Path.Combine(_folder.FullName, "gh.log")),
            // Git Bash puts ~/bin before PATH, and the script's default folder is in the home folder.
            ["HOME"] = Slashes(_folder.FullName),
            ["PATH"] = tools + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
        });
    }

    private static void WriteTool(string folder, string name, string body)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, $"#!/usr/bin/env bash\n{body}\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static (int ExitCode, string Output) Bash(string[] arguments, Dictionary<string, string> environment)
    {
        var start = new ProcessStartInfo(BashPath()) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(Slashes(argument));
        foreach (var (name, value) in environment)
            start.Environment[name] = value;
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    /// <summary>On Windows Git's bash: the one first on PATH may be WSL's.</summary>
    private static string BashPath()
    {
        if (!OperatingSystem.IsWindows())
            return "bash";
        foreach (var folder in Environment.GetEnvironmentVariable("PATH")!.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!File.Exists(Path.Combine(folder, "git.exe")))
                continue;
            for (var directory = new DirectoryInfo(folder); directory is not null; directory = directory.Parent)
            {
                var bash = Path.Combine(directory.FullName, "bin", "bash.exe");
                if (File.Exists(bash))
                    return bash;
            }
        }
        throw new FileNotFoundException("Git's bash.exe not found from PATH.");
    }

    private static string Slashes(string path) => path.Replace('\\', '/');

    private static string Workflow() => File.ReadAllText(Path.Combine(Root, ".github", "workflows", "demo-publish.yml")).ReplaceLineEndings("\n");

    private static string Needs(string workflow, string job)
    {
        return Regex.Match(workflow, $@"^  {job}:\n(?:    .*\n)*?    needs: (.*)\n", RegexOptions.Multiline).Groups[1].Value;
    }

    /// <summary>The script of a step: the lines under its "run: |", without their indentation.</summary>
    private static string RunScript(string workflow, string step)
    {
        var lines = workflow[workflow.IndexOf($"- name: {step}\n", StringComparison.Ordinal)..].Split('\n');
        return string.Join('\n', lines.SkipWhile(line => line != "        run: |").Skip(1)
            .TakeWhile(line => line.Length == 0 || line.StartsWith("          ", StringComparison.Ordinal)).Select(line => line.Length == 0 ? line : line[10..]));
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SkiaUi.slnx")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("The repository was not found above the test output folder.");
    }
}
