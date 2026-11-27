using System.Runtime.CompilerServices;

namespace DocumentRAG.Tests;

internal static class TestPaths
{
    /// <summary>The DocumentRAG project folder.</summary>
    public static string ProjectRoot { get; } = FindProjectRoot();

    private static string FindProjectRoot()
    {
        // 1. Walk up from the test output folder (normal `dotnet test`).
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "DocumentRAG.csproj")))
                return dir.FullName;
        }

        // 2. Output redirected elsewhere (-o): use this source file's location, tests/DocumentRAG.Tests/.
        var fromSource = Path.GetFullPath(Path.Combine(SourceDirectory(), "..", ".."));

        return File.Exists(Path.Combine(fromSource, "DocumentRAG.csproj"))
            ? fromSource
            : throw new DirectoryNotFoundException("DocumentRAG.csproj not found.");
    }

    private static string SourceDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
