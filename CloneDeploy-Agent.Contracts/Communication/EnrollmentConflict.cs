namespace CloneDeploy_Agent.Contracts;

/// <summary>Public enrollment conflict details safe to repeat in endpoint logs.</summary>
public static class EnrollmentConflict
{
    public const string ResetAlreadyApproved = "Another reset is already approved for this device.";
    public const string ExistingDeviceRequired = "An existing device record is required before enrollment can be approved.";
    public const string ResetTargetUnavailable = "The approved reset target is unavailable.";
    public const string ResetInProgress = "Continue using the reset request until recovery completes.";
    public const string InstallationKeyMismatch = "This installation ID is already bound to a different public key. Administrator recovery is required.";
    public const string RecoveryRequired = "This installation requires administrator recovery.";
    public const string ResetKeyMismatch = "This reset is bound to a different public key.";
    public const string MultipleResetMatches = "Multiple devices match this reset. Administrator recovery is required.";
    public const string ResetHardwareConflict = "The reset name and hardware identify different devices.";
    public const string MultipleHardwareMatches = "Hardware identifiers match multiple devices. Correct the duplicate hardware records before enrollment.";
    public const string HardwareUuidMismatch = "The device record belongs to a different hardware UUID.";
    public const string ReservationUnavailable = "The reserved enrollment device is unavailable.";
    public const string ReservationHardwareConflict = "Hardware no longer matches the reserved enrollment device.";
    public const string UnmanagedDevice = "The unmanaged device requires matching hardware identifiers before enrollment.";
    public const string HostnameConflict = "The agent hostname belongs to another device. Correct the conflicting record before enrollment.";
    public const string MultipleEnrollmentMatches = "Multiple devices match this request. Administrator recovery is required.";
    public const string DeviceUnavailable = "This device is already provisioned, archived or reserved for another request. Administrator recovery is required.";

    public static bool IsKnown(string? detail) => detail is
        ResetAlreadyApproved or
        ExistingDeviceRequired or
        ResetTargetUnavailable or
        ResetInProgress or
        InstallationKeyMismatch or
        RecoveryRequired or
        ResetKeyMismatch or
        MultipleResetMatches or
        ResetHardwareConflict or
        MultipleHardwareMatches or
        HardwareUuidMismatch or
        ReservationUnavailable or
        ReservationHardwareConflict or
        UnmanagedDevice or
        HostnameConflict or
        MultipleEnrollmentMatches or
        DeviceUnavailable;
}
