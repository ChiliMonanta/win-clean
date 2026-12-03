namespace WinClean.Core.IO;

internal static class FileSystemWalk
{
    /// <summary>
    /// Ta med dolda filer och systemfiler, hoppa tyst över mappar vi inte har behörighet till.
    /// (Standardinställningen i .NET hoppar annars över dolda filer.)
    /// </summary>
    public static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        RecurseSubdirectories = false,
        MatchType = MatchType.Win32,
    };

    public static bool IsReparsePoint(FileSystemInfo info) => info.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>Listar poster i en mapp. Returnerar en tom lista om mappen inte går att läsa.</summary>
    public static FileSystemInfo[] SafeList(DirectoryInfo dir, string pattern = "*")
    {
        try
        {
            return dir.EnumerateFileSystemInfos(pattern, Options).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static long SafeLength(FileInfo file)
    {
        try
        {
            return file.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>Summerar storlek och antal filer i en mapp, utan att följa länkar.</summary>
    public static (long Bytes, long Files) Sum(DirectoryInfo root, CancellationToken ct)
    {
        long bytes = 0;
        long files = 0;
        var stack = new Stack<DirectoryInfo>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            foreach (var entry in SafeList(dir))
            {
                switch (entry)
                {
                    case FileInfo file:
                        bytes += SafeLength(file);
                        files++;
                        break;
                    case DirectoryInfo sub when !IsReparsePoint(sub):
                        stack.Push(sub);
                        break;
                }
            }
        }

        return (bytes, files);
    }
}
