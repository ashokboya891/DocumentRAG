using System.Collections.Concurrent;
using System.ComponentModel;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Services.Agents;

/// <summary>Which folders the file assistant may use ("FileAgent" in appsettings.json).</summary>
public class FileAgentOptions
{
    /// <summary>Name → path, e.g. "Downloads" → "%USERPROFILE%\Downloads". Nothing outside these is ever touched.</summary>
    public Dictionary<string, string> Roots { get; set; } = new Dictionary<string, string>();

    /// <summary>Stop looking after this many files, so a huge folder cannot hang the request.</summary>
    public int MaxScan { get; set; } = 20000;

    /// <summary>At most this many files in one move.</summary>
    public int MaxMove { get; set; } = 200;
}

/// <summary>One planned move: which file goes where.</summary>
public record FileMove(string From, string To);

/// <summary>
/// Moves that wait for a person's approval. The agent can only PLAN a move;
/// the files move only when someone approves it (POST /agents/approvals/{id}).
/// </summary>
public class FileMoveStore
{
    private readonly ConcurrentDictionary<string, List<FileMove>> _plans = new ConcurrentDictionary<string, List<FileMove>>();

    public void Save(string approvalId, List<FileMove> moves)
    {
        _plans[approvalId] = moves;
    }

    public void Forget(string approvalId)
    {
        _plans.TryRemove(approvalId, out _);
    }

    /// <summary>Runs an approved move. Returns null when the approval was not a file move.</summary>
    public string? Execute(string approvalId)
    {
        // TryRemove: a plan can only ever run once.
        if (!_plans.TryRemove(approvalId, out var moves))
        {
            return null;
        }

        var moved = 0;
        var missing = 0;
        var failed = new List<string>();

        foreach (var move in moves)
        {
            // The file may have changed since the plan was made.
            if (!File.Exists(move.From))
            {
                missing++;
                continue;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(move.To)!);
                File.Move(move.From, FreeName(move.To));
                moved++;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                failed.Add($"{Path.GetFileName(move.From)} ({ex.Message})");
            }
        }

        var result = $"Moved {moved} of {moves.Count} files.";

        if (missing > 0)
        {
            result += $" {missing} were no longer there.";
        }

        if (failed.Count > 0)
        {
            result += $" Could not move: {string.Join(", ", failed)}.";
        }

        return result;
    }

    /// <summary>Never overwrite: "photo.jpg" becomes "photo (1).jpg" when the name is taken.</summary>
    private static string FreeName(string path)
    {
        if (!File.Exists(path))
        {
            return path;
        }

        var folder = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);

        for (var i = 1; ; i++)
        {
            var candidate = Path.Combine(folder, $"{name} ({i}){extension}");

            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }
}

