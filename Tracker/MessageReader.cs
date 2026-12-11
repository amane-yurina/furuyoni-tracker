using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Furuyoni;

// Read only the named fields needed by the dashboard. Replay action streams can be large.
internal sealed class MessageReader(byte[] bytes)
{
    int offset;
    public bool AtEnd => offset == bytes.Length;
    ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > bytes.Length - offset) throw new InvalidDataException(L.T("truncated"));
        var span = bytes.AsSpan(offset, count);
        offset += count;
        return span;
    }
    byte Tag() => Take(1)[0];
    int Size(int width) => width switch
    {
        1 => Tag(), 2 => BinaryPrimitives.ReadUInt16BigEndian(Take(2)),
        _ => checked((int)BinaryPrimitives.ReadUInt32BigEndian(Take(4)))
    };
    static InvalidDataException TypeError() => new(L.T("badType"));
    int StringSize(byte c) => c switch
    {
        >= 0xa0 and <= 0xbf => c & 31, 0xd9 => Size(1), 0xda => Size(2), 0xdb => Size(4), _ => throw TypeError()
    };
    public string String() => Encoding.UTF8.GetString(Take(StringSize(Tag())));
    public bool Nil()
    {
        if (offset == bytes.Length || bytes[offset] != 0xc0) return false;
        offset++;
        return true;
    }
    public bool Bool() => Tag() switch { 0xc3 => true, 0xc2 => false, _ => throw TypeError() };
    public long Integer() => Tag() switch
    {
        < 128 and var c => c, >= 224 and var c => (sbyte)c,
        0xcc => Tag(), 0xcd => Size(2), 0xce => BinaryPrimitives.ReadUInt32BigEndian(Take(4)),
        0xcf => checked((long)BinaryPrimitives.ReadUInt64BigEndian(Take(8))),
        0xd0 => (sbyte)Tag(), 0xd1 => BinaryPrimitives.ReadInt16BigEndian(Take(2)),
        0xd2 => BinaryPrimitives.ReadInt32BigEndian(Take(4)), 0xd3 => BinaryPrimitives.ReadInt64BigEndian(Take(8)),
        _ => throw TypeError()
    };
    public int ArrayCount() => Tag() switch
    {
        >= 0x90 and <= 0x9f and var c => c & 15, 0xdc => Size(2), 0xdd => Size(4), _ => throw TypeError()
    };
    public void Map(Action<string> readField)
    {
        int count = MapCount();
        for (int i = 0; i < count; i++) readField(String());
    }
    public int MapCount() => Tag() switch { >= 0x80 and <= 0x8f and var c => c & 15, 0xde => Size(2), 0xdf => Size(4), _ => throw TypeError() };
    public void Skip()
    {
        // Containers are flattened into a count of remaining values. No recursion or allocations.
        long pending = 1;
        while (pending-- > 0)
        {
            byte c = Tag();
            switch (c)
            {
                case < 0x80: case >= 0xe0: case 0xc0: case 0xc2: case 0xc3: break;
                case <= 0x8f: pending += 2 * (c & 15); break;
                case <= 0x9f: pending += c & 15; break;
                case <= 0xbf: Take(c & 31); break;
                case 0xc4: case 0xd9: Take(Size(1)); break;
                case 0xc5: case 0xda: Take(Size(2)); break;
                case 0xc6: case 0xdb: Take(Size(4)); break;
                case 0xc7: case 0xc8: case 0xc9: int size = Size(1 << (c - 0xc7)); Take(1); Take(size); break;
                case 0xca: case 0xce: case 0xd2: Take(4); break;
                case 0xcb: case 0xcf: case 0xd3: Take(8); break;
                case 0xcc: case 0xd0: Take(1); break;
                case 0xcd: case 0xd1: Take(2); break;
                case >= 0xd4 and <= 0xd8: Take(1 + (1 << (c - 0xd4))); break;
                case 0xdc: case 0xdd: pending += Size(c == 0xdc ? 2 : 4); break;
                case 0xde: case 0xdf: pending += 2L * Size(c == 0xde ? 2 : 4); break;
                default: throw TypeError();
            }
            if (pending > bytes.Length - offset) throw new InvalidDataException(L.T("truncated"));
        }
    }
}
