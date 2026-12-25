using System.Buffers.Binary;
using System.IO;

namespace KirDesktop.Networking;

public static class FrameProtocol
{
    public const int MaxFrameBytes = 16 * 1024 * 1024;
    public const int HeaderBytes = 4;

    public static uint ParseFrameLength(ReadOnlySpan<byte> header)
    {
        if (header.Length < HeaderBytes)
            throw new ArgumentException("Header must be at least 4 bytes.", nameof(header));

        return BinaryPrimitives.ReadUInt32BigEndian(header);
    }

    public static bool IsValidFrameLength(uint length) => length is >= 4 and <= MaxFrameBytes;

    public static bool IsValidJpeg(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 4 &&
        bytes[0] == 0xFF && bytes[1] == 0xD8 &&
        bytes[^2] == 0xFF && bytes[^1] == 0xD9;

    public static byte[] BuildPacket(ReadOnlySpan<byte> jpegPayload)
    {
        byte[] packet = new byte[HeaderBytes + jpegPayload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(0, HeaderBytes), (uint)jpegPayload.Length);
        jpegPayload.CopyTo(packet.AsSpan(HeaderBytes));
        return packet;
    }

    public static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken token)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), token);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }
}
