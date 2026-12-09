using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Harbor.Windows.Interop;

internal static unsafe partial class NativeMethods
{
    // ---------------------------------------------------------------- DPAPI-NG (ncrypt.dll)

    internal const uint NCRYPT_SILENT_FLAG = 0x00000040;

    [LibraryImport("ncrypt.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int NCryptCreateProtectionDescriptor(string pwszDescriptorString, uint dwFlags, out nint phDescriptor);

    [LibraryImport("ncrypt.dll")]
    internal static partial int NCryptCloseProtectionDescriptor(nint hDescriptor);

    [LibraryImport("ncrypt.dll")]
    internal static partial int NCryptProtectSecret(nint hDescriptor, uint dwFlags, byte* pbData, uint cbData,
        nint pMemPara, nint hWnd, out nint ppbProtectedBlob, out uint pcbProtectedBlob);

    [LibraryImport("ncrypt.dll")]
    internal static partial int NCryptUnprotectSecret(nint phDescriptor, uint dwFlags, byte* pbProtectedBlob, uint cbProtectedBlob,
        nint pMemPara, nint hWnd, out nint ppbData, out uint pcbData);

    [LibraryImport("kernel32.dll")]
    internal static partial nint LocalFree(nint hMem);

    // ---------------------------------------------------------------- Credential Manager (advapi32.dll)

    internal const uint CRED_TYPE_GENERIC = 1;
    internal const uint CRED_TYPE_DOMAIN_PASSWORD = 2;
    internal const uint CRED_PERSIST_SESSION = 1;
    internal const uint CRED_PERSIST_LOCAL_MACHINE = 2;
    internal const int ERROR_NOT_FOUND = 1168;

    [StructLayout(LayoutKind.Sequential)]
    internal struct CREDENTIALW
    {
        public uint Flags;
        public uint Type;
        public char* TargetName;
        public char* Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public byte* CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public char* TargetAlias;
        public char* UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CredWrite(CREDENTIALW* credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool CredDelete(string target, uint type, uint flags);

    // ---------------------------------------------------------------- secur32.dll

    internal const int NameDisplay = 3;
    internal const int NameUserPrincipal = 8;

    [LibraryImport("secur32.dll", EntryPoint = "GetUserNameExW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetUserNameEx(int nameFormat, char* lpNameBuffer, ref uint nSize);

    internal static string? GetUserNameEx(int format)
    {
        uint size = 512;
        var buffer = stackalloc char[(int)size];
        return GetUserNameEx(format, buffer, ref size) && size > 0 ? new string(buffer, 0, (int)size) : null;
    }

    // ---------------------------------------------------------------- Console (kernel32.dll), SPEC FR-82, ADR-0058

    internal const uint GENERIC_READ = 0x80000000;
    internal const uint GENERIC_WRITE = 0x40000000;
    internal const uint FILE_SHARE_READ = 1;
    internal const uint FILE_SHARE_WRITE = 2;
    internal const uint OPEN_EXISTING = 3;

    internal const uint ENABLE_PROCESSED_INPUT = 0x0001;
    internal const uint ENABLE_LINE_INPUT = 0x0002;
    internal const uint ENABLE_ECHO_INPUT = 0x0004;
    internal const uint ENABLE_EXTENDED_FLAGS = 0x0080;
    internal const uint ENABLE_VIRTUAL_TERMINAL_INPUT = 0x0200;
    internal const uint ENABLE_PROCESSED_OUTPUT = 0x0001;
    internal const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;
    internal const uint DISABLE_NEWLINE_AUTO_RETURN = 0x0008;

    internal const ushort KEY_EVENT = 0x0001;
    internal const uint WAIT_OBJECT_0 = 0;

    [StructLayout(LayoutKind.Sequential)]
    internal struct SMALL_RECT
    {
        public short Left;
        public short Top;
        public short Right;
        public short Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CONSOLE_SCREEN_BUFFER_INFO
    {
        public short SizeX;
        public short SizeY;
        public short CursorX;
        public short CursorY;
        public ushort Attributes;
        public SMALL_RECT Window;
        public short MaxWindowX;
        public short MaxWindowY;
    }

    /// <summary>INPUT_RECORD reduced to what is read: the key event of a key press (20 bytes).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 20)]
    internal struct INPUT_RECORD
    {
        [FieldOffset(0)] public ushort EventType;
        [FieldOffset(4)] public int KeyDown;
        [FieldOffset(14)] public char UnicodeChar;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AllocConsole();

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial SafeFileHandle CreateFile(string fileName, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetConsoleMode(SafeFileHandle handle, out uint mode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetConsoleMode(SafeFileHandle handle, uint mode);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetConsoleOutputCP(uint codePage);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetConsoleCP(uint codePage);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetConsoleScreenBufferInfo(SafeFileHandle handle, out CONSOLE_SCREEN_BUFFER_INFO info);

    [LibraryImport("kernel32.dll", EntryPoint = "SetConsoleTitleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetConsoleTitle(string title);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    internal static partial uint WaitForSingleObject(SafeFileHandle handle, uint milliseconds);

    [LibraryImport("kernel32.dll", EntryPoint = "PeekConsoleInputW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool PeekConsoleInput(SafeFileHandle handle, INPUT_RECORD* buffer, uint length, out uint read);

    [LibraryImport("kernel32.dll", EntryPoint = "ReadConsoleInputW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ReadConsoleInput(SafeFileHandle handle, INPUT_RECORD* buffer, uint length, out uint read);

    [LibraryImport("kernel32.dll", EntryPoint = "ReadConsoleW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ReadConsole(SafeFileHandle handle, char* buffer, uint toRead, out uint read, nint inputControl);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FlushConsoleInputBuffer(SafeFileHandle handle);
}
