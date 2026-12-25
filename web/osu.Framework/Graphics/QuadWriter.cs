using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.OpenGL.Batches;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering.Vertices;
using osuTK;
using osuTK.Graphics;

namespace osu.Framework.Graphics.OpenGL.Buffers
{
    /// <summary>
    /// Writes the four <see cref="TexturedVertex2D"/> of a quad at once.
    /// </summary>
    internal static unsafe class QuadWriter
    {
        private const int floats = 15;

        static QuadWriter()
        {
            System.Diagnostics.Trace.Assert(GLVertexUtils<TexturedVertex2D>.STRIDE == floats * sizeof(float), "The layout of vertices has changed.");
        }

        public static void Write(GLVertexBatch batch, in Quad quad, in ColourInfo colour, in RectangleF coordinates, in RectangleF textureRect, Vector2 blendRange, float depth)
        {
            float left = coordinates.X, top = coordinates.Y, right = left + coordinates.Width, bottom = top + coordinates.Height;
            float* vertices = (float*)batch.Append(4);

            write(vertices, quad.BottomLeft, colour.BottomLeft.SRGB, left, bottom, textureRect, blendRange, depth);
            write(vertices + floats, quad.BottomRight, colour.BottomRight.SRGB, right, bottom, textureRect, blendRange, depth);
            write(vertices + 2 * floats, quad.TopRight, colour.TopRight.SRGB, right, top, textureRect, blendRange, depth);
            write(vertices + 3 * floats, quad.TopLeft, colour.TopLeft.SRGB, left, top, textureRect, blendRange, depth);
        }

        private static void write(float* vertex, Vector2 position, in Color4 colour, float x, float y, in RectangleF textureRect, Vector2 blendRange, float depth)
        {
            vertex[0] = position.X;
            vertex[1] = position.Y;
            vertex[2] = colour.R;
            vertex[3] = colour.G;
            vertex[4] = colour.B;
            vertex[5] = colour.A;
            vertex[6] = x;
            vertex[7] = y;
            vertex[8] = textureRect.X;
            vertex[9] = textureRect.Y;
            vertex[10] = textureRect.X + textureRect.Width;
            vertex[11] = textureRect.Y + textureRect.Height;
            vertex[12] = blendRange.X;
            vertex[13] = blendRange.Y;
            vertex[14] = depth;
        }
    }
}
