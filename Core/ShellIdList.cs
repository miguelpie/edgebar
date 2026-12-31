using System.Buffers.Binary;

namespace Edgebar.Core;

/// <summary>Reads Explorer's "Shell IDList Array" drag data, the only kind it gives for places with no file path, such as This PC.</summary>
public static class ShellIdList
{
    public const string Format = "Shell IDList Array";

    /// <returns>One full ID list per dragged item. Empty if the data is damaged.</returns>
    public static List<byte[]> Read(ReadOnlySpan<byte> data)
    {
        // A count, then offsets to the parent folder's list and to each item's list, relative to it.
        var items = new List<byte[]>();
        if (data.Length < 8) return items;
        var count = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (count > (data.Length - 8) / 4) return items;
        if (Parts(data, 0) is not { } parent) return items;
        for (var i = 1; i <= count; i++)
        {
            if (Parts(data, i) is not { } child) return [];
            items.Add([.. parent, .. child, 0, 0]);
        }
        return items;
    }

    /// <summary>The list at an offset, without its two closing zeros.</summary>
    private static byte[]? Parts(ReadOnlySpan<byte> data, int index)
    {
        var start = BinaryPrimitives.ReadUInt32LittleEndian(data[(4 + index * 4)..]);
        if (start > data.Length) return null;
        var rest = data[(int)start..];
        var length = 0;
        while (true)
        {
            if (rest.Length - length < 2) return null;
            var size = BinaryPrimitives.ReadUInt16LittleEndian(rest[length..]);
            if (size == 0) return rest[..length].ToArray();
            if (size < 2 || size > rest.Length - length) return null;
            length += size;
        }
    }
}
