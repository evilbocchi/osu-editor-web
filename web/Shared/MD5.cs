// osu! identifies beatmaps by MD5, which .NET doesn't come with when running in browsers. Takes precedence by having the same name.

using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace System.Security.Cryptography
{
    internal static class MD5
    {
        private static readonly int[] shifts = [7, 12, 17, 22, 5, 9, 14, 20, 4, 11, 16, 23, 6, 10, 15, 21];
        private static readonly uint[] constants = createConstants();

        private static uint[] createConstants()
        {
            uint[] result = new uint[64];
            for (int i = 0; i < result.Length; i++)
                result[i] = (uint)(long)Math.Floor(Math.Abs(Math.Sin(i + 1)) * (1L << 32));
            return result;
        }

        public static byte[] HashData(byte[] source) => HashData(new MemoryStream(source));

        public static byte[] HashData(Stream source)
        {
            Span<uint> state = [0x67452301, 0xefcdab89, 0x98badcfe, 0x10325476];
            byte[] buffer = new byte[1 << 16];
            long length = 0;

            while (true)
            {
                int read = source.ReadAtLeast(buffer, buffer.Length, false);
                length += read;

                if (read == buffer.Length)
                {
                    process(state, buffer);
                    continue;
                }

                // The end is marked by a single bit, followed by as many zeros as it takes for the length to end up at the end of a block.
                int padded = (read + 8) / 64 * 64 + 64;
                Span<byte> last = padded <= buffer.Length ? buffer.AsSpan(0, padded) : new byte[padded];
                buffer.AsSpan(0, read).CopyTo(last);
                last[read..].Clear();
                last[read] = 0x80;
                BinaryPrimitives.WriteInt64LittleEndian(last[^8..], length * 8);
                process(state, last);
                break;
            }

            byte[] result = new byte[16];
            for (int i = 0; i < 4; i++)
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(i * 4), state[i]);
            return result;
        }

        private static void process(Span<uint> state, ReadOnlySpan<byte> data)
        {
            Span<uint> words = stackalloc uint[16];

            for (; data.Length > 0; data = data[64..])
            {
                for (int i = 0; i < 16; i++)
                    words[i] = BinaryPrimitives.ReadUInt32LittleEndian(data[(i * 4)..]);

                uint a = state[0], b = state[1], c = state[2], d = state[3];

                for (int i = 0; i < 64; i++)
                {
                    uint mixed;
                    int word;

                    switch (i / 16)
                    {
                        case 0:
                            mixed = (b & c) | (~b & d);
                            word = i;
                            break;

                        case 1:
                            mixed = (d & b) | (~d & c);
                            word = (5 * i + 1) % 16;
                            break;

                        case 2:
                            mixed = b ^ c ^ d;
                            word = (3 * i + 5) % 16;
                            break;

                        default:
                            mixed = c ^ (b | ~d);
                            word = 7 * i % 16;
                            break;
                    }

                    uint rotated = BitOperations.RotateLeft(a + mixed + constants[i] + words[word], shifts[i / 16 * 4 + i % 4]);
                    (a, b, c, d) = (d, b + rotated, b, c);
                }

                state[0] += a;
                state[1] += b;
                state[2] += c;
                state[3] += d;
            }
        }
    }
}
