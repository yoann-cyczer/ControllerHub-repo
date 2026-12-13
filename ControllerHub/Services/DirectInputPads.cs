using System.Diagnostics;
using ControllerHub.Models;
using SharpDX.DirectInput;

namespace ControllerHub.Services;

/// <summary>
/// Lecture de la DualSense par DirectInput (l'API qu'utilise joy.cpl).
/// Les boutons sont lus par index : Croix = 1, Carré = 0, Rond = 2, Triangle = 3, L1 = 4, R1 = 5,
/// L2 = 6, R2 = 7, Share = 8, Options = 9, L3 = 10, R3 = 11, PS = 12 (mappage relevé dans joy.cpl).
/// Test : mappage des axes et de la croix à vérifier sur matériel.
/// </summary>
public static class DirectInputPads
{
    private const ushort VidSony = 0x054C;
    private const ushort PidDualSense = 0x0CE6;
    private const ushort PidDualSenseEdge = 0x0DF2;

    private static DirectInput? _di;
    private static readonly Dictionary<Guid, Joystick> Open = new();

    /// <summary>Liste les DualSense vues par DirectInput.</summary>
    public static List<ControllerEntry> Scan()
    {
        var list = new List<ControllerEntry>();
        try
        {
            _di ??= new DirectInput();
            foreach (var dev in _di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly))
            {
                // Les 16 bits de poids faible du GUID produit contiennent le VID, les suivants le PID.
                uint d1 = BitConverter.ToUInt32(dev.ProductGuid.ToByteArray(), 0);
                ushort vid = (ushort)(d1 & 0xFFFF);
                ushort pid = (ushort)(d1 >> 16);
                if (vid != VidSony || (pid != PidDualSense && pid != PidDualSenseEdge))
                {
                    continue;
                }

                list.Add(new ControllerEntry
                {
                    Id = "dinput-" + dev.InstanceGuid,
                    Name = pid == PidDualSenseEdge ? "PlayStation 5 — DualSense Edge (DirectInput)" : "PlayStation 5 — DualSense (DirectInput)",
                    Family = pid == PidDualSenseEdge ? ControllerFamily.Ps5Edge : ControllerFamily.Ps5,
                    Connection = "DirectInput",
                    Vid = vid,
                    Pid = pid,
                    DInputGuid = dev.InstanceGuid,
                });
            }
        }
        catch
        {
            // DirectInput indisponible : aucune entrée ajoutée.
        }
        return list;
    }

    /// <summary>Lit l'état courant de la manette. Renvoie null et une raison si la lecture échoue.</summary>
    public static PadState? Read(Guid id, out string? reason)
    {
        reason = null;
        try
        {
            if (!Open.TryGetValue(id, out var joy))
            {
                _di ??= new DirectInput();
                joy = new Joystick(_di, id);
                // Mode non exclusif : la manette reste utilisable par le reste de Windows.
                joy.SetCooperativeLevel(Process.GetCurrentProcess().MainWindowHandle,
                    CooperativeLevel.Background | CooperativeLevel.NonExclusive);
                joy.Acquire();
                Open[id] = joy;
            }

            joy.Poll();
            return FromState(joy.GetCurrentState());
        }
        catch (Exception ex)
        {
            Forget(id);
            reason = "Lecture DirectInput : " + ex.Message;
            return null;
        }
    }

    private static void Forget(Guid id)
    {
        if (Open.Remove(id, out var joy))
        {
            joy.Dispose();
        }
    }

    private static PadState FromState(JoystickState st)
    {
        var b = st.Buttons;
        bool Btn(int i) => b is not null && i < b.Length && b[i];

        var pad = new PadState
        {
            X = Btn(0),
            A = Btn(1),
            B = Btn(2),
            Y = Btn(3),
            LeftShoulder = Btn(4),
            RightShoulder = Btn(5),
            Back = Btn(8),
            Start = Btn(9),
            LeftThumb = Btn(10),
            RightThumb = Btn(11),
            Guide = Btn(12),
            LeftX = Norm(st.X),
            LeftY = -Norm(st.Y),
            RightX = Norm(st.Z),
            RightY = -Norm(st.RotationZ),
            LeftTrigger = Trigger(st.RotationX),
            RightTrigger = Trigger(st.RotationY),
        };

        // Croix : position en centièmes de degré, -1 au repos ; 0 = haut, sens horaire.
        int pov = st.PointOfViewControllers is { Length: > 0 } p ? p[0] : -1;
        if (pov >= 0)
        {
            int sector = ((pov + 2250) / 4500) % 8; // 0 haut, 1 haut-droite, 2 droite, ... 7 haut-gauche
            pad.DpadUp = sector is 0 or 1 or 7;
            pad.DpadRight = sector is 1 or 2 or 3;
            pad.DpadDown = sector is 3 or 4 or 5;
            pad.DpadLeft = sector is 5 or 6 or 7;
        }

        return pad;
    }

    /// <summary>Gâchette analogique : axe de rotation X (L2) et Y (R2), de 0 à 1.</summary>
    private static double Trigger(int v) => Math.Clamp(v / 65535.0, 0.0, 1.0);

    /// <summary>Convertit une valeur DirectInput (0 à 65535, centre 32767) en -1 à 1.</summary>
    private static double Norm(int v) => Math.Clamp((v - 32767) / 32767.0, -1.0, 1.0);
}
