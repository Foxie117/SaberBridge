using System.Diagnostics;
using System.Security.Cryptography;

namespace SaberBridge.Core;

/// <summary>Local launch tree for Unity 2021.3.16f1. Does not change the Hub installation.</summary>
internal sealed class LinuxUnity : IDisposable
{
    // With -quit the Linux GUI editor can tear down its job queue before analytics flushes.
    // Only the entry points shipped with a delayed exit may run without -quit.
    public static string? DelayedExitMethod(string method) => method switch
    {
        "SaberBridge.QuestJobs.Run" => "SaberBridge.QuestJobs.RunAndExit",
        "VRM2BS.VrmToAvatarConverter.Run" => "VRM2BS.LinuxCommands.Vrm",
        "VRM2BS.PmxAvatarConverter.Run" => "VRM2BS.LinuxCommands.Pmx",
        "VRM2BS.VrcAvatarConverter.Run" => "VRM2BS.LinuxCommands.Vrc",
        "VRM2BS.AvatarToVrm.Run" => "VRM2BS.LinuxCommands.ToVrm",
        "VRM2BS.AvatarPreview.Run" => "VRM2BS.LinuxCommands.Preview",
        _ => null
    };

    // This particular Bee build can hang waiting for stdin after compilation on recent Linux.
    // Only adapt the stock executable we tested. Leave other builds and user wrappers alone.
    private const string BeeHash = "8DE18982D18DE0F47D7148EF4D3C49BC34B564778B3B7CB17AD0805E12914666";
    private const string Wrapper = """
        #!/bin/bash
        args=()
        for arg do
            if [[ "$arg" != "--stdin-canary" ]]; then args+=("$arg"); fi
        done
        exec "${0%/*}/bee_backend.original" "${args[@]}"
        """;

    private readonly string _root = Path.Combine(AppPaths.Temp, "editor-" + Guid.NewGuid().ToString("N"));
    public string Executable => Path.Combine(_root, "Editor", "Unity");

    public static LinuxUnity? Prepare(string executable)
    {
        if (!OperatingSystem.IsLinux() || Path.GetFileName(executable) != "Unity" ||
            Environment.GetEnvironmentVariable("SABERBRIDGE_DISABLE_BEE_FIX") == "1") return null;

        LinuxUnity? launch = null;
        try
        {
            string source = Path.GetDirectoryName(Path.GetFullPath(executable))!;
            string data = Path.Combine(source, "Data");
            string bee = Path.Combine(data, "bee_backend");
            if (!File.Exists(bee) || !File.Exists("/bin/bash")) return null;
            using (var stream = File.OpenRead(bee))
                if (Convert.ToHexString(SHA256.HashData(stream)) != BeeHash) return null;

            launch = new LinuxUnity();
            string editor = Path.GetDirectoryName(launch.Executable)!;
            string localData = Path.Combine(editor, "Data");
            Directory.CreateDirectory(localData, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            // Unity resolves Data relative to /proc/self/exe. A symlink for Unity would run the original Bee.
            File.Copy(executable, launch.Executable);
            LinkEntries(source, editor, "Unity", "Data");
            LinkEntries(data, localData, "bee_backend");
            File.CreateSymbolicLink(Path.Combine(localData, "bee_backend.original"), bee);
            string script = Path.Combine(localData, "bee_backend");
            File.WriteAllText(script, Wrapper.ReplaceLineEndings("\n") + "\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            AppLog.Write("unity", "Using local Linux Bee compatibility launcher for Unity 2021.3.16f1");
            return launch;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            launch?.Dispose();
            AppLog.Write("unity", $"Linux Bee compatibility launcher unavailable: {ex.Message}. Using installed editor.");
            return null;
        }
    }

    private static void LinkEntries(string source, string destination, params string[] skip)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            string name = Path.GetFileName(entry);
            if (skip.Contains(name)) continue;
            string link = Path.Combine(destination, name);
            if (Directory.Exists(entry)) Directory.CreateSymbolicLink(link, entry);
            else File.CreateSymbolicLink(link, entry);
        }
    }

    public static void Configure(ProcessStartInfo start)
    {
        // Optional per-editor libraries for the old .NET compiler. Keep the desktop environment intact.
        string? libs = Environment.GetEnvironmentVariable("SABERBRIDGE_UNITY_LIBS");
        if (string.IsNullOrEmpty(libs) || libs.Contains(':') || !Path.IsPathFullyQualified(libs) || !Directory.Exists(libs)) return;
        start.Environment.TryGetValue("LD_LIBRARY_PATH", out string? previous);
        start.Environment["LD_LIBRARY_PATH"] = string.IsNullOrEmpty(previous) ? libs : libs + ":" + previous;
    }

    public void Dispose()
    {
        try
        {
            // Remove only this launch's directory. Directory.Delete unlinks, never traverses, symlinks.
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("unity", $"Could not clean up temporary editor: {ex.Message}");
        }
    }
}
