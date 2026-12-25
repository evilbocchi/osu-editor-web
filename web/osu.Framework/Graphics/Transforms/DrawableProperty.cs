using System.Reflection;
using osu.Framework.Graphics.Colour;
using osuTK;

namespace osu.Framework.Graphics.Transforms
{
    /// <summary>
    /// Sets the properties which nearly all transforms are about. Without being able to generate code, the alternative is reflection, which is
    /// really slow for something done every frame. Isn't generic and doesn't use delegates, as either can end up being interpreted.
    /// </summary>
    internal sealed class DrawableProperty
    {
        private enum Name
        {
            Alpha,
            Rotation,
            X,
            Y,
            Width,
            Height,
            Scale,
            Position,
            Size,
            Colour,
        }

        private readonly Name name;

        private DrawableProperty(Name name)
        {
            this.name = name;
        }

        /// <returns>Nothing if it's not one of those properties.</returns>
        public static DrawableProperty? Find(MethodInfo setter)
        {
            if (setter.GetBaseDefinition().DeclaringType != typeof(Drawable))
                return null;

            return setter.Name switch
            {
                "set_Alpha" => new DrawableProperty(Name.Alpha),
                "set_Rotation" => new DrawableProperty(Name.Rotation),
                "set_X" => new DrawableProperty(Name.X),
                "set_Y" => new DrawableProperty(Name.Y),
                "set_Width" => new DrawableProperty(Name.Width),
                "set_Height" => new DrawableProperty(Name.Height),
                "set_Scale" => new DrawableProperty(Name.Scale),
                "set_Position" => new DrawableProperty(Name.Position),
                "set_Size" => new DrawableProperty(Name.Size),
                "set_Colour" => new DrawableProperty(Name.Colour),
                _ => null,
            };
        }

        public void Set(Drawable drawable, float value)
        {
            switch (name)
            {
                case Name.Alpha:
                    drawable.Alpha = value;
                    break;

                case Name.Rotation:
                    drawable.Rotation = value;
                    break;

                case Name.X:
                    drawable.X = value;
                    break;

                case Name.Y:
                    drawable.Y = value;
                    break;

                case Name.Width:
                    drawable.Width = value;
                    break;

                case Name.Height:
                    drawable.Height = value;
                    break;
            }
        }

        public void Set(Drawable drawable, Vector2 value)
        {
            switch (name)
            {
                case Name.Scale:
                    drawable.Scale = value;
                    break;

                case Name.Position:
                    drawable.Position = value;
                    break;

                case Name.Size:
                    drawable.Size = value;
                    break;
            }
        }

        public void Set(Drawable drawable, ColourInfo value) => drawable.Colour = value;
    }
}
