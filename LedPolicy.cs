// Decide cómo debe estar la luz del mando según los ajustes, la hora y la batería.

enum LedMode : byte { Off = 0x00, On = 0x01, BlinkSlow = 0x04 }

readonly record struct LedState(LedMode Mode, int Level)
{
    public const int Normal = 20, Max = 47;

    public static LedState Steady(int level) => new(level == 0 ? LedMode.Off : LedMode.On, level);
}

static class LedPolicy
{
    /// Batería crítica. Con el adaptador el nivel va a saltos y por debajo de "bajo" (40 %) solo queda este tramo.
    public static bool IsCritical(int level) => level <= 15;

    /// null = no tocar la luz (el usuario nunca ha elegido nada).
    public static LedState? Desired(bool critical, int hour, int? chosen, bool blinkLow, bool night, int from, int to, int nightLevel)
    {
        bool isNight = night && InRange(hour, from, to);
        int level = isNight ? nightLevel : chosen ?? LedState.Normal;

        // Aunque la luz esté apagada, el aviso se tiene que ver
        if (blinkLow && critical) return new(LedMode.BlinkSlow, level > 0 ? level : isNight ? 6 : LedState.Normal);
        if (chosen == null && !night) return null;
        return LedState.Steady(level);
    }

    /// Hora dentro del tramo [from, to), que puede pasar de medianoche.
    public static bool InRange(int hour, int from, int to) =>
        from <= to ? hour >= from && hour < to : hour >= from || hour < to;
}
