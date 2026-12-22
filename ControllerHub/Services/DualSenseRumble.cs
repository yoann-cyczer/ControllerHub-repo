using HidSharp;

namespace ControllerHub.Services;

/// <summary>
/// Vibration de la DualSense par son rapport de sortie USB 0x02 (63 octets).
/// Octets : 0 = identifiant du rapport, 1 = valid_flag0 (bit 0 : vibration compatible),
/// 2 = valid_flag1, 3 = moteur droit, 4 = moteur gauche. Source : hid-playstation.c (noyau Linux).
/// Test : seule la liaison USB est gérée ; le Bluetooth demande un rapport 0x31 avec CRC32.
/// </summary>
public static class DualSenseRumble
{
    private const int OutputReportLength = 63;

    /// <summary>Renvoie null si la vibration a été envoyée, sinon la raison de l'échec.</summary>
    public static async Task<string?> VibrateAsync(ushort vid, ushort pid, int milliseconds = 600)
    {
        var all = DeviceList.Local.GetHidDevices(vid, pid).ToList();
        if (all.Count == 0)
        {
            return $"Aucun périphérique HID {vid:X4}:{pid:X4} vu par le système";
        }

        var device = all.FirstOrDefault(d => d.GetMaxOutputReportLength() >= OutputReportLength);
        if (device is null)
        {
            return $"Aucune interface de sortie 63 octets ({all.Count} interface(s) vue(s))";
        }

        try
        {
            using var stream = device.Open();
            await Send(stream, 255, 255);
            await Task.Delay(milliseconds);
            await Send(stream, 0, 0);
            return null;
        }
        catch (Exception ex)
        {
            return "Ouverture ou écriture impossible : " + ex.Message;
        }
    }

    private static Task Send(HidStream stream, byte right, byte left)
    {
        var report = new byte[OutputReportLength];
        report[0] = 0x02;
        report[1] = 0x01;      // valid_flag0 : vibration compatible
        report[3] = right;     // moteur droit (haute fréquence)
        report[4] = left;      // moteur gauche (basse fréquence)
        stream.Write(report);
        return Task.CompletedTask;
    }
}
