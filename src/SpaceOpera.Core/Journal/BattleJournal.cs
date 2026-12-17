namespace SpaceOpera.Core.Journal;

using System.Security.Cryptography;

/// <summary>
/// Journal en mémoire. Son empreinte SHA-256 sert au critère de déterminisme :
/// même graine, mêmes définitions, même runtime, même empreinte (n° 293).
/// </summary>
public sealed class BattleJournal
{
    private readonly List<BattleEvent> _events = [];
    private long _next;

    public IReadOnlyList<BattleEvent> Events => _events;

    public EventId Add(int impulse, string phase, string type, int source, int target, EventId? cause, params double[] values)
    {
        var id = new EventId(_next++);
        _events.Add(new BattleEvent(id, impulse, phase, type, source, target, cause, values));
        return id;
    }

    /// <summary>Empreinte canonique : sérialisation binaire fixe, réels par leurs bits IEEE 754.</summary>
    public string Fingerprint()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buffer = stackalloc byte[8];
        foreach (var e in _events)
        {
            Write(hash, buffer, e.Id.Value);
            Write(hash, buffer, e.Impulse);
            WriteString(hash, e.Phase);
            WriteString(hash, e.Type);
            Write(hash, buffer, e.Source);
            Write(hash, buffer, e.Target);
            Write(hash, buffer, e.Cause?.Value ?? -1);
            Write(hash, buffer, e.Values.Count);
            foreach (var v in e.Values) Write(hash, buffer, BitConverter.DoubleToInt64Bits(v));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void Write(IncrementalHash hash, Span<byte> buffer, long value)
    {
        System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        hash.AppendData(buffer);
    }

    private static void WriteString(IncrementalHash hash, string s)
    {
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(s));
        hash.AppendData([0]);
    }
}
