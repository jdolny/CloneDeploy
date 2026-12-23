using System.Globalization;
using System.Runtime.InteropServices;

namespace CloneDeploy_Agent;

// Local WMI via wbemcli.h. Keep COM objects scoped to one synchronous enumeration.
internal static class Wmi
{
    internal const int InvalidNamespace = unchecked((int)0x8004100E);
    private const int ReturnImmediately = 0x10, ForwardOnly = 0x20, TimedOut = 0x40004;
    private static readonly Guid LocatorId = new("4590F811-1D3A-11D0-891F-00AA004B2E24");

    internal static IEnumerable<Row> Query(string wql, string scope = @"root\cimv2", TimeSpan? timeout = null)
    {
        int milliseconds = checked((int)(timeout ?? TimeSpan.FromSeconds(30)).TotalMilliseconds);
        var locator = (ILocator)Activator.CreateInstance(Type.GetTypeFromCLSID(LocatorId, true)!)!;
        IServices? services = null;
        IResults? results = null;
        try
        {
            locator.ConnectServer(scope, null, null, null, 0, null, 0, out services);
            // Local WinNT authentication, call-level security, impersonate the service identity.
            CoSetProxyBlanket(services, 10, 0, 0, 3, 3, 0, 0);
            services.ExecQuery("WQL", wql, ReturnImmediately | ForwardOnly, 0, out results);
            while (true)
            {
                int status = results.Next(milliseconds, 1, out var instance, out var count);
                if (status < 0) Marshal.ThrowExceptionForHR(status);
                if (status == TimedOut) throw new TimeoutException($"WMI query timed out in {scope}.");
                if (count == 0) yield break;
                try { yield return new Row(services, instance); }
                finally { Marshal.ReleaseComObject(instance); }
            }
        }
        finally
        {
            if (results != null) Marshal.ReleaseComObject(results);
            if (services != null) Marshal.ReleaseComObject(services);
            Marshal.ReleaseComObject(locator);
        }
    }

    // DMTF timestamps use a signed UTC offset in minutes.
    internal static DateTime BootTimeUtc(string value)
    {
        if (value.Length != 25 || value[21] is not ('+' or '-'))
            throw new FormatException("Invalid WMI boot timestamp.");
        var time = DateTime.ParseExact(value[..21], "yyyyMMddHHmmss.ffffff", CultureInfo.InvariantCulture);
        int minutes = int.Parse(value.AsSpan(21), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return new DateTimeOffset(time, TimeSpan.FromMinutes(minutes)).UtcDateTime;
    }

    internal sealed class Row(IServices services, IInstance instance)
    {
        internal object? this[string property]
        {
            get
            {
                instance.Get(property, 0, out var value, out var type, 0);
                if (value is DBNull) return null;
                // WMI represents CIM_UINT32 and CIM_CHAR16 using signed VARIANTs.
                return (type, value) switch
                {
                    (19, int number) => unchecked((uint)number),
                    (103, short character) => unchecked((char)character),
                    _ => value
                };
            }
        }

        internal T Invoke<T>(string method, Func<Row, T> read)
        {
            var path = this["__RELPATH"] as string ?? throw new InvalidOperationException("Missing WMI object path.");
            services.ExecMethod(path, method, 0, 0, 0, out var output, 0);
            try { return read(new Row(services, output)); }
            finally { Marshal.ReleaseComObject(output); }
        }
    }

    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void CoSetProxyBlanket(IServices proxy,
        uint authentication, uint authorization, nint principal, uint level, uint impersonation, nint credentials, uint capabilities);

    [ComImport, Guid("DC12A687-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ILocator
    {
        void ConnectServer([MarshalAs(UnmanagedType.BStr)] string scope, [MarshalAs(UnmanagedType.BStr)] string? user,
            [MarshalAs(UnmanagedType.BStr)] string? password, [MarshalAs(UnmanagedType.BStr)] string? locale,
            int flags, [MarshalAs(UnmanagedType.BStr)] string? authority, nint context, out IServices services);
    }

    // Unused methods preserve the native IWbemServices vtable order.
    [ComImport, Guid("9556DC99-828C-11CF-A37E-00AA003240C7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IServices
    {
        void OpenNamespace();
        void CancelAsyncCall();
        void QueryObjectSink();
        void GetObject();
        void GetObjectAsync();
        void PutClass();
        void PutClassAsync();
        void DeleteClass();
        void DeleteClassAsync();
        void CreateClassEnum();
        void CreateClassEnumAsync();
        void PutInstance();
        void PutInstanceAsync();
        void DeleteInstance();
        void DeleteInstanceAsync();
        void CreateInstanceEnum();
        void CreateInstanceEnumAsync();
        void ExecQuery([MarshalAs(UnmanagedType.BStr)] string language, [MarshalAs(UnmanagedType.BStr)] string query,
            int flags, nint context, out IResults results);
        void ExecQueryAsync();
        void ExecNotificationQuery();
        void ExecNotificationQueryAsync();
        void ExecMethod([MarshalAs(UnmanagedType.BStr)] string path, [MarshalAs(UnmanagedType.BStr)] string method,
            int flags, nint context, nint input, out IInstance output, nint callResult);
    }

    [ComImport, Guid("027947E1-D731-11CE-A357-000000000001"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IResults
    {
        void Reset();
        [PreserveSig] int Next(int timeout, uint requested, out IInstance instance, out uint returned);
    }

    [ComImport, Guid("DC12A681-737F-11CF-884D-00AA004B2E24"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IInstance
    {
        void GetQualifierSet();
        void Get([MarshalAs(UnmanagedType.LPWStr)] string property, int flags,
            [MarshalAs(UnmanagedType.Struct)] out object? value, out int type, nint flavor);
    }
}
