namespace FinanceSentry.Tests.Unit.Architecture;

/// <summary>The production C# sources under backend/src that an architecture test scans.</summary>
internal static class BackendSource
{
    /// <summary>Every .cs file under the given folders of backend/src, with build output and generated migrations left out.</summary>
    internal static IEnumerable<(string Full, string Relative)> Files(IEnumerable<string> roots)
    {
        var src = Root();
        foreach (var root in roots)
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(src, root), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(src, file).Replace('\\', '/');
                if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.Contains("/Migrations/"))
                    continue;
                yield return (file, relative);
            }
        }
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "backend", "src");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException($"backend/src not found above {AppContext.BaseDirectory}");
    }
}
