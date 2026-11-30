namespace Fretbuzz.Audio.Devices.PipeWire;

/// <summary>
/// A parsed SPA_PARAM_Latency object (struct spa_latency_info). Latency in frames is
/// quantum × Quantum + Rate + Ns × rate / 1e9.
/// </summary>
internal readonly record struct LatencyParam(uint Direction, float MinQuantum, int MinRate, long MinNs)
{
    private const uint PodTypeId = 3, PodTypeInt = 4, PodTypeLong = 5, PodTypeFloat = 6, PodTypeObject = 15;
    private const uint ObjectParamLatency = 262155;
    private const uint KeyDirection = 1, KeyMinQuantum = 2, KeyMinRate = 4, KeyMinNs = 6;

    public double Frames(int quantum, int sampleRate) => MinQuantum * quantum + MinRate + MinNs * (double)sampleRate / 1e9;

    /// <summary>Parses a pod; returns null if it is not a latency object.</summary>
    public static unsafe LatencyParam? Parse(byte* pod)
    {
        if (pod == null) return null;
        var size = *(uint*)pod;
        if (*(uint*)(pod + 4) != PodTypeObject || size < 8) return null;
        if (*(uint*)(pod + 8) != ObjectParamLatency) return null;

        uint direction = 0; float minQuantum = 0; int minRate = 0; long minNs = 0;
        var p = pod + 16;                // pod header (8) + object body type/id (8)
        var end = pod + 8 + size;
        while (p + 16 <= end)
        {
            var key = *(uint*)p;
            var valueSize = *(uint*)(p + 8);
            var valueType = *(uint*)(p + 12);
            var value = p + 16;
            if (value + valueSize > end) break;
            switch (key)
            {
                case KeyDirection when valueType == PodTypeId: direction = *(uint*)value; break;
                case KeyMinQuantum when valueType == PodTypeFloat: minQuantum = *(float*)value; break;
                case KeyMinRate when valueType == PodTypeInt: minRate = *(int*)value; break;
                case KeyMinNs when valueType == PodTypeLong: minNs = *(long*)value; break;
            }
            p = value + ((valueSize + 7) & ~7u);
        }
        return new LatencyParam(direction, minQuantum, minRate, minNs);
    }
}
