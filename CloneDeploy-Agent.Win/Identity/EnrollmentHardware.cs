namespace CloneDeploy_Agent;

internal static class EnrollmentHardware
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(10);

    public static string? ReadUuid()
    {
        try
        {
            foreach (var row in Wmi.Query("SELECT UUID FROM Win32_ComputerSystemProduct", timeout: QueryTimeout))
                return row["UUID"]?.ToString();
        }
        catch (Exception ex) when (ex is TimeoutException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            // Enrollment can still match an Ethernet MAC or a pre-provisioned hostname.
        }

        return null;
    }
}