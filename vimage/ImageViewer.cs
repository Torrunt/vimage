using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using SFML.Graphics;
using SFML.Window;
using vimage.Common;
using vimage.Display;
using vimage.Input;
using vimage.Modules;
using vimage.UI;
using vimage.Utils;

namespace vimage
{
    /// <summary>
    /// The image viewer window. Holds the window, the current image and the modules
    /// (see the vimage.Modules namespace), and runs the main loop.
    /// </summary>
    internal sealed class ImageViewer
    {
        public static string VERSION_NO =
            Assembly
                .GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion?.Split('+')[0] ?? "#";

        public RenderWindow Window;
        public SFML.ObjectBase? Image;
        public string File = "";
        public readonly ContextMenu? ContextMenu;

        public readonly ConfigManager ConfigManager;
        public readonly InputHandler Input;
        public readonly ActionDispatcher Actions;
        public readonly ImageTransform Transform;
        public readonly CropTool Crop;
        public readonly WindowManager WindowManager;
        public readonly ImageAppearance Appearance;
        public readonly AnimationController Animation;
        public readonly ImageLoader Loader;
        public readonly FolderNavigator Folder;
        public readonly FileOperations FileOps;
        public readonly CommandLineArgs Arguments;

        public Config Config => ConfigManager.Config;

        public bool Updated = false;
        public bool CloseNextTick = false;

        public ImageViewer(string file, string[] args)
        {
            // Save Mouse Position -> will open image at this position
            var mousePos = Mouse.GetPosition();

            // Create Window
            Window = new RenderWindow(
                new VideoMode((0, 0)),
                File + " - vimage",
                Styles.None,
                State.Windowed
            )
            {
                Position = mousePos,
            };

            // Make Window Transparent (can only tell if image being viewed has transparency)
            var bb = new DWM_BLURBEHIND
            {
                dwFlags = DWM_BB.Enable | DWM_BB.BlurRegion,
                fEnable = true,
                hRgnBlur = DWM.CreateRectRgn(0, 0, -1, -1),
            };
            DWM.DwmEnableBlurBehindWindow(Window.NativeHandle, ref bb);

            // Modules
            ConfigManager = new ConfigManager(this);
            Input = new InputHandler(this);
            Actions = new ActionDispatcher(this);
            Transform = new ImageTransform(this);
            Crop = new CropTool(this);
            WindowManager = new WindowManager(this);
            Appearance = new ImageAppearance(this);
            Animation = new AnimationController(this);
            Loader = new ImageLoader(this);
            Folder = new FolderNavigator(this);
            FileOps = new FileOperations(this);
            Arguments = new CommandLineArgs(this);

            Graphics.MaxTextures = (uint)Config.MaxTextures;
            Graphics.MaxAnimations = (uint)Config.MaxAnimations;
            Graphics.TextureMaxSize = Math.Min(Graphics.TextureMaxSize, 8192);
            WindowManager.ShowTitleBar = Config.ShowTitleBar;
            if (WindowManager.ShowTitleBar)
                DWM.TitleBarSetVisible(Window, true);

            // Get Image
            _ = Loader.ChangeImage(file);

            if (Image == null)
            {
                Window.Close();
                return;
            }

            WindowManager.NextWindowPos = WindowManager.GetInitialPosition(mousePos);

            // Arguments?
            if (args.Length > 1)
                Arguments.ApplyArguments(args, true);

            // Display Window
            Window.Size = WindowManager.NextWindowSize;
            Window.Position = WindowManager.NextWindowPos;
            Redraw();
            Updated = false;
            _ = Window.SetActive();
            Crop.ViewStateHistory.Clear();

            // Get/Set Folder Sorting
            Folder.DetectSorting(file);

            // Create Context Menu
            ContextMenu = new ContextMenu(this);
            ContextMenu.LoadItems(
                Config.ContextMenu,
                Config.ContextMenu_Animation,
                Config.ContextMenu_Animation_InsertAtIndex
            );
            ContextMenu.Setup(true);

            // Interaction
            Window.Closed += OnWindowClosed;
            Input.Attach(Window);
        }

        /// <summary>Runs the main loop until the window is closed.</summary>
        public void Run()
        {
            var clock = new Stopwatch();
            clock.Start();

            bool doRedraw;

            while (Window.IsOpen)
            {
                if (NeedsTick())
                {
                    // Add in some idle time to not thrash the CPU
                    Thread.Sleep(1);
                }
                else
                {
                    // Nothing to update - wait for input
                    MessageWait.Wait(IdleWaitTimeout);
                    clock.Restart();
                }

                if (CloseNextTick)
                {
                    Window.Close();
                    break;
                }

                // Process events
                Window.DispatchEvents();

                if (ConfigManager.ReloadConfigNextTick)
                {
                    ConfigManager.ReloadConfig();
                    ConfigManager.ReloadConfigNextTick = false;
                }

                doRedraw = false;

                // Animated Image?
                if (Image is AnimatedImage animatedImage)
                {
                    var imageUpdated = animatedImage.Update((float)clock.Elapsed.TotalMilliseconds);
                    if (!Updated && imageUpdated)
                        doRedraw = true;
                }
                clock.Restart();

                // Drag Window
                if (Input.Dragging)
                {
                    WindowManager.UpdateDrag();
                    doRedraw = true;
                }
                else if (Crop.Cropping)
                {
                    Crop.Update();
                    doRedraw = true;
                }

                // Update
                if (Updated)
                {
                    Updated = false;
                    Window.Size = WindowManager.NextWindowSize;
                    Window.Position = WindowManager.NextWindowPos;
                    doRedraw = true;
                }

                // Redraw
                if (doRedraw)
                    Redraw();

                if (WindowManager.ForceAlwaysOnTopNextTick)
                    WindowManager.ForceAlwaysOnTop();

                if (Folder.PreloadNextImageStart)
                    Folder.PreloadNextImage();
            }
        }

        private const uint IdleWaitTimeout = 1000;

        /// <summary>Whether the main loop needs to update this frame.</summary>
        private bool NeedsTick() =>
            CloseNextTick
            || ConfigManager.ReloadConfigNextTick
            || Updated
            || Input.Dragging
            || Crop.Cropping
            || WindowManager.ForceAlwaysOnTopNextTick
            || Folder.PreloadNextImageStart
            || Image is AnimatedImage { Playing: true };

        public void Redraw()
        {
            var showTitleBar = WindowManager.ShowTitleBar;
            var backgroundColour = Appearance.BackgroundColour;

            // Clear screen
            if (!Appearance.BackgroundsForImagesWithTransparency && !showTitleBar)
            {
                Window.Clear(new Color(0, 0, 0, 0));
            }
            else
            {
                Window.Clear(
                    showTitleBar
                        ? new Color(backgroundColour.R, backgroundColour.G, backgroundColour.B)
                        : backgroundColour
                );
            }
            // Draw Image
            if (Image is IDrawable drawable)
                Window.Draw(drawable);
            // Draw Other
            Crop.Draw();
            // Update the window
            Window.Display();
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            Window.Close();
        }

        public void Update()
        {
            Window.Clear(new Color(0, 0, 0, 0));
            Window.Display();
            Window.Position = WindowManager.NextWindowPos;
            Window.Size = WindowManager.NextWindowSize;
            Redraw();
        }
    }
}
