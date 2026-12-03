using System.Text;
using ControllerHub.Models;
using HidSharp;

namespace ControllerHub.Services;

/// <summary>
/// Diagnostic et lecture HID directe : identifie chaque manette physique par son chemin HID,
/// pour distinguer deux manettes du même modèle (deux DualSense, par exemple).
/// </summary>
public static class HidDiagnostics
{
    private const int VendorSony = 0x054C;
    private const int VendorNintendo = 0x057E;

    public static string Describe(int rawGameControllerCount)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Diagnostic — manettes RawGameController vues : {rawGameControllerCount}");
        sb.AppendLine($"XInput : emplacements occupés [{string.Join(", ", XInputNative.ConnectedSlots())}]");
        sb.AppendLine($"Gamepad (Windows) vues : {Windows.Gaming.Input.Gamepad.Gamepads.Count}");
        sb.AppendLine("Périphériques HID Sony / Nintendo vus par le système :");

        int count = 0;
        try
        {
            foreach (var dev in DeviceList.Local.GetHidDevices())
            {
                if (dev.VendorID != VendorSony && dev.VendorID != VendorNintendo)
                {
                    continue;
                }

                count++;
                sb.AppendLine($"  {dev.VendorID:X4}:{dev.ProductID:X4}  {SafeName(dev)}  rapport max {SafeLength(dev)} o");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine($"  Erreur d'énumération HID : {ex.Message}");
        }

        if (count == 0)
        {
            sb.AppendLine("  (aucun — Windows ne voit pas la manette, ou un logiciel la masque)");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Clé d'une manette physique. Toutes les interfaces HID d'une même manette partagent cette clé,
    /// et deux manettes identiques ont des clés différentes.
    /// </summary>
    public static string KeyOf(HidDevice dev)
    {
        var parts = dev.DevicePath.Split('#');
        if (parts.Length < 3)
        {
            return dev.DevicePath;
        }

        var instance = parts[2];
        int last = instance.LastIndexOf('&');
        return last > 0 ? instance[..last] : instance;
    }

    public static string IdFor(string key) => "hid-" + key;

    public static string KeyFromId(string id) => id.StartsWith("hid-", StringComparison.Ordinal) ? id[4..] : id;

    /// <summary>Retrouve l'interface HID de la manette (celle qui a le plus grand rapport).</summary>
    public static HidDevice? FindDevice(ushort vid, ushort pid, string key) =>
        DeviceList.Local.GetHidDevices(vid, pid)
            .Where(d => KeyOf(d) == key)
            .OrderByDescending(d => d.GetMaxInputReportLength())
            .FirstOrDefault();

    /// <summary>
    /// Une entrée par manette physique PlayStation ou Switch, lue directement en HID.
    /// Ces manettes ne passent pas par RawGameController, qui ne distingue pas les modèles identiques.
    /// </summary>
    public static List<ControllerEntry> FallbackEntries()
    {
        var result = new List<ControllerEntry>();

        try
        {
            var groups = DeviceList.Local.GetHidDevices()
                .Where(d => d.VendorID == VendorSony || d.VendorID == VendorNintendo)
                .GroupBy(d => (Vid: (ushort)d.VendorID, Pid: (ushort)d.ProductID, Key: KeyOf(d)));

            foreach (var group in groups)
            {
                var family = ControllerDb.Identify(group.Key.Vid, group.Key.Pid, out var label);
                if (!DualSenseSession.Supports(family))
                {
                    continue;
                }

                result.Add(new ControllerEntry
                {
                    Id = IdFor(group.Key.Key),
                    Name = label,
                    Family = family,
                    Connection = "HID direct (USB ou Bluetooth)",
                    Vid = group.Key.Vid,
                    Pid = group.Key.Pid,
                });
            }
        }
        catch
        {
            // Pas de repli si l'énumération HID échoue.
        }

        return result;
    }

    private static string SafeName(HidDevice dev)
    {
        try
        {
            return dev.GetProductName();
        }
        catch
        {
            return "(nom indisponible)";
        }
    }

    private static int SafeLength(HidDevice dev)
    {
        try
        {
            return dev.GetMaxInputReportLength();
        }
        catch
        {
            return -1;
        }
    }
}
