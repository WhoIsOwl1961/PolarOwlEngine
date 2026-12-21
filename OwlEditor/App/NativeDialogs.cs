using System.Runtime.InteropServices;

namespace OwlEditor;

/// <summary>
/// Системные окна Windows: выбор папки и файла (IFileOpenDialog через COM).
/// Окно модальное: пока оно открыто, редактор ждёт.
/// </summary>
internal static class NativeDialogs
{
    private const uint FOS_PICKFOLDERS = 0x20;
    private const uint FOS_FORCEFILESYSTEM = 0x40;
    private const uint FOS_PATHMUSTEXIST = 0x800;
    private const uint FOS_FILEMUSTEXIST = 0x1000;
    private const uint SIGDN_FILESYSPATH = 0x80058000;
    private const int ERROR_CANCELLED = unchecked((int)0x800704C7);

    /// <summary>Выбрать папку. null — отмена.</summary>
    public static string? PickFolder(string title, string? startFolder, nint owner) =>
        Show(title, startFolder, owner, FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST, filterName: null, filterPattern: null);

    /// <summary>Выбрать файл. filterPattern — например "*.png;*.wav". null — отмена.</summary>
    public static string? PickFile(string title, string? startFolder, nint owner, string? filterName = null, string? filterPattern = null) =>
        Show(title, startFolder, owner, FOS_FORCEFILESYSTEM | FOS_FILEMUSTEXIST, filterName, filterPattern);

    private static string? Show(string title, string? startFolder, nint owner, uint options, string? filterName, string? filterPattern)
    {
        if (!OperatingSystem.IsWindows())
            return null;
        IFileOpenDialog? dialog = null;
        try
        {
            dialog = (IFileOpenDialog)new FileOpenDialogRcw();
            dialog.GetOptions(out uint current);
            dialog.SetOptions(current | options);
            dialog.SetTitle(title);
            if (filterName is not null && filterPattern is not null)
            {
                var filters = new[] { new COMDLG_FILTERSPEC { pszName = filterName, pszSpec = filterPattern } };
                dialog.SetFileTypes((uint)filters.Length, filters);
            }
            if (!string.IsNullOrEmpty(startFolder) && Directory.Exists(startFolder)
                && SHCreateItemFromParsingName(startFolder, IntPtr.Zero, typeof(IShellItem).GUID, out var folderItem) == 0)
            {
                dialog.SetFolder(folderItem);
                Marshal.ReleaseComObject(folderItem);
            }

            int result = dialog.Show(owner);
            if (result == ERROR_CANCELLED || result != 0)
                return null;
            dialog.GetResult(out var item);
            item.GetDisplayName(SIGDN_FILESYSPATH, out nint pathPointer);
            string? path = Marshal.PtrToStringUni(pathPointer);
            Marshal.FreeCoTaskMem(pathPointer);
            Marshal.ReleaseComObject(item);
            return path;
        }
        catch (Exception exception)
        {
            EditorLog.Warning($"Окно выбора не открылось: {exception.Message}. Впиши путь вручную.");
            return null;
        }
        finally
        {
            if (dialog is not null)
                Marshal.ReleaseComObject(dialog);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

    [ComImport]
    [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialogRcw
    {
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct COMDLG_FILTERSPEC
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pszName;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string pszSpec;
    }

    // Порядок методов — как в таблице виртуальных функций IFileOpenDialog (shobjidl_core.h).
    [ComImport]
    [Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        [PreserveSig]
        int Show(nint parent);

        void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] COMDLG_FILTERSPEC[] filters);

        void SetFileTypeIndex(uint index);

        void GetFileTypeIndex(out uint index);

        void Advise(nint events, out uint cookie);

        void Unadvise(uint cookie);

        void SetOptions(uint options);

        void GetOptions(out uint options);

        void SetDefaultFolder(IShellItem item);

        void SetFolder(IShellItem item);

        void GetFolder(out IShellItem item);

        void GetCurrentSelection(out IShellItem item);

        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);

        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);

        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);

        void GetResult(out IShellItem item);

        void AddPlace(IShellItem item, int placement);

        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);

        void Close(int result);

        void SetClientGuid(ref Guid guid);

        void ClearClientData();

        void SetFilter(nint filter);

        void GetResults(out nint items);

        void GetSelectedItems(out nint items);
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint context, ref Guid handler, ref Guid riid, out nint result);

        void GetParent(out IShellItem parent);

        void GetDisplayName(uint sigdnName, out nint name);

        void GetAttributes(uint mask, out uint attributes);

        void Compare(IShellItem other, uint hint, out int order);
    }
}
