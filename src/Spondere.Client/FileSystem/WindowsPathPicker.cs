using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Spondere.Client.FileSystem;

/// <summary>Presents the Windows common item dialog, in folder-pick or file-pick mode.</summary>
/// <remarks>
/// This is the dialog Windows itself shows for location selection, rather than the older shell browser.
/// <para>
/// The dialog blocks the thread that shows it, and COM requires a single-threaded apartment, so it runs on a thread
/// of its own. That thread lives only as long as the dialog. The dialog is owned by the foreground window, so it
/// opens in front of the browser rather than behind it.
/// </para>
/// <para>
/// Cancelling closes the dialog, because the browser has gone and nothing is waiting for the answer. The close is a
/// <c>WM_CLOSE</c> posted to the dialog's window, which is found by enumerating the windows on the apartment thread.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsPathPicker : PathPickerBase
{
    /// <summary>Reported by the dialog when the user dismisses it.</summary>
    private const int CancelledHResult = unchecked((int)0x800704C7);

    /// <summary>Posted to the dialog's window to close it.</summary>
    private const uint WmClose = 0x0010;

    /// <summary>The apartment thread currently showing a dialog, or zero when none is.</summary>
    /// <remarks>
    /// One dialog runs at a time, which <see cref="PathPickerBase"/> guarantees, so one slot is enough. The
    /// apartment thread clears the slot when it finishes.
    /// </remarks>
    private static int _dialogThreadId;

    /// <summary>Presents the Windows location dialog.</summary>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
    /// <returns>The outcome. Never null.</returns>
    protected override async Task<PathPickResult> PresentAsync(
        PathPickRequest request,
        CancellationToken cancellationToken)
    {
        TaskCompletionSource<PathPickResult> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        Thread apartment = new(() => completion.TrySetResult(RunDialog(request)))
        {
            IsBackground = true,
            Name = "spondere-path-picker"
        };

        apartment.SetApartmentState(ApartmentState.STA);
        apartment.Start();

        try
        {
            return await completion.Task.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            CloseDialogWindow();
            throw;
        }
    }

    /// <summary>Closes the dialog on screen, if there is one.</summary>
    private static void CloseDialogWindow()
    {
        int threadId = _dialogThreadId;

        if (threadId == 0)
            return;

        // The dialog is modal to its own thread, so it returns only for a message that thread
        // will process. WM_CLOSE is that message, and the window is found by thread because the
        // dialog does not publish a handle through the interface it exposes.
        EnumThreadWindows(
            (uint)threadId,
            static (window, _) =>
            {
                PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero);
                return true;
            },
            IntPtr.Zero);
    }

    /// <summary>Creates, shows, and reads the dialog. Runs on the apartment thread.</summary>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <returns>The outcome. Never null.</returns>
    private static PathPickResult RunDialog(PathPickRequest request)
    {
        _dialogThreadId = (int)GetCurrentThreadId();

        IFileDialog? dialog = null;

        try
        {
            dialog = (IFileDialog)new FileOpenDialog();
            dialog.SetOptions((uint)OptionsFor(request.Mode, request.AllowMultiple));
            dialog.SetTitle(request.Title);

            if (!string.IsNullOrWhiteSpace(request.StartPath) && Directory.Exists(request.StartPath))
                StartAt(dialog, request.StartPath);

            // The foreground window is the owner, so the dialog arrives in front of what the user
            // is looking at rather than behind it.
            int showResult = dialog.Show(GetForegroundWindow());

            // Show's own code is the answer: a result exists only after it succeeds, so a
            // cancelled dialog is read here and GetResult is never called for one.
            if (showResult == CancelledHResult)
                return PathPickResult.Cancelled();

            if (showResult < 0)
            {
                return PathPickResult.Failed(
                    $"The system location dialog could not open (0x{showResult:X8}). "
                    + "Try again, or type the path by hand.");
            }

            if (request.Mode == PickMode.File && request.AllowMultiple)
                return ReadPaths((IFileOpenDialog)dialog);

            return dialog.GetResult() is { } item
                ? ReadPath(item)
                : PathPickResult.Failed("The system location dialog returned no location.");
        }
        catch (COMException failure)
        {
            return PathPickResult.Failed(
                $"The system location dialog could not open (0x{failure.HResult:X8}). "
                + "Try again, or type the path by hand.");
        }
        finally
        {
            _dialogThreadId = 0;

            if (dialog is not null)
                Marshal.ReleaseComObject(dialog);
        }
    }

    /// <summary>The dialog's options: folders or files, filesystem only, and every path must exist.</summary>
    /// <remarks>
    /// The starting folder is applied separately through <c>SetFolder</c>, so the mode only decides whether the
    /// dialog selects folders. <see cref="FileOpenOptions.AllowMultiSelect"/> is only added for file picks; it
    /// requires reading the result through <see cref="IFileOpenDialog.GetResults"/> rather than <c>GetResult</c>.
    /// </remarks>
    /// <param name="mode">What the dialog asks the user to choose.</param>
    /// <param name="allowMultiple">Whether the dialog may return more than one file.</param>
    /// <returns>The option flags.</returns>
    private static FileOpenOptions OptionsFor(PickMode mode, bool allowMultiple) =>
        (mode == PickMode.Folder ? FileOpenOptions.PickFolders : 0)
        | (mode == PickMode.File && allowMultiple ? FileOpenOptions.AllowMultiSelect : 0)
        | FileOpenOptions.PathMustExist
        | FileOpenOptions.ForceFileSystem;

    /// <summary>Points the dialog at the caller's starting directory.</summary>
    /// <param name="dialog">The dialog to point.</param>
    /// <param name="startPath">The directory to open at.</param>
    private static void StartAt(IFileDialog dialog, string startPath)
    {
        IShellItem? folder = null;

        try
        {
            Guid shellItemId = typeof(IShellItem).GUID;

            if (SHCreateItemFromParsingName(startPath, IntPtr.Zero, ref shellItemId, out folder) >= 0 && folder is not null)
                dialog.SetFolder(folder);
        }
        finally
        {
            if (folder is not null)
                Marshal.ReleaseComObject(folder);
        }
    }

    /// <summary>Reads every chosen item's filesystem path, in dialog order.</summary>
    /// <remarks>
    /// Only valid when the dialog was opened with <see cref="FileOpenOptions.AllowMultiSelect"/>. The whole pick fails
    /// if any chosen item cannot be read.
    /// </remarks>
    /// <param name="dialog">The dialog the user answered.</param>
    /// <returns>The outcome. Never null.</returns>
    private static PathPickResult ReadPaths(IFileOpenDialog dialog)
    {
        IShellItemArray? items = null;

        try
        {
            dialog.GetResults(out items);
            items.GetCount(out uint count);

            if (count == 0)
                return PathPickResult.Failed("The system location dialog returned no location.");

            List<string> rawPaths = new((int)count);

            for (uint index = 0; index < count; index++)
            {
                items.GetItemAt(index, out IShellItem item);

                try
                {
                    string? path = DisplayName(item);

                    if (path is null)
                        return PathPickResult.Failed("The system location dialog returned no location.");

                    rawPaths.Add(path);
                }
                finally
                {
                    Marshal.ReleaseComObject(item);
                }
            }

            return CanonicalPickMany(rawPaths);
        }
        catch (COMException failure)
        {
            return PathPickResult.Failed(
                $"The system location dialog could not read the chosen files (0x{failure.HResult:X8}). "
                + "Try again, or type the path by hand.");
        }
        finally
        {
            if (items is not null)
                Marshal.ReleaseComObject(items);
        }
    }

    /// <summary>Reads the chosen item's filesystem path.</summary>
    /// <param name="item">The item the dialog returned.</param>
    /// <returns>The outcome. Never null.</returns>
    private static PathPickResult ReadPath(IShellItem item)
    {
        try
        {
            string? path = DisplayName(item);

            return path is null
                ? PathPickResult.Failed("The system location dialog returned no location.")
                : CanonicalPickMany([path]);
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    /// <summary>Reads one item's filesystem path without releasing the item.</summary>
    /// <param name="item">The item to read.</param>
    /// <returns>The path, or null when the shell returned none.</returns>
    private static string? DisplayName(IShellItem item)
    {
        IntPtr buffer = IntPtr.Zero;

        try
        {
            item.GetDisplayName(SigdnFileSysPath, out buffer);
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            if (buffer != IntPtr.Zero)
                Marshal.FreeCoTaskMem(buffer);
        }
    }

    /// <summary>The display-name form that yields a filesystem path.</summary>
    private const uint SigdnFileSysPath = 0x80058000;

    /// <summary>The common item dialog's option flags.</summary>
    /// <remarks>
    /// The values come from <c>shobjidl_core.h</c>, and COM receives them as a plain bit field. Only the flags this
    /// type sets are declared.
    /// <para>
    /// Neither the title nor the starting folder is a flag: the title is set through <c>IFileDialog.SetTitle</c> and
    /// the starting folder through <c>SetFolder</c>.
    /// </para>
    /// </remarks>
    [Flags]
    private enum FileOpenOptions : uint
    {
        /// <summary>Select folders rather than files.</summary>
        PickFolders = 0x00000020,

        /// <summary>Only filesystem items are shown - no libraries or virtual folders.</summary>
        ForceFileSystem = 0x00000040,

        /// <summary>The user may choose more than one file. Requires reading the result through IFileOpenDialog.</summary>
        AllowMultiSelect = 0x00000200,

        /// <summary>A typed path must resolve to something that exists.</summary>
        PathMustExist = 0x00000800
    }

    /// <summary>Callback for <see cref="EnumThreadWindows"/>.</summary>
    private delegate bool EnumThreadWindowsCallback(IntPtr window, IntPtr parameter);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string path,
        IntPtr bindContext,
        ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem? shellItem);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumThreadWindows(
        uint threadId,
        EnumThreadWindowsCallback callback,
        IntPtr parameter);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetForegroundWindow();

    /// <summary>The common item dialog.</summary>
    /// <remarks>
    /// The methods are declared in exact vtable order, because a COM interface is addressed by slot: the single
    /// method of <c>IModalWindow</c> comes first, then those of <c>IFileDialog</c> itself. A method declared out of
    /// order would send every later call to the wrong slot, so the methods this type never calls are still declared
    /// in their true positions.
    /// </remarks>
    [ComImport]
    [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        /// <summary>Shows the dialog, and reports how it ended.</summary>
        /// <remarks>
        /// The returned code is the answer to whether the user chose anything. A success code means a result is
        /// available through <see cref="GetResult"/>, and <c>HRESULT_FROM_WIN32(ERROR_CANCELLED)</c> means the user
        /// dismissed the dialog. The result is only available after a successful show, so a dismissed dialog is read
        /// from this code and <see cref="GetResult"/> is never called for one.
        /// </remarks>
        /// <param name="owner">The owner window, or zero for none.</param>
        /// <returns>S_OK when a result is available, a cancellation code when the user dismissed the dialog.</returns>
        [PreserveSig]
        int Show(IntPtr owner);

        /// <summary>Sets the dialog's file-type filters.</summary>
        /// <param name="count">How many filters.</param>
        /// <param name="filters">The filters.</param>
        void SetFileTypes(uint count, IntPtr filters);

        /// <summary>Selects one of the dialog's file-type filters.</summary>
        /// <param name="index">The filter's index.</param>
        void SetFileTypeIndex(uint index);

        /// <summary>Reads the selected file-type filter's index.</summary>
        /// <param name="index">The index.</param>
        void GetFileTypeIndex(out uint index);

        /// <summary>Registers a dialog-events sink.</summary>
        /// <param name="events">The sink.</param>
        /// <param name="cookie">The registration's cookie.</param>
        void Advise(IntPtr events, out uint cookie);

        /// <summary>Removes a dialog-events sink.</summary>
        /// <param name="cookie">The registration's cookie.</param>
        void Unadvise(uint cookie);

        /// <summary>Sets the dialog's option flags.</summary>
        /// <param name="options">The flags to set.</param>
        void SetOptions(uint options);

        /// <summary>Reads the dialog's option flags.</summary>
        /// <param name="options">The flags.</param>
        void GetOptions(out uint options);

        /// <summary>Sets the folder the dialog opens at when no folder is given.</summary>
        /// <param name="folder">The folder.</param>
        void SetDefaultFolder(IShellItem folder);

        /// <summary>Sets the folder the dialog opens at.</summary>
        /// <param name="folder">The folder.</param>
        void SetFolder(IShellItem folder);

        /// <summary>Reads the folder the dialog opens at.</summary>
        /// <param name="folder">The folder, or null when none was set.</param>
        void GetFolder(out IShellItem? folder);

        /// <summary>Reads the item the dialog is showing as selected.</summary>
        /// <param name="item">The item, or null.</param>
        void GetCurrentSelection(out IShellItem? item);

        /// <summary>Sets the dialog's filename.</summary>
        /// <param name="name">The filename.</param>
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);

        /// <summary>Reads the dialog's filename.</summary>
        /// <param name="name">The filename, allocated by the shell.</param>
        void GetFileName(out IntPtr name);

        /// <summary>Sets the dialog's title.</summary>
        /// <param name="title">The title.</param>
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);

        /// <summary>Sets the dialog's confirm button text.</summary>
        /// <param name="text">The text.</param>
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);

        /// <summary>Sets the dialog's filename label.</summary>
        /// <param name="text">The text.</param>
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);

        /// <summary>Reads the item the user chose.</summary>
        /// <returns>The chosen item, or null when nothing was chosen.</returns>
        IShellItem? GetResult();

        /// <summary>Adds a place to the dialog's allowed set.</summary>
        /// <param name="item">The place to allow.</param>
        /// <param name="place">How the place is offered.</param>
        void AddPlace(IShellItem item, uint place);

        /// <summary>Sets the dialog's default file extension.</summary>
        /// <param name="extension">The extension.</param>
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);

        /// <summary>Closes the dialog with the given result.</summary>
        /// <param name="result">The result to report.</param>
        void Close(int result);

        /// <summary>Sets the dialog's client GUID.</summary>
        /// <param name="clientGuid">The GUID.</param>
        void SetClientGuid(ref Guid clientGuid);

        /// <summary>Clears the dialog's remembered state.</summary>
        void ClearClientData();

        /// <summary>Sets the dialog's filter.</summary>
        /// <param name="filter">The filter.</param>
        void SetFilter(IntPtr filter);
    }

    /// <summary>The open dialog's own interface: the file dialog plus multi-select result access.</summary>
    /// <remarks>
    /// <c>GetResults</c> lives on <c>IFileOpenDialog</c>, not on <c>IFileDialog</c>, and is the only way to read a
    /// multi-selected result; <c>GetResult</c> returns just the focused item. Version 0 of the interface is the one
    /// the coclass implements.
    /// </remarks>
    [ComImport]
    [Guid("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog : IFileDialog
    {
        /// <summary>Reads every item the user chose.</summary>
        /// <param name="items">The chosen items.</param>
        void GetResults(out IShellItemArray items);

        /// <summary>Reads the items the user has selected at this moment.</summary>
        /// <param name="items">The selected items.</param>
        void GetSelectedItems(out IShellItemArray items);
    }

    /// <summary>An ordered array of shell items, as returned for a multi-select dialog.</summary>
    [ComImport]
    [Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        /// <summary>Binds to a handler of every item in the array.</summary>
        void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid riid, IntPtr ppv);

        /// <summary>Gets a property store for every item in the array.</summary>
        void GetPropertyStore(IntPtr flags, ref Guid riid, IntPtr ppv);

        /// <summary>Gets a property description list for every item in the array.</summary>
        void GetPropertyDescriptionList(IntPtr keyType, ref Guid riid, IntPtr ppv);

        /// <summary>Gets the attributes that every item in the array has.</summary>
        void GetAttributes(uint attribFlags, uint sfgaoMask, out uint psfgaoAttribs);

        /// <summary>The number of items in the array.</summary>
        /// <param name="count">The number of items.</param>
        void GetCount(out uint count);

        /// <summary>Reads one item by index.</summary>
        /// <param name="index">The zero-based index.</param>
        /// <param name="item">The item.</param>
        void GetItemAt(uint index, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
    }

    /// <summary>A shell item: one file or folder the shell knows about.</summary>
    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        /// <summary>Binds to a handler of this item.</summary>
        /// <param name="bindContext">The bind context, or zero.</param>
        /// <param name="handlerId">The handler's identifier.</param>
        /// <param name="interfaceId">The interface to bind to.</param>
        /// <param name="handler">The bound object.</param>
        void BindToHandler(
            IntPtr bindContext,
            ref Guid handlerId,
            ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out object handler);

        /// <summary>Reads this item's parent.</summary>
        /// <returns>The parent item.</returns>
        IShellItem GetParent();

        /// <summary>Reads a display name in the requested form.</summary>
        /// <param name="form">The form to read.</param>
        /// <param name="name">The name, allocated by the shell.</param>
        void GetDisplayName(uint form, out IntPtr name);

        /// <summary>Reads which of the requested attributes this item has.</summary>
        /// <remarks>
        /// The mask names the attributes being asked about, and the out value carries the answer. The return code
        /// carries a second answer: S_OK means every attribute in the mask matched, and S_FALSE means only some did.
        /// </remarks>
        /// <param name="mask">The attributes to ask about.</param>
        /// <param name="attributes">The attributes the item has.</param>
        void GetAttributes(uint mask, out uint attributes);

        /// <summary>Compares this item with another.</summary>
        /// <remarks>
        /// The return code says whether the two items match, and the out value carries the ordering the hint asked
        /// for. These are two different answers, which is why the ordering is not the return value.
        /// </remarks>
        /// <param name="other">The item to compare against.</param>
        /// <param name="hint">What to compare.</param>
        /// <param name="order">The ordering, when the hint asks for one.</param>
        void Compare(IShellItem other, uint hint, out int order);
    }

    /// <summary>The dialog's coclass.</summary>
    [ComImport]
    [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialog;
}
