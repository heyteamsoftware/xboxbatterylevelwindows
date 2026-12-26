// Luz del botón Xbox de los mandos conectados por el adaptador inalámbrico oficial.
//
// Windows no ofrece una API pública para esto: se envían las órdenes del protocolo
// propio de los mandos de Xbox One/Series (GIP) por el dispositivo \\.\XboxGIP.
// Formato del mensaje contrastado con xbledctl (MIT): https://github.com/Leclowndu93150/xbledctl
// Por aquí no se puede apagar el mando: Windows rechaza la orden de energía (0x05).
// No hacen falta permisos de administrador y el mando vuelve a su brillo normal al reiniciarse.

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

static class GipPads
{
    const string DevicePath = @"\\.\XboxGIP";
    const uint IoctlReenumerate = 0x40001CD0; // pide que se vuelvan a anunciar los mandos conectados
    const int HeaderSize = 20;                // id (8), orden (1), opciones (1), secuencia (1), 0 (1), longitud (4), 0 (4)
    const byte CmdAnnounce = 0x02, CmdLed = 0x0A;
    const byte OptInternal = 0x20; // orden de sistema del protocolo; sin esto se ignora

    static readonly object Gate = new();
    static byte _sequence; // de 1 a 255: el mando descarta los mensajes con 0

    /// Pone la luz de cada mando según su PID (null = no tocarla). Devuelve a cuántos se ha enviado.
    public static int SetLed(Func<int, LedState?> stateFor) => SendAll(pid =>
        stateFor(pid) is { } led ? (CmdLed, new byte[] { 0, (byte)led.Mode, (byte)Math.Clamp(led.Level, 0, LedState.Max) }) : null);

    static int SendAll(Func<int, (byte Command, byte[] Data)?> messageFor)
    {
        lock (Gate)
        {
            using var h = Open();
            if (h.IsInvalid) return 0;
            int sent = 0;
            foreach (var (id, pid) in FindDevices(h))
                if (messageFor(pid) is { } m && Send(h, id, m.Command, m.Data)) sent++;
            return sent;
        }
    }

    /// Mandos conectados: identificador GIP y PID. Se ignoran otros accesorios, como los auriculares.
    static Dictionary<ulong, int> FindDevices(SafeFileHandle h)
    {
        var ids = new Dictionary<ulong, int>();
        const int size = 4096;
        IntPtr buf = Marshal.AllocHGlobal(size);
        IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        try
        {
            ClearOverlapped(ov);
            if (!Finish(h, ov, DeviceIoControl(h, IoctlReenumerate, IntPtr.Zero, 0, IntPtr.Zero, 0, out uint n, ov), ref n, 1000))
                return ids;

            // Los anuncios llegan seguidos; se para al primer silencio (o a los 2 s si el mando se está usando)
            long end = Environment.TickCount64 + 2000;
            while (Environment.TickCount64 < end)
            {
                ClearOverlapped(ov);
                if (!Finish(h, ov, ReadFile(h, buf, size, out n, ov), ref n, 400)) break;
                // Datos del anuncio: dirección (8), fabricante (2), producto (2)...
                if (n < HeaderSize + 12 || Marshal.ReadByte(buf, 8) != CmdAnnounce) continue;
                int vid = (ushort)Marshal.ReadInt16(buf, HeaderSize + 8), pid = (ushort)Marshal.ReadInt16(buf, HeaderSize + 10);
                if (vid == PadModel.MicrosoftVendorId && PadModel.Identify(pid).Link == PadLink.Adapter)
                    ids[(ulong)Marshal.ReadInt64(buf)] = pid;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ov);
            Marshal.FreeHGlobal(buf);
        }
        return ids;
    }

    static bool Send(SafeFileHandle h, ulong id, byte command, byte[] data)
    {
        _sequence = (byte)(_sequence % 255 + 1);

        var msg = new byte[HeaderSize + data.Length];
        BitConverter.GetBytes(id).CopyTo(msg, 0);
        msg[8] = command;
        msg[9] = OptInternal;
        msg[10] = _sequence;
        msg[12] = (byte)data.Length;
        data.CopyTo(msg, HeaderSize);

        IntPtr buf = Marshal.AllocHGlobal(msg.Length);
        IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        try
        {
            Marshal.Copy(msg, 0, buf, msg.Length);
            ClearOverlapped(ov);
            return Finish(h, ov, WriteFile(h, buf, (uint)msg.Length, out uint n, ov), ref n, 2000) && n == msg.Length;
        }
        finally
        {
            Marshal.FreeHGlobal(ov);
            Marshal.FreeHGlobal(buf);
        }
    }

    /// Espera una operación asíncrona. Si no acaba a tiempo la cancela y espera a que Windows suelte la memoria.
    static bool Finish(SafeFileHandle h, IntPtr ov, bool done, ref uint n, uint ms)
    {
        if (done) return true;
        if (Marshal.GetLastWin32Error() != ErrorIoPending) return false;
        if (GetOverlappedResultEx(h, ov, out n, ms, false)) return true;
        CancelIoEx(h, ov);
        GetOverlappedResultEx(h, ov, out _, Infinite, false);
        return false;
    }

    static void ClearOverlapped(IntPtr ov) => Marshal.StructureToPtr(new NativeOverlapped(), ov, false);

    static SafeFileHandle Open() =>
        CreateFileW(DevicePath, 0xC0000000 /* leer y escribir */, 3 /* compartido */, IntPtr.Zero, 3 /* existente */, FileFlagOverlapped, IntPtr.Zero);

    const uint FileFlagOverlapped = 0x40000000, Infinite = 0xFFFFFFFF;
    const int ErrorIoPending = 997;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr input, uint inputLen, IntPtr output, uint outputLen, out uint returned, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle h, IntPtr buf, uint len, out uint read, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle h, IntPtr buf, uint len, out uint written, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetOverlappedResultEx(SafeFileHandle h, IntPtr ov, out uint n, uint ms, bool alertable);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
}
