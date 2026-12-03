using System.Runtime.InteropServices;

namespace ControllerHub.Services;

/// <summary>Accès minimal à XInput : savoir quels emplacements (0 à 3) sont occupés.</summary>
public static class XInputNative
{
    private const uint ErrorSuccess = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct XGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XState
    {
        public uint PacketNumber;
        public XGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint NativeGetState(uint index, out XState state);

    public static bool IsConnected(int index)
    {
        try
        {
            return NativeGetState((uint)index, out _) == ErrorSuccess;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Emplacements XInput occupés, dans l'ordre croissant.</summary>
    public static List<int> ConnectedSlots()
    {
        var slots = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            if (IsConnected(i))
            {
                slots.Add(i);
            }
        }
        return slots;
    }
}
