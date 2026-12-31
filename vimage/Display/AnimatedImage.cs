using System;
using System.Collections.Generic;
using System.Threading;
using SFML.Graphics;

namespace vimage.Display
{
    internal sealed class AnimatedImageData
    {
        public Texture[] Frames = [];
        public int[] FrameDelays = [];
        public int FrameCount = 0;
        public bool FullyLoaded = false;
        public volatile bool CancelLoading = false;

        /// <summary>Stops the loader from using or adding frames while they're being disposed.</summary>
        public readonly Lock LoadLock = new();

        public readonly ManualResetEventSlim FirstFrameLoaded = new(false);

        /// <summary>Rotation from the image's EXIF orientation (0, 90, 180 or 270).</summary>
        public int DefaultRotation;

        private bool _Smooth = true;
        public bool Smooth
        {
            get { return _Smooth; }
            set
            {
                _Smooth = value;
                if (FullyLoaded)
                {
                    foreach (var texture in Frames)
                        texture.Smooth = _Smooth;
                }
            }
        }

        /// <summary>Whether to use mipmaps when needed.</summary>
        public bool Mipmap = true;

        /// <summary>Frames that have had their mipmaps generated.</summary>
        private readonly HashSet<Texture> MipmappedFrames = new(ReferenceEqualityComparer.Instance);

        /// <summary>Generates mipmaps for a frame if it doesn't have them yet (main thread only).</summary>
        public void EnsureMipmap(Texture frame)
        {
            if (!Mipmap)
                return;
            lock (LoadLock)
            {
                if (!CancelLoading && MipmappedFrames.Add(frame))
                    _ = frame.GenerateMipmap();
            }
        }

        /// <summary>Removes a frame's mipmap so it can get generated again. Call after changing a frame's pixels.</summary>
        public void RemoveMipmap(Texture frame) => MipmappedFrames.Remove(frame);

        public AnimatedImageData() { }
    }

    internal sealed class AnimatedImage : DisplayObject
    {
        public AnimatedImageData Data;
        public Sprite Sprite;
        public new Texture Texture
        {
            get => Sprite.Texture;
            private set { }
        }

        public int CurrentFrame;
        public int TotalFrames
        {
            get => Data.Frames.Length;
            private set { }
        }

        public bool Playing = true;
        public bool Looping
        {
            get;
            set
            {
                field = value;
                Finished = false;
            }
        } = true;
        public bool Finished = false;

        /// <summary>How many times this animation has played.</summary>
        public int LoopCount = 0;

        /// <summary> Keeps track of when to change frame. Resets on frame change. </summary>
        public float CurrentTime;

        public float SpeedMultiplier
        {
            get;
            set
            {
                if (field == value)
                    return;
                field = value;
                CurrentTime = 0;
            }
        } = 1.0f;

        /// <summary>Whether frames need mipmaps (the image has been scaled down).</summary>
        public bool NeedsMipmaps
        {
            get;
            set
            {
                if (value && !field)
                    Data.EnsureMipmap(Sprite.Texture);
                field = value;
            }
        }

        /// <summary>Default Frame Delay for animated images that don't define it.</summary>
        public static readonly int DEFAULT_FRAME_DELAY = 100;

        public AnimatedImage(AnimatedImageData data)
        {
            Data = data;

            Sprite = new Sprite(data.Frames[0]);
            AddChild(Sprite);

            CurrentTime = 0;
        }

        public bool Update(float dt)
        {
            if (!Playing)
                return false;

            CurrentTime += dt * SpeedMultiplier;
            var frame = CurrentFrame;

            while (CurrentTime >= Data.FrameDelays[frame])
            {
                CurrentTime -= Data.FrameDelays[frame];

                if (frame == TotalFrames - 1)
                {
                    LoopCount++;
                    if (!Looping)
                    {
                        Finished = true;
                        Playing = false;
                        break;
                    }
                    frame = 0;
                }
                else
                    frame++;
            }

            if (frame == CurrentFrame)
                return false;

            return SetFrame(frame);
        }

        /// <summary>How often to check if the next frame has loaded (when it's needed but hasn't loaded yet).</summary>
        private const float FrameLoadPollInterval = 10;

        /// <summary>Milliseconds until the next frame should be shown (at the current speed).</summary>
        public float TimeUntilNextFrame
        {
            get
            {
                var frames = Data.Frames;
                var next = CurrentFrame + 1 < frames.Length ? CurrentFrame + 1 : 0;
                if (frames[next] == null)
                    return FrameLoadPollInterval;
                return Math.Max(0, Data.FrameDelays[CurrentFrame] - CurrentTime) / SpeedMultiplier;
            }
        }

        public bool SetFrame(int number)
        {
            if (number >= TotalFrames)
                return false;

            if (!Data.FullyLoaded && Data.Frames[number] == null)
                return false; // Hang if next frame hasn't loaded yet

            CurrentFrame = number;
            Finished = CurrentFrame == TotalFrames - 1;

            Sprite.Texture = Data.Frames[CurrentFrame];
            if (NeedsMipmaps)
                Data.EnsureMipmap(Sprite.Texture);

            return true;
        }

        public void NextFrame()
        {
            _ = SetFrame(Math.Min(CurrentFrame + 1, TotalFrames));
        }

        public void PrevFrame()
        {
            _ = SetFrame(Math.Max(CurrentFrame - 1, 0));
        }

        public void Stop()
        {
            Playing = false;
        }

        public void Play()
        {
            Playing = true;
        }

        public void GotoAndPlay(int number)
        {
            _ = SetFrame(number);
            Play();
        }

        public void GotoAndStop(int number)
        {
            _ = SetFrame(number);
            Stop();
        }
    }
}
