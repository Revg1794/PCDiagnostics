using PCDiagnostics.Server.Data;

namespace PCDiagnostics.Server;

/// <summary>Display names for NetworkDeviceType — the enum identifiers can't be all-caps
/// (Nas/Ups follow .NET naming), but the UI should say NAS/UPS.</summary>
public static class DeviceTypeDisplay
{
    public static string Name(NetworkDeviceType type) => type switch
    {
        NetworkDeviceType.Switch => "Switch / Router",
        NetworkDeviceType.Printer => "Printer",
        NetworkDeviceType.Nas => "NAS",
        NetworkDeviceType.Camera => "Camera",
        NetworkDeviceType.Ups => "UPS",
        _ => "Other"
    };
}
