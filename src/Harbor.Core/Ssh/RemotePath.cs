using System.Text;

namespace Harbor.Core.Ssh;

/// <summary>POSIX path helpers for the SFTP explorer; remote paths always use <c>/</c>. SPEC FR-80, FR-81</summary>
public static class RemotePath
{
    /// <summary>Suffix of the file a copy is written to until it is complete. SPEC FR-81</summary>
    public const string PartialSuffix = ".harbor-part";

    private const string InvalidNameChars = "<>:\"/\\|?*";

    public static bool IsRoot(string path) => path.Length > 0 && path.All(c => c == '/');

    /// <summary><paramref name="name"/> inside <paramref name="folder"/>.</summary>
    public static string Combine(string folder, string name)
    {
        if (string.IsNullOrEmpty(folder)) return name;
        return folder.EndsWith('/') ? folder + name.TrimStart('/') : folder + "/" + name.TrimStart('/');
    }

    /// <summary>The folder of <paramref name="path"/>; <c>/</c> for <c>/</c> and <c>/a</c>.</summary>
    public static string Parent(string path)
    {
        var p = Normalize(path);
        if (IsRoot(p)) return "/";
        var i = p.LastIndexOf('/');
        return i < 0 ? "." : i == 0 ? "/" : p[..i];
    }

    /// <summary>The last segment of <paramref name="path"/>; empty for the root.</summary>
    public static string Name(string path)
    {
        var p = Normalize(path);
        if (IsRoot(p)) return "";
        return p[(p.LastIndexOf('/') + 1)..];
    }

    /// <summary>
    /// Collapses <c>//</c>, resolves <c>.</c> and <c>..</c> (never above <c>/</c>; a relative path keeps leading
    /// <c>..</c>), keeps relative paths relative and drops a trailing <c>/</c> except for the root.
    /// </summary>
    public static string Normalize(string path)
    {
        if (string.IsNullOrEmpty(path)) return path ?? "";
        var absolute = path[0] == '/';
        var stack = new List<string>();
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (stack.Count > 0 && stack[^1] != "..") stack.RemoveAt(stack.Count - 1);
                else if (!absolute) stack.Add("..");
                continue;
            }

            stack.Add(segment);
        }

        var joined = string.Join('/', stack);
        return absolute ? "/" + joined : joined.Length == 0 ? "." : joined;
    }

    /// <summary>The file a copy to <paramref name="path"/> is written to first.</summary>
    public static string PartialPath(string path) => path + PartialSuffix;

    /// <summary>
    /// A local (Windows) file name for a remote one: characters not allowed in Windows file names become <c>_</c> and
    /// trailing dots and spaces go. A fixed list, so it behaves the same on every OS.
    /// </summary>
    public static string LocalNameFor(string remoteName)
    {
        var sb = new StringBuilder(remoteName.Length);
        foreach (var c in remoteName) sb.Append(c < ' ' || InvalidNameChars.Contains(c) ? '_' : c);
        var name = sb.ToString().TrimEnd('.', ' ');
        return name.Length == 0 ? "_" : name;
    }
}
