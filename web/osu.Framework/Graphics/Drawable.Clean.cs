namespace osu.Framework.Graphics
{
    public abstract partial class Drawable
    {
        // After updating, upstream goes through everything twice more: for finding out what is outside of the visible area, and for collecting
        // what to draw. Both only have a different outcome if there was an invalidation, so whole subtrees without any are left out.
        //
        // If something is clean then so are its alive children, or they don't matter until it is invalidated itself (as it's hidden).

        /// <summary>Whether nothing in here could be masked differently than when it was checked last.</summary>
        internal bool IsMaskingClean;

        /// <summary>Whether nothing in here would be drawn differently than in the last frame.</summary>
        internal bool IsDrawClean;

        /// <summary>What to draw for as long as <see cref="IsDrawClean"/>, unless this is flattened.</summary>
        internal DrawNode? CleanDrawNode;

        /// <summary>
        /// Whether this is a proxy for something which wasn't drawn in the last frame either. Pools keep lots of those around. Leaving them out
        /// means that they are drawn from their second frame on, as the original may come after the proxy.
        /// </summary>
        internal bool IsUnusedProxy(int treeIndex, ulong frame) => proxy == null && this is ProxyDrawable self && self.drawNodeValidationIds[treeIndex] + 1 < frame;

        /// <summary>Has to be called whenever something may be drawn differently from now on.</summary>
        /// <param name="masking">Whether this could also have an influence on what is masked.</param>
        internal void MarkDirty(bool masking)
        {
            var drawable = this;

            while (drawable != null && (drawable.IsDrawClean || (masking && drawable.IsMaskingClean)))
            {
                drawable.IsDrawClean = false;
                if (masking)
                    drawable.IsMaskingClean = false;

                drawable = drawable.parent;
            }
        }
    }
}
