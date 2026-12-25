using System;
using System.Collections.Generic;
using System.Reflection;

namespace osu.Framework.Graphics
{
    public abstract partial class Drawable
    {
        // Upstream visits each drawable every frame. Most don't have anything to do in there, yet looking at thousands of them takes a lot of time.
        // Those are instead left out until something happens to them. Wherever this could be is made to call Wake().

        /// <summary>Whether this and everything inside is left out of updates.</summary>
        internal bool IsAsleep;

        /// <summary>The last pass over the children of the parent which this was part of.</summary>
        internal ulong LastUpdatePass;

        private SleepTraits? sleepTraits;

        internal SleepTraits SleepTraits => sleepTraits ??= SleepTraits.Of(GetType());

        /// <summary>
        /// Whether updates wouldn't do anything until the next call to <see cref="Wake"/> or invalidation.
        /// Types overriding <see cref="Update"/> (or any of the similar methods) are updated every frame, unless they override this as well.
        /// </summary>
        protected internal virtual bool CanSleep => true;

        internal virtual bool AreChildrenAsleep => true;

        /// <summary>Whether this stays alive for as long as neither lifetime is changed.</summary>
        internal virtual bool HasSettledLife => lifetimeStart == double.MinValue && lifetimeEnd == double.MaxValue && SleepTraits.HasDefaultLife;

        /// <summary>Has to be called whenever there's something to do in the next update.</summary>
        protected internal void Wake()
        {
            var drawable = this;

            while (drawable.IsAsleep)
            {
                drawable.IsAsleep = false;

                if (drawable.parent == null)
                    return;

                drawable.parent.AwakeChildrenChanged = true;
                drawable = drawable.parent;
            }
        }

        internal sealed override void OnTransformAdded() => Wake();

        /// <summary>To be called after an update.</summary>
        internal bool TryFallAsleep() =>
            IsAsleep = SleepTraits.CanSleep
                       && loadState == LoadState.Loaded
                       && scheduler == null
                       && onUpdate == null
                       && customClock == null
                       && !HasTransforms
                       && CanSleep
                       && AreChildrenAsleep;
    }

    /// <summary>What there is to know about a type of drawable to decide whether it can be left out of updates.</summary>
    internal class SleepTraits
    {
        private static readonly Dictionary<Type, SleepTraits> known = new Dictionary<Type, SleepTraits>();

        /// <summary>Whether all overridden methods which are called each frame are accounted for by <see cref="Drawable.CanSleep"/>.</summary>
        public readonly bool CanSleep = true;

        /// <summary>Whether being alive depends on nothing but the lifetime.</summary>
        public readonly bool HasDefaultLife = true;

        /// <summary>Whether being present depends on nothing but what causes an invalidation when changed.</summary>
        public readonly bool HasDefaultPresence = true;

        /// <summary>Whether <see cref="Drawable.MarkDirty"/> is called for everything being present depends on.</summary>
        public readonly bool HasTrackedPresence = true;

        /// <summary>Whether masking is updated as usual, thus depending on nothing but what is invalidated.</summary>
        public readonly bool HasDefaultMasking = true;

        /// <summary>Whether draw nodes are generated as usual, thus depending on nothing but what is invalidated.</summary>
        public readonly bool HasDefaultDrawNodes = true;

        /// <summary>Whether this is a composite which draws nothing by itself other than what can be set for any.</summary>
        public readonly bool HasDefaultCompositeDrawNode;

        private SleepTraits(Type type)
        {
            if (type == typeof(Drawable) || type == typeof(Containers.CompositeDrawable))
            {
                HasDefaultCompositeDrawNode = type == typeof(Containers.CompositeDrawable);
                return;
            }

            if (type.BaseType != null && typeof(Drawable).IsAssignableFrom(type.BaseType))
            {
                var inherited = Of(type.BaseType);
                CanSleep = inherited.CanSleep;
                HasDefaultLife = inherited.HasDefaultLife;
                HasDefaultPresence = inherited.HasDefaultPresence;
                HasTrackedPresence = inherited.HasTrackedPresence;
                HasDefaultMasking = inherited.HasDefaultMasking;
                HasDefaultDrawNodes = inherited.HasDefaultDrawNodes;
                HasDefaultCompositeDrawNode = inherited.HasDefaultCompositeDrawNode;
            }

            bool updates = false, decides = false;

            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!method.IsVirtual)
                    continue;

                switch (method.Name)
                {
                    case "Update":
                    case "UpdateSubTree":
                    case "UpdateAfterChildren":
                    case "UpdateAfterAutoSize":
                    case "UpdateAfterChildrenLife":
                    case "UpdateChildrenLife":
                    case "CheckChildrenLife":
                    case "get_RequiresChildrenUpdate":
                        updates = true;
                        break;

                    case "get_CanSleep":
                        decides = true;
                        break;

                    case "get_ShouldBeAlive":
                    case "get_LifetimeStart":
                    case "get_LifetimeEnd":
                        HasDefaultLife = false;
                        break;

                    case "get_IsPresent":
                        HasDefaultPresence = false;
                        if (type != typeof(Sprites.SpriteText) && type != typeof(Pooling.PoolableDrawable))
                            HasTrackedPresence = false;
                        break;

                    case "UpdateSubTreeMasking":
                        HasDefaultMasking = false;
                        break;

                    case "CreateDrawNode":
                        HasDefaultCompositeDrawNode = false;
                        break;

                    case "GenerateDrawNodeSubtree":
                        if (type != typeof(Containers.CircularContainer) && type != typeof(Lines.SmoothPath))
                            HasDefaultDrawNodes = false;
                        break;
                }
            }

            if (updates && !decides)
                CanSleep = false;
        }

        public static SleepTraits Of(Type type)
        {
            if (!known.TryGetValue(type, out var traits))
                known[type] = traits = new SleepTraits(type);
            return traits;
        }
    }
}
