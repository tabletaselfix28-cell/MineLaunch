using System.Diagnostics;
using System.Text.RegularExpressions;

namespace MineLaunch;

public record JavaInfo(string Path, int Major)
{
    public override string ToString() => $"Java {Major} ({Path})";
}

public static class JavaFinder
{
    public static List<JavaInfo> FindAll()
    {
        var found = new Dictionary<string, JavaInfo>(StringComparer.OrdinalIgnoreCase);

        void Add(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return;
                var full = System.IO.Path.GetFullPath(exe);
                if (found.ContainsKey(full)) return;
                found[full] = new JavaInfo(full, GetMajor(full));
            }
            catch { }
        }

        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrEmpty(javaHome))
            Add(System.IO.Path.Combine(javaHome, "bin", "java.exe"));

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "")
                     .Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try { Add(System.IO.Path.Combine(dir.Trim().Trim('"'), "java.exe")); } catch { }
        }

        var programFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };
        var vendors = new[]
        {
            "Java", "Eclipse Adoptium", "Microsoft", "Zulu", "BellSoft", "Amazon Corretto",
            "Semeru", "Eclipse Foundation", "AdoptOpenJDK"
        };
        foreach (var pf in programFolders)
        {
            if (string.IsNullOrEmpty(pf)) continue;
            foreach (var v in vendors)
            {
                var vd = System.IO.Path.Combine(pf, v);
                if (!Directory.Exists(vd)) continue;
                try
                {
                    foreach (var sub in Directory.GetDirectories(vd))
                        Add(System.IO.Path.Combine(sub, "bin", "java.exe"));
                }
                catch { }
            }
        }

        // Java incluido por el launcher oficial, si existe
        var mcRuntime = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft", "runtime");
        if (Directory.Exists(mcRuntime))
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(mcRuntime, "java.exe", SearchOption.AllDirectories))
                    Add(f);
            }
            catch { }
        }

        return found.Values.OrderBy(j => j.Major).ToList();
    }

    /// <summary>Java exacto si hay; si no, el más bajo que sea mayor al requerido.</summary>
    public static JavaInfo Pick(List<JavaInfo> all, int required)
    {
        var exact = all.FirstOrDefault(j => j.Major == required);
        if (exact != null) return exact;
        return all.Where(j => j.Major > required).OrderBy(j => j.Major).FirstOrDefault();
    }

    static int GetMajor(string javaExe)
    {
        try
        {
            var home = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(javaExe));
            var release = System.IO.Path.Combine(home, "release");
            if (File.Exists(release))
            {
                foreach (var line in File.ReadAllLines(release))
                {
                    if (line.StartsWith("JAVA_VERSION=", StringComparison.OrdinalIgnoreCase))
                        return ParseMajor(line.Substring(13).Trim().Trim('"'));
                }
            }
        }
        catch { }

        try
        {
            var psi = new ProcessStartInfo(javaExe, "-version")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            using var p = Process.Start(psi);
            var text = p.StandardError.ReadToEnd() + p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            var m = Regex.Match(text, "version \"([^\"]+)\"");
            if (m.Success) return ParseMajor(m.Groups[1].Value);
        }
        catch { }
        return 0;
    }

    static int ParseMajor(string v)
    {
        if (v.StartsWith("1."))
        {
            var m1 = Regex.Match(v, @"^1\.(\d+)");
            return m1.Success ? int.Parse(m1.Groups[1].Value) : 8;
        }
        var m = Regex.Match(v, @"^(\d+)");
        return m.Success ? int.Parse(m.Groups[1].Value) : 0;
    }
}
