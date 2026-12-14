using SFML.Graphics;
using SFML.System;
using vimage.Common;
using vimage.Display;

namespace vimage.Modules
{
    /// <summary>Applies command-line style arguments (from launch arguments or custom actions starting with '-').</summary>
    internal sealed class CommandLineArgs(ImageViewer viewer)
    {
        public void ApplyArguments(string[] args, bool ignoreFirst = false)
        {
            var transform = viewer.Transform;
            var windowManager = viewer.WindowManager;
            var appearance = viewer.Appearance;
            var animation = viewer.Animation;
            var folder = viewer.Folder;

            var viewCenter = new Vector2f(transform.Size.X / 2f, transform.Size.Y / 2f);

            int toggleSync = -1;
            int toggleSyncVal = -1;
            bool t = false;

            for (int i = ignoreFirst ? 1 : 0; i < args.Length; i++)
            {
                int val = -1;
                if (i < args.Length - 1 && !int.TryParse(args[i + 1], out val))
                    val = -1;

                float valf;
                switch (args[i])
                {
                    case "-x":
                        if (val != -1)
                        {
                            windowManager.NextWindowPos.X = val;
                            i++;
                        }
                        break;
                    case "-y":
                        if (val != -1)
                        {
                            windowManager.NextWindowPos.Y = val;
                            i++;
                        }
                        break;
                    case "-sizeX":
                        if (val != -1)
                        {
                            transform.Size.X = (uint)val;
                            i++;
                        }
                        break;
                    case "-sizeY":
                        if (val != -1)
                        {
                            transform.Size.Y = (uint)val;
                            i++;
                        }
                        break;
                    case "-centerX":
                        if (!float.TryParse(args[i + 1], out valf))
                            valf = -1;
                        if (valf != -1)
                        {
                            viewCenter.X = valf;
                            viewer.Updated = true;
                            i++;
                        }
                        break;
                    case "-centerY":
                        if (!float.TryParse(args[i + 1], out valf))
                            valf = -1;
                        if (valf != -1)
                        {
                            viewCenter.Y = valf;
                            viewer.Updated = true;
                            i++;
                        }
                        break;
                    case "-zoom":
                        if (!float.TryParse(args[i + 1], out valf))
                            valf = 0;
                        if (valf != 0)
                            transform.Zoom(valf, true);
                        i++;
                        break;
                    case "-rotation":
                        if (val != -1)
                        {
                            if (transform.Rotation != val)
                                transform.RotateImage(val);
                            i++;
                        }
                        break;
                    case "-color":
                    case "-colour":
                        var colour = System.Drawing.ColorTranslator.FromHtml(args[i + 1]);
                        appearance.SetImageColor(new Color(colour.R, colour.G, colour.B, colour.A));
                        viewer.Updated = true;
                        i++;
                        break;
                    case "-alpha":
                        if (val != -1)
                        {
                            if (val >= 0 && val <= 255)
                                appearance.SetImageTransparency((byte)val);
                            i++;
                        }
                        break;
                    case "-speed":
                        if (!float.TryParse(args[i + 1], out valf))
                            valf = 0;
                        animation.SetPlaybackSpeed(valf);
                        i++;
                        break;

                    case "-frame":
                        if (val != -1)
                        {
                            if (viewer.Image is AnimatedImage animatedImage)
                            {
                                _ = animatedImage.SetFrame(val);
                                viewer.Updated = true;
                            }

                            i++;
                        }
                        break;
                    case "-next":
                        folder.NextImage();
                        break;
                    case "-prev":
                        folder.PrevImage();
                        break;
                    case "-random":
                        folder.RandomImage();
                        break;
                    case "-reset":
                        transform.ResetImage();
                        break;
                    case "-clearMemory":
                        Graphics.ClearMemory(viewer.Image, viewer.File);
                        break;
                    case "-rerenderSVG":
                        transform.RenderSVGAtCurrentZoom();
                        break;

                    case "-fitToMonitorHeight":
                        transform.ToggleFitToMonitor(LimitImagesToMonitorOption.Height);
                        break;
                    case "-fitToMonitorWidth":
                        transform.ToggleFitToMonitor(LimitImagesToMonitorOption.Width);
                        break;
                    case "-fitToMonitorAuto":
                        transform.ToggleFitToMonitor(LimitImagesToMonitorOption.Auto);
                        break;

                    case "-toggleSync":
                        toggleSync = 0;
                        break;

                    case "-flip":
                        if (val == 0 || val == 1)
                        {
                            _ = transform.FlipImage(val);
                            i++;
                        }
                        else
                            t = transform.FlipImage(toggleSyncVal);
                        break;
                    case "-smoothing":
                        if (val == 0 || val == 1)
                        {
                            _ = appearance.ToggleSmoothing(val);
                            i++;
                        }
                        else
                            t = appearance.ToggleSmoothing(toggleSyncVal);
                        break;
                    case "-background":
                        if (val == 0 || val == 1)
                        {
                            _ = appearance.ToggleBackground(val);
                            i++;
                        }
                        else
                            t = appearance.ToggleBackground(toggleSyncVal);
                        break;
                    case "-lock":
                        if (val == 0 || val == 1)
                        {
                            _ = windowManager.ToggleLock(val);
                            i++;
                        }
                        else
                            t = windowManager.ToggleLock(toggleSyncVal);
                        break;
                    case "-alwaysOnTop":
                        if (val == 0 || val == 1)
                        {
                            _ = windowManager.ToggleAlwaysOnTop(val);
                            i++;
                        }
                        else
                            t = windowManager.ToggleAlwaysOnTop(toggleSyncVal);
                        break;
                    case "-clickThrough":
                        if (val == 0 || val == 1)
                        {
                            _ = windowManager.ToggleClickThroughAble(val);
                            i++;
                        }
                        else
                            t = windowManager.ToggleClickThroughAble(toggleSyncVal);
                        break;
                    case "-titleBar":
                        if (val == 0 || val == 1)
                        {
                            _ = windowManager.ToggleTitleBar(val);
                            i++;
                        }
                        else
                            t = windowManager.ToggleTitleBar(toggleSyncVal);
                        break;
                    case "-taskbarIcon":
                        if (val == 0 || val == 1)
                        {
                            _ = windowManager.ToggleTaskBarIconVisible(val);
                            i++;
                        }
                        else
                            t = windowManager.ToggleTaskBarIconVisible(toggleSyncVal);
                        break;
                    case "-animation":
                        if (val == 0 || val == 1)
                        {
                            _ = animation.ToggleAnimation(val);
                            i++;
                        }
                        else
                            t = animation.ToggleAnimation(toggleSyncVal);
                        break;
                    case "-defaultTransparency":
                        if (val == 0 || val == 1)
                        {
                            _ = appearance.ToggleImageTransparency(val);
                            i++;
                        }
                        else
                            t = appearance.ToggleImageTransparency(toggleSyncVal);
                        break;
                }

                if (toggleSyncVal == -1)
                {
                    if (toggleSync == 0)
                        toggleSync = 1;
                    else if (toggleSync == 1)
                        toggleSyncVal = t ? 1 : 0;
                }
            }

            // Update view
            var size = transform.Size;
            var zoom = transform.CurrentZoom;
            var flippedX = transform.FlippedX;
            var view = viewer.Window.GetView();
            view.Center = viewCenter;
            if (transform.Rotation == 90 || transform.Rotation == 270)
            {
                windowManager.NextWindowSize = new Vector2u(
                    (uint)(size.Y * zoom),
                    (uint)(size.X * zoom)
                );
                view.Size = new Vector2f(size.Y, size.X * (flippedX ? -1 : 1));
            }
            else
            {
                windowManager.NextWindowSize = new Vector2u(
                    (uint)(size.X * zoom),
                    (uint)(size.Y * zoom)
                );
                view.Size = new Vector2f(size.X * (flippedX ? -1 : 1), size.Y);
            }
            viewer.Window.SetView(view);
            viewer.Window.Size = windowManager.NextWindowSize;
        }
    }
}
