namespace Stopbars.Pilot.Msfs;

/// <summary>
/// Copies the lamp package (shipped next to the program in package\stopbars-lights) into the MSFS 2024 Community folder, so the
/// user does not have to do it by hand. The folders are read from MSFS' own UserCfg.opt (Steam and Microsoft Store installs of MSFS 2024
/// and MSFS 2020; every installed one gets the package). The package is built with the 2024 tools; the MSFS 2020 copy is untested.
/// </summary>
static class PackageInstaller
{
    public static void EnsureInstalled(Action<string> log)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "package", "stopbars-lights");
        if (!Directory.Exists(source)) return;                       // development run: nothing shipped
        var targets = (Environment.GetEnvironmentVariable("STOPBARS_COMMUNITY_DIR") is { Length: > 0 } custom ? [custom] : CommunityFolders().ToList());
        if (targets.Count == 0) { log("MSFS Community folder not found. Copy the folder 'package\\stopbars-lights' into your Community folder by hand."); return; }
        foreach (var community in targets)
        {
            var target = Path.Combine(community, "stopbars-lights");
            try
            {
                if (Same(source, target)) { log($"Lamp package is up to date ({community})."); continue; }
                if (Directory.Exists(target)) Directory.Delete(target, true);
                Copy(source, target);
                log($"Lamp package installed into {community}. Restart MSFS if it is already running.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log($"Could not install the lamp package into {community} ({e.Message}). Close MSFS and start this program again.");
            }
        }
    }

    static IEnumerable<string> CommunityFolders()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var configs = new[]
        {
            Path.Combine(roaming, "Microsoft Flight Simulator 2024", "UserCfg.opt"),                                        // 2024 Steam
            Path.Combine(local, "Packages", "Microsoft.Limitless_8wekyb3d8bbwe", "LocalCache", "UserCfg.opt"),              // 2024 Microsoft Store / Xbox
            Path.Combine(roaming, "Microsoft Flight Simulator", "UserCfg.opt"),                                             // 2020 Steam
            Path.Combine(local, "Packages", "Microsoft.FlightSimulator_8wekyb3d8bbwe", "LocalCache", "UserCfg.opt"),        // 2020 Microsoft Store / Xbox
        };
        foreach (var cfg in configs.Where(File.Exists))
        {
            var line = File.ReadLines(cfg).FirstOrDefault(l => l.TrimStart().StartsWith("InstalledPackagesPath", StringComparison.OrdinalIgnoreCase));
            var start = line?.IndexOf('"') ?? -1;
            var end = line?.LastIndexOf('"') ?? -1;
            if (line is null || start < 0 || end <= start) continue;
            var community = Path.Combine(line.Substring(start + 1, end - start - 1), "Community");
            if (Directory.Exists(community)) yield return community;
        }
    }

    // layout.json lists every file with size and date, so equal layout.json means an equal package
    static bool Same(string source, string target) =>
        File.Exists(Path.Combine(target, "layout.json")) && File.ReadAllBytes(Path.Combine(source, "layout.json")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(target, "layout.json")));

    static void Copy(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var f in Directory.GetFiles(source)) File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(source)) Copy(d, Path.Combine(target, Path.GetFileName(d)));
    }
}
