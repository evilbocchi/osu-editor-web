// Replaces upstream's scheduler, which owns threads, with one processed by BackgroundWork between frames.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace osu.Framework.Threading
{
    public sealed class ThreadedTaskScheduler : TaskScheduler, IDisposable
    {
        private readonly LinkedList<Task> tasks = new LinkedList<Task>();
        private readonly string name;
        private readonly Func<bool> source;

        private int runningTaskCount;

        public string GetStatusString() => $"{name} concurrency:{MaximumConcurrencyLevel} running:{runningTaskCount} pending:{tasks.Count}";

        public ThreadedTaskScheduler(int numberOfThreads, string name)
        {
            this.name = name;
            BackgroundWork.AddSource(source = runNext);
        }

        private bool runNext()
        {
            if (tasks.First is not { } node)
                return false;

            tasks.RemoveFirst();
            execute(node.Value);
            return true;
        }

        private bool execute(Task task)
        {
            runningTaskCount++;

            try
            {
                return TryExecuteTask(task);
            }
            finally
            {
                runningTaskCount--;
            }
        }

        protected override void QueueTask(Task task) => tasks.AddLast(task);

        protected override IEnumerable<Task> GetScheduledTasks() => tasks.ToArray();

        // Mirrors upstream, where this only happens on the scheduler's own threads.
        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued)
        {
            if (runningTaskCount == 0)
                return false;

            if (taskWasPreviouslyQueued)
                tasks.Remove(task);

            return execute(task);
        }

        public override int MaximumConcurrencyLevel => 1;

        public void Dispose()
        {
            while (runNext())
            {
            }

            BackgroundWork.RemoveSource(source);
        }
    }
}
