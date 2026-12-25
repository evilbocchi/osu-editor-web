using System.Collections.Generic;

namespace osu.Framework.Graphics.Containers
{
    public partial class CompositeDrawable
    {
        private static ulong currentUpdatePass;

        /// <summary>Whether <see cref="awakeChildren"/> is outdated.</summary>
        internal bool AwakeChildrenChanged = true;

        /// <summary>The part of <see cref="aliveInternalChildren"/> which isn't asleep.</summary>
        private readonly List<Drawable> awakeChildren = new List<Drawable>();

        /// <summary>Whether all children are alive and remain so, unless <see cref="ChildLifeChanged"/> is called.</summary>
        private bool isChildrenLifeSettled;

        protected internal override bool CanSleep => childrenSizeDependencies.IsValid && schedulerAfterChildren == null && updateLimit == UpdateLimit.None;

        internal override bool AreChildrenAsleep
        {
            get
            {
                if (!isChildrenLifeSettled)
                    return false;

                // Children of what can't be seen don't get updated, so it doesn't matter what they are waiting for.
                if (IsMaskedAway || (SleepTraits.HasDefaultPresence && !IsPresent))
                    return true;

                if (AwakeChildrenChanged)
                    findAwakeChildren();
                return awakeChildren.Count == 0;
            }
        }

        internal void ChildLifeChanged()
        {
            isChildrenLifeSettled = false;
            Wake();
        }

        /// <summary>Has to be called after children were added, removed or reordered.</summary>
        private void childrenChanged()
        {
            AwakeChildrenChanged = true;
            ChildLifeChanged();
            MarkDirty(true);
        }

        private void findAwakeChildren()
        {
            AwakeChildrenChanged = false;
            awakeChildren.Clear();

            for (int i = 0; i < aliveInternalChildren.Count; i++)
            {
                var child = aliveInternalChildren[i];
                if (!child.IsAsleep)
                    awakeChildren.Add(child);
            }
        }

        private void updateAwakeChildren()
        {
            ulong pass = ++currentUpdatePass;
            bool anyFellAsleep = false;

            if (AwakeChildrenChanged)
                findAwakeChildren();

            for (int i = 0; i < awakeChildren.Count; i++)
            {
                var child = awakeChildren[i];

                if (child.LastUpdatePass == pass)
                    continue;

                child.LastUpdatePass = pass;
                updateChild(child);

                if (AwakeChildrenChanged)
                {
                    // Children were added, removed or woken up in the meantime. Whichever were updated already get skipped above.
                    findAwakeChildren();
                    i = -1;
                }

                anyFellAsleep |= child.TryFallAsleep();
            }

            AwakeChildrenChanged |= anyFellAsleep;
        }
    }
}
