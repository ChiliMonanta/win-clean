using System.Runtime.InteropServices;

namespace WinClean.Core.IO;

public interface IRecycleBinMover
{
    /// <summary>Flyttar en fil eller mapp till papperskorgen. Falskt om det inte gick eller avbröts.</summary>
    bool MoveToRecycleBin(string path);
}

/// <summary>Flyttar till papperskorgen via Shell-API, så att det går att ångra.</summary>
public sealed class ShellRecycleBinMover : IRecycleBinMover
{
    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    // Varnar om något är för stort för papperskorgen och annars skulle raderas permanent.
    private const ushort FofWantNukeWarning = 0x4000;

    public bool MoveToRecycleBin(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return false;
        }

        var operation = new ShFileOpStruct
        {
            hwnd = IntPtr.Zero,
            wFunc = FoDelete,
            pFrom = Path.GetFullPath(path) + "\0\0",
            pTo = null,
            fFlags = (ushort)(FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi | FofWantNukeWarning),
        };

        var result = SHFileOperation(ref operation);
        return result == 0 && !operation.fAnyOperationsAborted;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOpStruct lpFileOp);
}
