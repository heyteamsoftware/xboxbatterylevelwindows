// Busca los mandos (Bluetooth LE y los que lista Windows, como los del adaptador),
// sigue sus conexiones y lee la batería de cada uno.

using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Gaming.Input;
using Windows.Storage.Streams;

/// Un mando conectado. Pid = 0 si no se ha podido identificar.
sealed record Pad(string Id, int Pid, PadLink Link, int? Level)
{
    public string Model => PadModel.Identify(Pid).Name;
}

/// Mandos conectados ahora y si hay alguno emparejado por Bluetooth (aunque esté apagado).
sealed record PadSnapshot(IReadOnlyList<Pad> Pads, bool AnyPaired);

sealed class PadMonitor
{
    public event Action<PadSnapshot>? Changed;
    /// Windows ha detectado un mando (también los que ya estaban al arrancar)
    public event Action? PadConnected;

    readonly SemaphoreSlim _gate = new(1, 1);
    readonly Dictionary<string, BlePad> _ble = new();

    public PadMonitor()
    {
        try
        {
            // Al suscribirse, Windows empieza a listar los mandos y avisa de los que ya estaban conectados
            RawGameController.RawGameControllerAdded += (_, _) => { CheckSoon(); PadConnected?.Invoke(); };
            RawGameController.RawGameControllerRemoved += (_, _) => CheckSoon();
        }
        catch { /* sin Windows.Gaming.Input: queda solo Bluetooth */ }
    }

    // Da un momento al mando para terminar de conectarse antes de leer
    void CheckSoon() => _ = Task.Delay(2000).ContinueWith(_ => CheckAsync());

    public async Task<PadSnapshot> CheckAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var ble = await ReadBluetoothAsync();
            var snapshot = new PadSnapshot(Merge(ble, await ReadWindowsPadsAsync()), _ble.Count > 0);
            Changed?.Invoke(snapshot);
            return snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// Un mando Bluetooth aparece por las dos vías: se queda una sola vez, con el nivel exacto de Bluetooth LE.
    public static List<Pad> Merge(IEnumerable<Pad> ble, IEnumerable<Pad> windows)
    {
        var rest = windows.ToList();
        var result = new List<Pad>();
        foreach (var b in ble)
        {
            var same = rest.FirstOrDefault(w => w.Pid == b.Pid)
                ?? rest.FirstOrDefault(w => b.Pid == 0 && w.Link == PadLink.Bluetooth)
                ?? rest.FirstOrDefault(w => w.Link == PadLink.None);
            if (same == null) { result.Add(b); continue; }
            rest.Remove(same);
            result.Add(b with { Pid = b.Pid != 0 ? b.Pid : same.Pid, Level = b.Level ?? same.Level });
        }
        result.AddRange(rest);
        return result;
    }

    // ---------- Mandos que lista Windows (adaptador inalámbrico) ----------

    static async Task<List<Pad>> ReadWindowsPadsAsync()
    {
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                var pads = RawGameController.RawGameControllers
                    .Where(c => c.HardwareVendorId == PadModel.MicrosoftVendorId && c.IsWireless)
                    .Select(c => new Pad(c.NonRoamableId, c.HardwareProductId, PadModel.Identify(c.HardwareProductId).Link, ReadLevel(c)))
                    .ToList();

                // Recién encendido, el mando puede tardar unos segundos en informar de la batería
                if (attempt == 4 || pads.All(p => p.Level != null)) return pads;
                await Task.Delay(1000);
            }
        }
        catch
        {
            return new();
        }
    }

    static int? ReadLevel(RawGameController c)
    {
        var r = c.TryGetBatteryReport();
        return r?.RemainingCapacityInMilliwattHours is int rem && r.FullChargeCapacityInMilliwattHours is int full && full > 0
            ? Math.Clamp((int)Math.Round(rem * 100.0 / full), 0, 100)
            : null;
    }

    // ---------- Bluetooth LE ----------

    async Task<List<Pad>> ReadBluetoothAsync()
    {
        try
        {
            var found = await BlePad.WithTimeout(DeviceInformation.FindAllAsync(
                BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)), 10000);
            if (found != null)
            {
                var paired = found.Where(d => d.Name.Contains("Xbox", StringComparison.OrdinalIgnoreCase)).Select(d => d.Id).ToHashSet();
                foreach (var gone in _ble.Keys.Where(id => !paired.Contains(id)).ToList())
                {
                    _ble[gone].Dispose();
                    _ble.Remove(gone);
                }
                foreach (var id in paired.Where(id => !_ble.ContainsKey(id)))
                    _ble[id] = new BlePad(id, CheckSoon, () => _ = Task.Run(CheckAsync));
            }
        }
        catch { /* sin Bluetooth en este PC */ }

        var pads = await Task.WhenAll(_ble.Values.Select(p => p.ReadAsync()));
        return pads.OfType<Pad>().ToList();
    }
}

