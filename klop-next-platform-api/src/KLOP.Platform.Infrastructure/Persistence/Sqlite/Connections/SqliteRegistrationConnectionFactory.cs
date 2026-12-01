using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;

namespace KLOP.Platform.Infrastructure;

public sealed class SqliteRegistrationConnectionFactory
{
    private const int RegistrationSchemaVersion = 121;
    private const string RuntimeRecipe = "sqlite-registration-v1.0";
    private static readonly string[] SidecarSuffixes = ["-wal", "-shm", "-journal"];
    private readonly SqliteConnectionFactory readOnlyFactory;
    private readonly string connectionString;

    public SqliteRegistrationConnectionFactory(
        SqliteConnectionFactory readOnlyFactory,
        RuntimeDatabaseProvider provider,
        bool isDevelopment)
    {
        if (provider != RuntimeDatabaseProvider.SQLite || !isDevelopment)
            throw new InvalidOperationException("Writable SQLite registration is only available in Development.");

        this.readOnlyFactory = readOnlyFactory;
        ValidatePath(readOnlyFactory.RuntimePath, readOnlyFactory.StudioSourcePath);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = readOnlyFactory.RuntimePath,
            Mode = SqliteOpenMode.ReadWrite,
            Cache = SqliteCacheMode.Private,
            ForeignKeys = true,
            DefaultTimeout = 5,
            Pooling = false
        }.ToString();
    }

    public SqliteConnection Open()
    {
        ValidatePath(readOnlyFactory.RuntimePath, readOnlyFactory.StudioSourcePath);
        ValidateProvisioning();
        ValidatePath(readOnlyFactory.RuntimePath, readOnlyFactory.StudioSourcePath);

        SqliteConnection? connection = null;
        try
        {
            connection = new SqliteConnection(connectionString);
            connection.Open();
            ValidatePath(readOnlyFactory.RuntimePath, readOnlyFactory.StudioSourcePath);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT
                    (SELECT user_version FROM pragma_user_version),
                    (SELECT Value FROM runtime__Metadata WHERE Key = 'runtime_recipe'),
                    (SELECT Value FROM runtime__Metadata WHERE Key = 'runtime_source_sha256'),
                    (SELECT COUNT(*) FROM pragma_foreign_keys WHERE foreign_keys = 1)
                """;
            using var result = command.ExecuteReader();
            if (!result.Read() || result.GetInt32(0) != RegistrationSchemaVersion ||
                result.GetString(1) != RuntimeRecipe ||
                result.GetString(2) != "c86aefcd447f569f6f4dd519f32aa2fae8f12cbba45d0d446a3fc726ab4140b2" ||
                result.GetInt32(3) != 1)
                throw new InvalidOperationException();
            return connection;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or
                                           UnauthorizedAccessException or InvalidOperationException or
                                           DllNotFoundException or EntryPointNotFoundException)
        {
            connection?.Dispose();
            throw new InvalidOperationException("The SQLite registration runtime is unavailable or invalid.");
        }
    }

    private void ValidateProvisioning()
    {
        using var connection = readOnlyFactory.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT
                (SELECT user_version FROM pragma_user_version),
                (SELECT Value FROM runtime__Metadata WHERE Key = 'runtime_recipe'),
                (SELECT Value FROM runtime__Metadata WHERE Key = 'runtime_source_sha256')
            """;
        using var result = command.ExecuteReader();
        if (!result.Read() || result.GetInt32(0) != RegistrationSchemaVersion ||
            result.GetString(1) != RuntimeRecipe ||
            result.GetString(2) != "c86aefcd447f569f6f4dd519f32aa2fae8f12cbba45d0d446a3fc726ab4140b2")
            throw new InvalidOperationException("The SQLite registration runtime is unavailable or invalid.");
    }

    private static void ValidatePath(string runtimePath, string studioSourcePath)
    {
        try
        {
            var runtime = Path.GetFullPath(runtimePath);
            var source = Path.GetFullPath(studioSourcePath);
            if (!string.Equals(Path.GetFileName(runtime), "KlopPlatform.db", StringComparison.Ordinal) ||
                !string.Equals(new DirectoryInfo(Path.GetDirectoryName(runtime)!).Name, "runtime",
                    StringComparison.Ordinal))
                throw new InvalidOperationException();

            ValidateNoReparsePoints(runtime);
            ValidateNoReparsePoints(source);
            var runtimeIdentity = GetIdentity(runtime);
            var sourceIdentity = GetIdentity(source);
            if (runtimeIdentity.LinkCount != 1 || sourceIdentity.LinkCount != 1 ||
                runtimeIdentity.Device == sourceIdentity.Device && runtimeIdentity.Inode == sourceIdentity.Inode)
                throw new InvalidOperationException();

            foreach (var suffix in SidecarSuffixes)
            {
                var sidecar = runtime + suffix;
                if (File.Exists(sidecar) || Directory.Exists(sidecar))
                {
                    ValidateNoReparsePoints(sidecar);
                    if (GetIdentity(sidecar).LinkCount != 1)
                        throw new InvalidOperationException();
                    throw new InvalidOperationException();
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or
                                           UnauthorizedAccessException or NotSupportedException or
                                           DllNotFoundException or EntryPointNotFoundException)
        {
            throw new InvalidOperationException("The SQLite registration runtime is unavailable or invalid.");
        }
    }

    private static void ValidateNoReparsePoints(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var file = new FileInfo(fullPath);
        if (!file.Exists || file.LinkTarget is not null ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException();

        for (var directory = new DirectoryInfo(Path.GetDirectoryName(fullPath)!);
             directory is not null;
             directory = directory.Parent)
        {
            if (!directory.Exists || directory.LinkTarget is not null ||
                (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException();
        }
    }

    private static FileIdentity GetIdentity(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (!GetFileInformationByHandle(handle, out var information))
                throw new IOException();
            return new FileIdentity(information.VolumeSerialNumber,
                ((ulong)information.FileIndexHigh << 32) | information.FileIndexLow,
                information.NumberOfLinks);
        }

        if (OperatingSystem.IsLinux())
        {
            if (Statx(-100, path, 0, 0x7ff, out var information) != 0)
                throw new IOException();
            return new FileIdentity(((ulong)information.DeviceMajor << 32) | information.DeviceMinor,
                information.Inode, information.LinkCount);
        }

        throw new PlatformNotSupportedException();
    }

    private readonly record struct FileIdentity(ulong Device, ulong Inode, ulong LinkCount);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(
        Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        out ByHandleFileInformation information);

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    private static extern int Statx(int directoryFileDescriptor, string path, int flags, uint mask,
        out LinuxStatx information);

    [StructLayout(LayoutKind.Sequential)]
    private struct LinuxStatx
    {
        public uint Mask;
        public uint BlockSize;
        public ulong Attributes;
        public uint LinkCount;
        public uint UserId;
        public uint GroupId;
        public ushort Mode;
        public ushort Spare0;
        public ulong Inode;
        public ulong Size;
        public ulong Blocks;
        public ulong AttributesMask;
        public LinuxStatxTimestamp AccessTime;
        public LinuxStatxTimestamp BirthTime;
        public LinuxStatxTimestamp ChangeTime;
        public LinuxStatxTimestamp ModificationTime;
        public uint RDeviceMajor;
        public uint RDeviceMinor;
        public uint DeviceMajor;
        public uint DeviceMinor;
        public ulong MountId;
        public uint DirectIoMemoryAlignment;
        public uint DirectIoOffsetAlignment;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 12)]
        public ulong[] Spare;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LinuxStatxTimestamp
    {
        public long Seconds;
        public uint Nanoseconds;
        public int Reserved;
    }
}
