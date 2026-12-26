// Calcula cuánto dura la batería a partir de cómo ha ido bajando, contando solo el tiempo
// con el mando encendido. Mide de una bajada a la siguiente: el primer tramo se descarta
// porque no se sabe cuánto llevaba el mando en ese nivel.

using System.Text.Json;

sealed class DrainTracker
{
    public sealed class Entry
    {
        public int Level { get; set; }
        public DateTime Last { get; set; }
        public int? Edge { get; set; }     // nivel en el que empezó la medida
        public double Hours { get; set; }  // tiempo encendido desde entonces
        public double Rate { get; set; }   // % por hora; 0 = aún sin medir
    }

    const int MinDrop = 5;
    const double MinHours = 0.25;
    static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(3); // más que eso: el mando o el PC estaban apagados

    readonly Dictionary<string, Entry> _entries;

    public DrainTracker(string? json = null)
    {
        try { _entries = JsonSerializer.Deserialize<Dictionary<string, Entry>>(json ?? "{}") ?? new(); }
        catch { _entries = new(); }
    }

    public string ToJson() => JsonSerializer.Serialize(_entries);

    public void Update(string id, int level, DateTime utcNow)
    {
        if (!_entries.TryGetValue(id, out var e))
        {
            _entries[id] = new Entry { Level = level, Last = utcNow };
            return;
        }

        var gap = utcNow - e.Last;
        if (e.Edge != null && gap > TimeSpan.Zero && gap <= MaxGap) e.Hours += gap.TotalHours;
        e.Last = utcNow;

        if (level > e.Level + 2) // pilas nuevas o recargado
        {
            e.Edge = null;
            e.Hours = 0;
            e.Level = level;
        }
        else if (level < e.Level)
        {
            if (e.Edge is not int edge)
            {
                e.Edge = level;
                e.Hours = 0;
            }
            else if (edge - level >= MinDrop && e.Hours >= MinHours)
            {
                double sample = (edge - level) / e.Hours;
                e.Rate = e.Rate == 0 ? sample : e.Rate * 0.6 + sample * 0.4;
                e.Edge = level;
                e.Hours = 0;
            }
            e.Level = level;
        }
    }

    /// Horas que quedan, o null si aún no hay datos suficientes.
    public double? HoursLeft(string id)
    {
        if (!_entries.TryGetValue(id, out var e) || e.Rate <= 0) return null;
        double level = e.Edge == e.Level ? e.Level - e.Rate * e.Hours : e.Level;
        return Math.Max(level, 0) / e.Rate;
    }
}