/// Un mando emparejado por Bluetooth LE.
sealed class BlePad(string id, Action connected, Action changed) : IDisposable
{
    static readonly Guid DeviceInformationService = GattServiceUuids.DeviceInformation;
    static readonly Guid PnpId = GattCharacteristicUuids.PnpId;

    BluetoothLEDevice? _dev;
    GattDeviceService? _svc;
    GattCharacteristic? _ch;
    int? _level;
    int _pid;

    /// null si el mando está apagado.
    public async Task<Pad?> ReadAsync()
    {
        try
        {
            if (_dev == null)
            {
                _dev = await WithTimeout(BluetoothLEDevice.FromIdAsync(id), 10000);
                if (_dev == null) return null;
                _dev.ConnectionStatusChanged += OnConnectionChanged;
            }

            if (_dev.ConnectionStatus != BluetoothConnectionStatus.Connected)
            {
                DropBattery();
                return null;
            }

            if (_pid == 0) _pid = await ReadPidAsync(_dev);
            await ReadBatteryAsync(_dev);
            return new Pad(id, _pid, PadLink.Bluetooth, _level);
        }
        catch
        {
            DropBattery();
            return null;
        }
    }

    async Task ReadBatteryAsync(BluetoothLEDevice dev)
    {
        if (_ch == null)
        {
            var sr = await WithTimeout(dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached), 10000);
            if (sr == null || sr.Status != GattCommunicationStatus.Success || sr.Services.Count == 0) return;
            _svc = sr.Services[0];

            var cr = await WithTimeout(_svc.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached), 10000);
            if (cr == null || cr.Status != GattCommunicationStatus.Success || cr.Characteristics.Count == 0)
            {
                DropBattery();
                return;
            }
            _ch = cr.Characteristics[0];
            _ch.ValueChanged += OnBatteryNotify;
            try
            {
                await _ch.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.Notify);
            }
            catch { /* sin notificaciones: queda la lectura periódica */ }
        }

        var rr = await WithTimeout(_ch.ReadValueAsync(BluetoothCacheMode.Uncached), 8000);
        if (rr != null && rr.Status == GattCommunicationStatus.Success && rr.Value is { Length: > 0 })
            _level = Math.Clamp((int)Bytes(rr.Value)[0], 0, 100);
        else
            DropBattery(); // se volverá a pedir en la próxima comprobación
    }

    /// Código de producto (característica estándar PnP ID); 0 si el mando no lo da.
    static async Task<int> ReadPidAsync(BluetoothLEDevice dev)
    {
        try
        {
            var sr = await WithTimeout(dev.GetGattServicesForUuidAsync(DeviceInformationService), 5000);
            if (sr == null || sr.Services.Count == 0) return 0;
            using var svc = sr.Services[0];
            var cr = await WithTimeout(svc.GetCharacteristicsForUuidAsync(PnpId), 5000);
            if (cr == null || cr.Characteristics.Count == 0) return 0;
            var rr = await WithTimeout(cr.Characteristics[0].ReadValueAsync(), 5000);
            // origen (1), fabricante (2), producto (2), versión (2)
            return rr?.Status == GattCommunicationStatus.Success && rr.Value is { Length: >= 5 } v
                ? BitConverter.ToUInt16(Bytes(v), 3) : 0;
        }
        catch { return 0; }
    }

    void OnConnectionChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Connected) connected();
        else changed();
    }

    void OnBatteryNotify(GattCharacteristic sender, GattValueChangedEventArgs args) => changed();

    void DropBattery()
    {
        if (_ch != null) _ch.ValueChanged -= OnBatteryNotify;
        _ch = null;
        _svc?.Dispose();
        _svc = null;
        _level = null;
    }

    public void Dispose()
    {
        DropBattery();
        if (_dev != null) _dev.ConnectionStatusChanged -= OnConnectionChanged;
        _dev?.Dispose();
        _dev = null;
    }

    static byte[] Bytes(IBuffer buf)
    {
        var b = new byte[buf.Length];
        DataReader.FromBuffer(buf).ReadBytes(b);
        return b;
    }

    public static async Task<T?> WithTimeout<T>(Windows.Foundation.IAsyncOperation<T> op, int ms) where T : class
    {
        var task = op.AsTask();
        if (await Task.WhenAny(task, Task.Delay(ms)) == task) return await task;
        try { op.Cancel(); } catch { }
        return null;
    }
}
