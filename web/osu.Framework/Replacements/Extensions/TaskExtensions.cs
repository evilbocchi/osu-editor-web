// Upstream blocks the thread until the task completes, which there is nothing left to do for if it's the only thread.

using System;
using System.Threading.Tasks;
using osu.Framework.Threading;

namespace osu.Framework.Extensions
{
    public static class TaskExtensions
    {
        public static void WaitSafely(this Task task)
        {
            wait(task);
            task.GetAwaiter().GetResult();
        }

        public static T GetResultSafely<T>(this Task<T> task)
        {
            wait(task);
            return task.GetAwaiter().GetResult();
        }

        private static void wait(Task task)
        {
            if (!BackgroundWork.Wait(() => task.IsCompleted))
                throw new InvalidOperationException($"Waited for a task which can't complete before returning to the browser ({task.Status}).");
        }
    }
}
