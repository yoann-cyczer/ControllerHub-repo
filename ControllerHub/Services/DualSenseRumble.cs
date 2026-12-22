using HidSharp;

namespace ControllerHub.Services;

/// <summary>
/// Vibration de la DualSense par le rapport de sortie USB 0x02.
/// Octets : 0 = identifiant du rapport (0x02), 1 = valid_flag0 (bit 0 : vibration compatible),
/// 2 = valid_flag1, 3 = moteur droit, 4 = moteur gauche. Source : hid-playstation.c (noyau Linux).
/// Test : écrit sur chaque interface de sortie trouvée, avec la taille annoncée par l'interface.
/// </summary>
public static class DualSenseRumble
{
    private const int MinOutputLength = 48;

    /// <summary>Renvoie null si au moins une écriture a réussi, sinon le détail de l'échec.</summary>
    public static async Task<string?> VibrateAsync(ushort vid, ushort pid, int milliseconds = 600)
    {
        var all = DeviceList.Local.GetHidDevices(vid, pid).ToList();
        if (all.Count == 0)
        {
            return $"Aucun périphérique HID {vid:X4}:{pid:X4} vu par le système";
        }

        var candidates = all.Where(d => d.GetMaxOutputReportLength() >= MinOutputLength).ToList();
        if (candidates.Count == 0)
        {
            return $"Aucune interface de sortie ({all.Count} interface(s) vue(s), sans sortie)";
        }

        var streams = new List<(HidStream Stream, int Length)>();
        var errors = new List<string>();
        foreach (var d in candidates)
        {
            try
            {
                streams.Add((d.Open(), d.GetMaxOutputReportLength()));
            }
            catch (Exception ex)
            {
                errors.Add($"ouverture {d.GetMaxOutputReportLength()} o : {ex.Message}");
            }
        }

        if (streams.Count == 0)
        {
            return "Ouverture impossible : " + string.Join(" ; ", errors);
        }

        try
        {
            WriteAll(streams, 255, 255, errors);
            await Task.Delay(milliseconds);
            WriteAll(streams, 0, 0, errors);
        }
        finally
        {
            foreach (var (s, _) in streams)
            {
                s.Dispose();
            }
        }

        string sizes = string.Join(", ", streams.Select(s => s.Length + " o"));
        string detail = $"Écrit sur {streams.Count} interface(s) ({sizes})";
        return errors.Count == 0 ? detail : detail + " ; erreurs : " + string.Join(" ; ", errors);
    }

    private static void WriteAll(List<(HidStream Stream, int Length)> streams, byte right, byte left, List<string> errors)
    {
        foreach (var (stream, length) in streams)
        {
            var report = new byte[length];
            report[0] = 0x02;
            report[1] = 0x01;   // valid_flag0 : vibration compatible
            report[3] = right;  // moteur droit
            report[4] = left;   // moteur gauche
            try
            {
                stream.Write(report);
            }
            catch (Exception ex)
            {
                errors.Add($"écriture {length} o : {ex.Message}");
            }
        }
    }
}