/// <summary>
/// 7.10 Real tools on the real file system: count, find, summarise, and PROPOSE a move.
/// Safety lives here in plain C#, not in the prompt:
///   - only the folders listed in FileAgent:Roots (anything else is refused),
///   - read-only, except moves, and a move only happens after a person approves it,
///   - nothing is ever deleted or overwritten.
/// </summary>
public class FileTools
{
    private static readonly Dictionary<string, string[]> Kinds = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["images"] = new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".svg", ".tif", ".tiff" },
        ["videos"] = new[] { ".mp4", ".mov", ".avi", ".mkv", ".wmv", ".webm", ".m4v", ".3gp" },
        ["documents"] = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".csv", ".md", ".rtf" },
        ["audio"] = new[] { ".mp3", ".wav", ".m4a", ".flac", ".aac", ".ogg" },
        ["archives"] = new[] { ".zip", ".rar", ".7z", ".tar", ".gz" }
    };

    private readonly FileAgentOptions _options;
    private readonly ApprovalStore _approvals;
    private readonly FileMoveStore _moves;

    /// <summary>Name → full path, only folders that really exist.</summary>
    private readonly Dictionary<string, string> _roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public FileTools(IOptions<FileAgentOptions> options, ApprovalStore approvals, FileMoveStore moves)
    {
        _options = options.Value;
        _approvals = approvals;
        _moves = moves;

        foreach (var root in _options.Roots)
        {
            var path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(root.Value));

            if (Directory.Exists(path))
            {
                _roots[root.Key] = path;
            }
        }

        var functions = new List<AIFunction>();
        functions.Add(AIFunctionFactory.Create(ListFolders, "list_folders"));
        functions.Add(AIFunctionFactory.Create(CountFiles, "count_files"));
        functions.Add(AIFunctionFactory.Create(FindFiles, "find_files"));
        functions.Add(AIFunctionFactory.Create(FolderSummary, "folder_summary"));
        functions.Add(AIFunctionFactory.Create(ProposeMove, "propose_move"));
        Functions = functions;
    }

    public IReadOnlyList<AIFunction> Functions { get; }

    public IReadOnlyCollection<string> RootNames
    {
        get { return _roots.Keys; }
    }

    // ---------------- The tools ----------------

    [Description("Lists the folders you may use, with their full paths.")]
    public string ListFolders()
    {
        if (_roots.Count == 0)
        {
            return "Error: no folders are configured (FileAgent:Roots in appsettings.json).";
        }

        var text = new StringBuilder();

        foreach (var root in _roots)
        {
            text.AppendLine($"{root.Key}: {root.Value}");
        }

        return text.ToString().TrimEnd();
    }

    [Description("Counts files in a folder. Use it for 'how many files / images / videos'.")]
    public string CountFiles(
        [Description("A folder name such as 'Downloads', or a subfolder such as 'Pictures\\Trips'")] string folder,
        [Description("all, images, videos, documents, audio or archives")] string kind = "all",
        [Description("true to also count files inside subfolders")] bool includeSubfolders = true)
    {
        var path = Resolve(folder, out var error);

        if (path == null)
        {
            return error;
        }

        if (!Directory.Exists(path))
        {
            return $"Error: the folder {path} does not exist.";
        }

        kind = NormalizeKind(kind);
        var kindError = CheckKind(kind);

        if (kindError != null)
        {
            return kindError;
        }

        var count = 0;
        var scanned = Scan(path, includeSubfolders, file =>
        {
            if (IsKind(file, kind))
            {
                count++;
            }
        });

        var where = includeSubfolders ? "including subfolders" : "not counting subfolders";
        var what = kind.Equals("all", StringComparison.OrdinalIgnoreCase) ? "files" : $"{kind.ToLowerInvariant()} files";
        // Hit the safety limit: lead with it, so the limit is never reported as the real number.
        if (scanned >= _options.MaxScan)
        {
            return $"{path} ({where}): too many files to count. I stopped after {_options.MaxScan} files " +
                   $"and found AT LEAST {count} {what} among them; the real number is higher.";
        }

        return $"{path} ({where}): {count} {what}.";
    }

    [Description("Finds files whose name contains some text, in all allowed folders. Returns their exact full paths.")]
    public string FindFiles(
        [Description("Part of the file name, e.g. 'invoice' or 'resume.pdf'")] string nameContains,
        [Description("all, images, videos, documents, audio or archives")] string kind = "all")
    {
        if (string.IsNullOrWhiteSpace(nameContains))
        {
            return "Error: say which file name to look for.";
        }

        kind = NormalizeKind(kind);
        var kindError = CheckKind(kind);

        if (kindError != null)
        {
            return kindError;
        }

        var found = new List<FileInfo>();

        foreach (var root in _roots.Values)
        {
            Scan(root, true, file =>
            {
                if (found.Count < 20 &&
                    file.Name.Contains(nameContains.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    IsKind(file, kind))
                {
                    found.Add(file);
                }
            });
        }

        if (found.Count == 0)
        {
            return $"No file whose name contains '{nameContains}' was found in {string.Join(", ", _roots.Keys)}.";
        }

        var text = new StringBuilder();
        text.AppendLine($"Found {found.Count} file(s){(found.Count == 20 ? " (showing the first 20)" : "")}:");

        foreach (var file in found)
        {
            text.AppendLine($"{file.FullName} ({Size(file.Length)}, changed {file.LastWriteTime:yyyy-MM-dd})");
        }

        return text.ToString().TrimEnd();
    }

    [Description("Describes a folder: how many files of each kind, the total size and the largest files.")]
    public string FolderSummary(
        [Description("A folder name such as 'Downloads'")] string folder)
    {
        var path = Resolve(folder, out var error);

        if (path == null)
        {
            return error;
        }

        if (!Directory.Exists(path))
        {
            return $"Error: the folder {path} does not exist.";
        }

        var counts = new Dictionary<string, int>();
        var total = 0L;
        var files = 0;
        var largest = new List<FileInfo>();

        var scanned = Scan(path, true, file =>
        {
            files++;
            total += file.Length;

            var kind = KindOf(file);
            counts[kind] = counts.GetValueOrDefault(kind) + 1;

            largest.Add(file);
            largest.Sort((a, b) => b.Length.CompareTo(a.Length));

            if (largest.Count > 5)
            {
                largest.RemoveAt(5);
            }
        });

        // Hit the safety limit: say so clearly, or the limit gets reported as the real number.
        var stoppedEarly = scanned >= _options.MaxScan;
        var text = new StringBuilder();

        if (stoppedEarly)
        {
            text.AppendLine($"{path}: MORE than {_options.MaxScan} files, too many to count. " +
                            $"I stopped after {_options.MaxScan} files; the counts below are only for those.");
        }
        else
        {
            text.AppendLine($"{path}: {files} files, {Size(total)} in total.");
        }

        foreach (var count in counts)
        {
            text.AppendLine($"- {count.Key}: {count.Value}");
        }

        if (largest.Count > 0)
        {
            text.AppendLine(stoppedEarly ? "Largest among the files looked at:" : "Largest:");

            foreach (var file in largest)
            {
                text.AppendLine($"- {file.FullName} ({Size(file.Length)})");
            }
        }

        return text.ToString().TrimEnd();
    }

    [Description("PLANS moving files from one folder to another. Nothing moves until a person approves it on the Approvals page.")]
    public string ProposeMove(
        [Description("all, images, videos, documents, audio or archives")] string kind,
        [Description("The folder to move from, e.g. 'Downloads'")] string fromFolder,
        [Description("The folder to move to, e.g. 'Pictures' or 'Pictures\\From downloads'")] string toFolder,
        [Description("Optional: only files whose name contains this text")] string nameContains = "")
    {
        var from = Resolve(fromFolder, out var fromError);

        if (from == null)
        {
            return fromError;
        }

        var to = Resolve(toFolder, out var toError);

        if (to == null)
        {
            return toError;
        }

        if (!Directory.Exists(from))
        {
            return $"Error: the folder {from} does not exist.";
        }

        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return "Error: the source and the destination are the same folder.";
        }

        kind = NormalizeKind(kind);
        var kindError = CheckKind(kind);

        if (kindError != null)
        {
            return kindError;
        }

        // Only the files directly in the source folder: moving whole subfolders is too easy to regret.
        var moves = new List<FileMove>();

        Scan(from, false, file =>
        {
            if (moves.Count < _options.MaxMove &&
                IsKind(file, kind) &&
                (nameContains.Length == 0 || file.Name.Contains(nameContains, StringComparison.OrdinalIgnoreCase)))
            {
                moves.Add(new FileMove(file.FullName, Path.Combine(to, file.Name)));
            }
        });

        if (moves.Count == 0)
        {
            return $"There are no {kind} files to move in {from}.";
        }

        var names = new List<string>();

        foreach (var move in moves)
        {
            if (names.Count == 5)
            {
                names.Add("…");
                break;
            }

            names.Add(Path.GetFileName(move.From));
        }

        var details = $"Move {moves.Count} {kind} file(s) from {from} to {to}: {string.Join(", ", names)}";
        var action = _approvals.Propose("move_files", details);
        _moves.Save(action.Id, moves);

        return $"Planned: move {moves.Count} {kind} file(s) from {from} to {to}. " +
               $"NOTHING has moved yet. A person must approve request {action.Id} on the Approvals page.";
    }

    // ---------------- Safety and helpers ----------------

    /// <summary>
    /// "Downloads" or "Pictures\Trips" or a full path → a full path, but ONLY inside an allowed folder.
    /// Returns null (and the reason) for anything else, e.g. "C:\Windows" or "Downloads\..\..\".
    /// </summary>
    internal string? Resolve(string folder, out string error)
    {
        error = "";
        var text = (folder ?? "").Trim().Trim('"');
        string? candidate = null;

        foreach (var root in _roots)
        {
            if (text.Equals(root.Key, StringComparison.OrdinalIgnoreCase))
            {
                candidate = root.Value;
                break;
            }

            if (text.StartsWith(root.Key + "\\", StringComparison.OrdinalIgnoreCase) ||
                text.StartsWith(root.Key + "/", StringComparison.OrdinalIgnoreCase))
            {
                candidate = Path.Combine(root.Value, text.Substring(root.Key.Length + 1));
                break;
            }
        }

        if (candidate == null && Path.IsPathFullyQualified(text))
        {
            candidate = text;
        }

        if (candidate != null)
        {
            // GetFullPath removes tricks like "..\..\" before the check.
            var full = Path.GetFullPath(candidate).TrimEnd('\\', '/');

            foreach (var root in _roots.Values)
            {
                var rootPath = root.TrimEnd('\\', '/');

                if (full.Equals(rootPath, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return full;
                }
            }
        }

        error = $"Error: '{folder}' is outside the folders I may use ({string.Join(", ", _roots.Keys)}).";
        return null;
    }

    /// <summary>Visits files (skipping hidden, system and unreadable ones). Returns how many were looked at.</summary>
    private int Scan(string folder, bool includeSubfolders, Action<FileInfo> visit)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = includeSubfolders,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
        };

        var scanned = 0;

        foreach (var path in Directory.EnumerateFiles(folder, "*", options))
        {
            if (scanned >= _options.MaxScan)
            {
                break;
            }

            scanned++;

            try
            {
                visit(new FileInfo(path));
            }
            catch (IOException)
            {
                // The file vanished while we looked: skip it.
            }
        }

        return scanned;
    }

    /// <summary>
    /// The LLM copies the user's own words: "photos", "pics", "movies", "pdfs"…
    /// Map them to the kinds the tools know, instead of failing (and the LLM then saying "0").
    /// </summary>
    internal static string NormalizeKind(string? kind)
    {
        var word = (kind ?? "").Trim().ToLowerInvariant();

        if (word.Length == 0 || word == "any" || word == "everything" || word == "file" || word == "files")
        {
            return "all";
        }

        foreach (var synonym in KindSynonyms)
        {
            foreach (var alias in synonym.Value)
            {
                if (word == alias)
                {
                    return synonym.Key;
                }
            }
        }

        return word;
    }

    private static readonly Dictionary<string, string[]> KindSynonyms = new Dictionary<string, string[]>
    {
        ["images"] = new[] { "image", "photo", "photos", "picture", "pictures", "pic", "pics", "jpg", "jpeg", "png", "screenshots", "wallpapers" },
        ["videos"] = new[] { "video", "movie", "movies", "film", "films", "clip", "clips", "mp4", "mkv", "episodes" },
        ["documents"] = new[] { "document", "docs", "doc", "pdf", "pdfs", "word", "excel", "spreadsheets", "text" },
        ["audio"] = new[] { "song", "songs", "music", "mp3", "mp3s", "recordings" },
        ["archives"] = new[] { "archive", "zip", "zips", "rar", "compressed" }
    };

    private static string? CheckKind(string kind)
    {
        if (kind.Equals("all", StringComparison.OrdinalIgnoreCase) || Kinds.ContainsKey(kind))
        {
            return null;
        }

        return $"Error: unknown kind '{kind}'. Use all, images, videos, documents, audio or archives.";
    }

    private static bool IsKind(FileInfo file, string kind)
    {
        if (kind.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var extension in Kinds[kind])
        {
            if (file.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string KindOf(FileInfo file)
    {
        foreach (var kind in Kinds)
        {
            foreach (var extension in kind.Value)
            {
                if (file.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase))
                {
                    return kind.Key;
                }
            }
        }

        return "other";
    }

    private static string Size(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
        {
            return $"{bytes / (1024.0 * 1024 * 1024):0.0} GB";
        }

        if (bytes >= 1024L * 1024)
        {
            return $"{bytes / (1024.0 * 1024):0.0} MB";
        }

        return $"{bytes / 1024.0:0} KB";
    }
}
