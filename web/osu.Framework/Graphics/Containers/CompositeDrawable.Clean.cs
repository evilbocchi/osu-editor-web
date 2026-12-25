using System.Collections.Generic;

namespace osu.Framework.Graphics.Containers
{
    public partial class CompositeDrawable
    {
        /// <summary>Whether the last <see cref="UpdateSubTreeMasking"/> doesn't have to be repeated until there's an invalidation.</summary>
        private bool areChildrenMaskingClean;

        /// <summary>Whether the last <see cref="GenerateDrawNodeSubtree"/> doesn't have to be repeated until there's an invalidation.</summary>
        private bool areChildrenDrawClean;

        // The draw nodes of something flattened are part of a list which belongs to one of the parents. They can remain in there if that list has
        // been created anew exactly once since then and they'd end up at the same position, as nothing after that was overwritten yet.
        private CompositeDrawable? flattenedInto;
        private ulong flattenedGeneration;
        private int flattenedStart;
        private int flattenedCount;

        /// <summary>Increased whenever the list of draw nodes is created anew.</summary>
        private ulong drawNodesGeneration;

        private List<DrawNode>? lastDrawNodes;

        private void updateChildrenMasking()
        {
            bool isClean = true;

            for (int i = 0; i < aliveInternalChildren.Count; i++)
            {
                var child = aliveInternalChildren[i];
                if (child.IsMaskingClean)
                    continue;

                // In this order, as there may be invalidations in the meantime.
                child.IsMaskingClean = true;
                child.UpdateSubTreeMasking();

                if (child is CompositeDrawable { areChildrenMaskingClean: false } || !child.SleepTraits.HasDefaultMasking || !child.SleepTraits.HasTrackedPresence || child.HasProxy)
                    child.IsMaskingClean = false;

                isClean &= child.IsMaskingClean;
            }

            areChildrenMaskingClean = isClean;
        }

        /// <summary>Collects the draw nodes of all children, including those of children which are flattened.</summary>
        /// <returns>Whether all of them are clean.</returns>
        private bool addDrawNodes(ulong frame, int treeIndex, bool forceNewDrawNode, ref int j, CompositeDrawable parentComposite, List<DrawNode> target)
        {
            bool isClean = true;
            var children = parentComposite.aliveInternalChildren;

            for (int i = 0; i < children.Count; ++i)
            {
                Drawable drawable = children[i];

                if (drawable.IsDrawClean && !forceNewDrawNode)
                {
                    if (drawable.CleanDrawNode != null)
                    {
                        if (j < target.Count)
                            target[j] = drawable.CleanDrawNode;
                        else
                            target.Add(drawable.CleanDrawNode);
                        j++;
                        continue;
                    }

                    if (drawable is not CompositeDrawable { flattenedInto: not null } flattened)
                        continue;

                    if (flattened.flattenedInto == this && flattened.flattenedGeneration == drawNodesGeneration - 1 && flattened.flattenedStart == j)
                    {
                        flattened.flattenedGeneration = drawNodesGeneration;
                        j += flattened.flattenedCount;
                        continue;
                    }
                }

                if (!drawable.IsLoaded)
                {
                    isClean = false;
                    continue;
                }

                // In this order, as there may be invalidations in the meantime.
                drawable.IsDrawClean = true;
                if (!addDrawNode(frame, treeIndex, forceNewDrawNode, ref j, drawable, target))
                    drawable.IsDrawClean = false;

                isClean &= drawable.IsDrawClean;
            }

            return isClean;
        }

        private bool addDrawNode(ulong frame, int treeIndex, bool forceNewDrawNode, ref int j, Drawable drawable, List<DrawNode> target)
        {
            var composite = drawable as CompositeDrawable;
            bool isClean = drawable.SleepTraits.HasTrackedPresence && drawable.SleepTraits.HasDefaultDrawNodes;

            drawable.CleanDrawNode = null;
            if (composite != null)
                composite.flattenedInto = null;

            if (!drawable.IsProxy)
            {
                if (!drawable.IsPresent || drawable.IsMaskedAway)
                    return isClean;

                if (composite?.CanBeFlattened == true)
                {
                    int start = j;
                    isClean &= addDrawNodes(frame, treeIndex, forceNewDrawNode, ref j, composite, target);

                    composite.flattenedInto = this;
                    composite.flattenedGeneration = drawNodesGeneration;
                    composite.flattenedStart = start;
                    composite.flattenedCount = j - start;
                    return isClean;
                }
            }
            else
            {
                isClean = false;
                if (drawable.IsUnusedProxy(treeIndex, frame))
                    return false;
            }

            DrawNode next = drawable.GenerateDrawNodeSubtree(frame, treeIndex, forceNewDrawNode);

            if (next == null)
                return isClean;

            if (composite is { areChildrenDrawClean: false })
                isClean = false;

            if (drawable.HasProxy)
            {
                // The proxy only draws what was validated in the same frame.
                drawable.ValidateProxyDrawNode(treeIndex, frame);
                return false;
            }

            if (j < target.Count)
                target[j] = next;
            else
                target.Add(next);
            j++;

            drawable.CleanDrawNode = next;
            return isClean;
        }
    }
}
