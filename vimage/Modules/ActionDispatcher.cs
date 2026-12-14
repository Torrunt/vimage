using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SFML.Window;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage.Modules
{
    /// <summary>Maps actions (from controls, the context menu and custom actions) to what they do.</summary>
    internal sealed class ActionDispatcher(ImageViewer viewer)
    {
        private Config Config => viewer.Config;

        public void DoAction(Action action)
        {
            var transform = viewer.Transform;
            var windowManager = viewer.WindowManager;
            var appearance = viewer.Appearance;
            var animation = viewer.Animation;
            var folder = viewer.Folder;
            var input = viewer.Input;

            switch (action)
            {
                case Action.Close:
                    viewer.CloseNextTick = true;
                    return;
                case Action.OpenContextMenu:
                    viewer.ContextMenu?.Open(Mouse.GetPosition());
                    return;
                case Action.PrevImage:
                    folder.PrevImage();
                    return;
                case Action.NextImage:
                    folder.NextImage();
                    return;

                case Action.RotateClockwise:
                    transform.RotateImage(transform.Rotation + 90);
                    return;
                case Action.RotateAntiClockwise:
                    transform.RotateImage(transform.Rotation - 90);
                    return;
                case Action.Flip:
                    _ = transform.FlipImage();
                    return;
                case Action.FitToMonitorHeight:
                    transform.ToggleFitToMonitor(LimitImagesToMonitorOption.Height);
                    return;
                case Action.FitToMonitorWidth:
                    transform.ToggleFitToMonitor(LimitImagesToMonitorOption.Width);
                    return;
                case Action.FitToMonitorAuto:
                    transform.ToggleFitToMonitor(LimitImagesToMonitorOption.Auto);
                    return;
                case Action.ZoomIn:
                    transform.Zoom(
                        Math.Min(
                            transform.CurrentZoom
                                + (
                                    input.ZoomFaster
                                        ? (Config.ZoomSpeedFast / 100f)
                                        : (Config.ZoomSpeed / 100f)
                                ),
                            ImageTransform.ZOOM_MAX
                        ),
                        !input.ZoomAlt,
                        true
                    );
                    return;
                case Action.ZoomOut:
                    transform.Zoom(
                        Math.Max(
                            transform.CurrentZoom
                                - (
                                    input.ZoomFaster
                                        ? (Config.ZoomSpeedFast / 100f)
                                        : (Config.ZoomSpeed / 100f)
                                ),
                            ImageTransform.ZOOM_MIN
                        ),
                        !input.ZoomAlt,
                        true
                    );
                    return;

                case Action.ToggleSmoothing:
                    _ = appearance.ToggleSmoothing();
                    return;
                case Action.ToggleBackground:
                    _ = appearance.ToggleBackground();
                    return;
                case Action.TransparencyToggle:
                    _ = appearance.ToggleImageTransparency();
                    return;
                case Action.ToggleLock:
                    _ = windowManager.ToggleLock();
                    return;
                case Action.ToggleAlwaysOnTop:
                    _ = windowManager.ToggleAlwaysOnTop();
                    return;
                case Action.ToggleTitleBar:
                    _ = windowManager.ToggleTitleBar();
                    return;

                case Action.NextFrame:
                    animation.NextFrame();
                    return;
                case Action.PrevFrame:
                    animation.PrevFrame();
                    return;
                case Action.PauseAnimation:
                    _ = animation.ToggleAnimation();
                    return;
                case Action.PlaybackSpeedIncrease:
                    animation.AdjustPlaybackSpeed(Config.AdjustPlaybackSpeedAmount / 100f);
                    return;
                case Action.PlaybackSpeedDecrease:
                    animation.AdjustPlaybackSpeed(-(Config.AdjustPlaybackSpeedAmount / 100f));
                    return;
                case Action.PlaybackSpeedReset:
                    animation.ResetPlaybackSpeed();
                    return;

                case Action.OpenSettings:
                    viewer.FileOps.OpenConfig();
                    return;
                case Action.ResetImage:
                    transform.ResetImage();
                    return;
                case Action.OpenAtLocation:
                    viewer.FileOps.OpenFileAtLocation();
                    return;
                case Action.Delete:
                    viewer.FileOps.DeleteFile();
                    return;
                case Action.Copy:
                    viewer.FileOps.CopyFile();
                    return;
                case Action.CopyAsImage:
                    viewer.FileOps.CopyAsImage();
                    return;
                case Action.OpenDuplicateImage:
                    viewer.FileOps.OpenDuplicateWindow();
                    return;
                case Action.OpenFullDuplicateImage:
                    viewer.FileOps.OpenDuplicateWindow(true);
                    return;
                case Action.RandomImage:
                    folder.RandomImage();
                    return;

                case Action.MoveLeft:
                    if (input.Dragging)
                        return;
                    windowManager.Move(
                        -(input.ZoomFaster ? Config.MoveSpeedFast : Config.MoveSpeed),
                        0
                    );
                    return;
                case Action.MoveRight:
                    if (input.Dragging)
                        return;
                    windowManager.Move(
                        input.ZoomFaster ? Config.MoveSpeedFast : Config.MoveSpeed,
                        0
                    );
                    return;
                case Action.MoveUp:
                    if (input.Dragging)
                        return;
                    windowManager.Move(
                        0,
                        -(input.ZoomFaster ? Config.MoveSpeedFast : Config.MoveSpeed)
                    );
                    return;
                case Action.MoveDown:
                    if (input.Dragging)
                        return;
                    windowManager.Move(
                        0,
                        input.ZoomFaster ? Config.MoveSpeedFast : Config.MoveSpeed
                    );
                    return;

                case Action.TransparencyIncrease:
                    appearance.AdjustImageTransparency(-1);
                    return;
                case Action.TransparencyDecrease:
                    appearance.AdjustImageTransparency(1);
                    return;

                case Action.UndoCrop:
                    viewer.Crop.UndoCrop();
                    return;
                case Action.ExitAll:
                    FileOperations.ExitAllInstances();
                    return;
                case Action.RerenderSVG:
                    transform.RenderSVGAtCurrentZoom();
                    return;

                case Action.VisitWebsite:
                    FileOperations.VisitWebsite();
                    return;

                case Action.SortName:
                    folder.ChangeSortBy(SortBy.Name);
                    return;
                case Action.SortDate:
                    folder.ChangeSortBy(SortBy.Date);
                    return;
                case Action.SortDateModified:
                    folder.ChangeSortBy(SortBy.DateModified);
                    return;
                case Action.SortDateCreated:
                    folder.ChangeSortBy(SortBy.DateCreated);
                    return;
                case Action.SortSize:
                    folder.ChangeSortBy(SortBy.Size);
                    return;
                case Action.SortAscending:
                    folder.ChangeSortByDirection(SortDirection.Ascending);
                    return;
                case Action.SortDescending:
                    folder.ChangeSortByDirection(SortDirection.Descending);
                    return;
            }
        }

        public void DoCustomAction(string actionKey)
        {
            var a = Config.CustomActions.FirstOrDefault((a) => a.Name == actionKey);
            var action = a?.Func;
            if (action == null || action == "")
                return;

            if (action.StartsWith('-'))
            {
                // Apply arguments to current instance of vimage
                viewer.Arguments.ApplyArguments(action.Split(' '));
                return;
            }

            var file = viewer.File;

            // Open new process with arguments
            if (file == "" && (action.Contains("%f") || action.Contains("%d")))
                return; // don't do the action if it requires the Filename but there isn't one

            action = action.Replace("%f", "\"" + file + "\"");
            action = action.Replace("%d", Path.GetDirectoryName(file) + "\\");

            // Split exe and arguments by the first space (regex to exclude the spaces within the quotes of the exe's path)
            var s = Actions.CustomActionSplitRegex().Split(action, 2);

            if (s[0].Contains('%'))
                s[0] = Environment.ExpandEnvironmentVariables(s[0]);

            try
            {
                _ = Process.Start(
                    new ProcessStartInfo
                    {
                        FileName = s[0],
                        Arguments = s[1],
                        UseShellExecute = true,
                    }
                );
            }
            catch (Exception) { }
        }
    }
}
