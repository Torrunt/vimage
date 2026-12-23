using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace vimage.Loading
{
    /// <summary>Multi-threaded decoding of frames for animated images.</summary>
    /// <param name="frameCount">How many frames there are.</param>
    /// <param name="maxPending">How many frames to decode at the same time.</param>
    /// <param name="decode">The function to decode a frame.</param>
    internal sealed class ParallelFrameDecoder<T>(
        int frameCount,
        int maxPending,
        Func<int, T> decode
    ) : IDisposable
        where T : IDisposable
    {
        private readonly Queue<Task<T>> Pending = new();
        private int NextIndex;

        /// <summary>Get the next frame.</summary>
        public T Next()
        {
            StartDecoding();
            var next = Pending.Dequeue();
            // Keep the other threads busy while this frame is being used
            StartDecoding();
            return next.GetAwaiter().GetResult();
        }

        private void StartDecoding()
        {
            while (Pending.Count < maxPending && NextIndex < frameCount)
            {
                var index = NextIndex++;
                Pending.Enqueue(Task.Run(() => decode(index)));
            }
        }

        /// <summary>Waits for any frames still being decoded and disposes them.</summary>
        public void Dispose()
        {
            while (Pending.TryDequeue(out var task))
            {
                try
                {
                    task.GetAwaiter().GetResult().Dispose();
                }
                catch
                {
                    // Frame isn't needed anymore
                }
            }
        }
    }
}
