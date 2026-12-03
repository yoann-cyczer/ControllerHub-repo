using ControllerHub.Models;

namespace ControllerHub.Services;

/// <summary>
/// Un emplacement joueur (P1 à P4) : une manette physique et la manette Xbox 360 virtuelle associée.
/// L'attribution reste en mémoire pendant une déconnexion (câble défectueux, Bluetooth coupé).
/// </summary>
public sealed class PlayerSlot : IDisposable
{
    public PlayerSlot(int number)
    {
        Number = number;
    }

    public int Number { get; }

    /// <summary>Manette actuellement branchée, ou null si elle est déconnectée.</summary>
    public ControllerEntry? Entry { get; private set; }

    /// <summary>Modèle attribué (VID:PID), conservé pendant une déconnexion.</summary>
    public ushort? Vid { get; private set; }
    public ushort? Pid { get; private set; }
    public ControllerFamily Family { get; private set; }

    /// <summary>Identifiant de la manette lors de la dernière attribution.</summary>
    public string? LastId { get; private set; }

    /// <summary>Lecture HID directe propre à ce joueur (DualSense, DS4, Switch Pro).</summary>
    public DualSenseSession Session { get; } = new();

    /// <summary>Manette Xbox 360 virtuelle de ce joueur.</summary>
    public VirtualXbox360 Pad { get; } = new();

    /// <summary>Dernier état lu, utilisé par le testeur.</summary>
    public PadState? Latest { get; set; }

    /// <summary>Message d'état de la lecture (attente, erreur, déconnexion).</summary>
    public string? Reason { get; set; }

    /// <summary>Vrai dès qu'une manette est attribuée, même si elle est momentanément absente.</summary>
    public bool IsOccupied => Vid is not null;

    public bool IsConnected => Entry is not null;

    public void Assign(ControllerEntry entry)
    {
        Entry = entry;
        Vid = entry.Vid;
        Pid = entry.Pid;
        Family = entry.Family;
        LastId = entry.Id;
        Reason = null;
    }

    /// <summary>La manette a disparu : on garde l'attribution et on attend sa reconnexion.</summary>
    public void Disconnect()
    {
        Entry = null;
        Session.Close();
        Latest = null;
        Reason = "Manette déconnectée : reconnexion en attente";
    }

    public string Label
    {
        get
        {
            if (!IsOccupied)
            {
                return $"P{Number} — libre";
            }

            var name = ControllerDb.FamilyName(Family);
            if (!IsConnected)
            {
                return $"P{Number} — {name} (déconnectée)";
            }

            return $"P{Number} — {name}" + (Pad.IsConnected ? " (Xbox 360 active)" : string.Empty);
        }
    }

    /// <summary>Libère l'emplacement : ferme la lecture et supprime la manette virtuelle.</summary>
    public void Clear()
    {
        Session.Close();
        Pad.Disconnect();
        Entry = null;
        Vid = null;
        Pid = null;
        Latest = null;
        Reason = null;
    }

    public void Dispose()
    {
        Pad.Dispose();
        Session.Dispose();
    }
}
