// Identifica el mando por su código de producto USB/Bluetooth (PID de Microsoft, VID 045E).
// El mismo mando usa un PID distinto según se conecte por Bluetooth o por el adaptador,
// así que el PID dice a la vez el modelo y la conexión.

enum PadLink { None, Bluetooth, Adapter }

static class PadModel
{
    public const int MicrosoftVendorId = 0x045E;

    public static (string Name, PadLink Link) Identify(int pid) => pid switch
    {
        // Adaptador inalámbrico (protocolo GIP)
        0x02D1 or 0x02DD => ("Xbox One", PadLink.Adapter),
        0x02EA => ("Xbox One S", PadLink.Adapter),
        0x02E3 => ("Xbox Elite", PadLink.Adapter),
        0x0B00 => ("Xbox Elite Series 2", PadLink.Adapter),
        0x0B0A => ("Xbox Adaptive", PadLink.Adapter),
        0x0B12 => ("Xbox Series X|S", PadLink.Adapter),

        // Bluetooth
        0x02E0 or 0x02FD or 0x0B20 => ("Xbox One S", PadLink.Bluetooth),
        0x0B05 or 0x0B22 => ("Xbox Elite Series 2", PadLink.Bluetooth),
        0x0B0C or 0x0B21 => ("Xbox Adaptive", PadLink.Bluetooth),
        0x0B13 => ("Xbox Series X|S", PadLink.Bluetooth),

        // Modelo sin identificar: se lee la batería, pero no se ofrece nada propio del adaptador
        _ => ("Xbox", PadLink.None),
    };
}
