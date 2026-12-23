using System;
using System.Threading;

namespace vimage.Loading
{
    /// <summary>Preloads images in a background thread.</summary>
    internal sealed class ImagePreloader
    {
        private readonly Lock RequestLock = new();
        private readonly AutoResetEvent RequestAdded = new(false);
        private string[]? Request;
        private Thread? Thread;

        /// <summary>Preloads the first valid image in the list (skips files that fail be load).</summary>
        public void Preload(string[] files)
        {
            lock (RequestLock)
            {
                Request = files;
                Thread ??= StartThread();
            }
            RequestAdded.Set();
        }

        private Thread StartThread()
        {
            var thread = new Thread(Run) { Name = "ImagePreloadThread", IsBackground = true };
            thread.Start();
            return thread;
        }

        private bool HasRequest
        {
            get
            {
                lock (RequestLock)
                    return Request is not null;
            }
        }

        private string[]? TakeRequest()
        {
            lock (RequestLock)
            {
                var request = Request;
                Request = null;
                return request;
            }
        }

        private void Run()
        {
            while (true)
            {
                _ = RequestAdded.WaitOne();
                var files = TakeRequest();
                if (files is null)
                    continue;

                foreach (var file in files)
                {
                    // Stop if there's a newer request (user changed image again)
                    if (HasRequest || TryPreload(file))
                        break;
                }
            }
        }

        private static bool TryPreload(string file)
        {
            try
            {
                return Graphics.PreloadImage(file);
            }
            catch (Exception)
            {
                // Ignore errors in background thread
                return false;
            }
        }
    }
}
