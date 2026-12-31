using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>Slideshow transition editor.</summary>
    public sealed partial class TransitionEditor : Window
    {
        private const int MaxTime = 600000;

        private readonly Config Config;
        private ObservableCollection<TransitionConfig> Items = [];

        /// <summary>Copies of the transitions from before they were edited.</summary>
        private readonly Dictionary<TransitionConfig, TransitionConfig> Originals = [];

        /// <summary>The built-in transitions (by id).</summary>
        private readonly Dictionary<string, TransitionConfig> Presets = Transitions
            .Defaults()
            .ToDictionary(t => t.Id);

        /// <summary>Layers that have been turned off (turning them back on returns the previous values).</summary>
        private readonly Dictionary<(TransitionConfig, LayerType), LayerConfig> DisabledLayers = [];

        private TransitionConfig? Selected => TransitionList.SelectedItem as TransitionConfig;

        private enum LayerType
        {
            Incoming,
            Outgoing,
            Showing,
        }

        /// <summary>The image that's selected on the transition tab.</summary>
        private LayerType TransitionTabLayer = LayerType.Incoming;
        private LayerType SelectedLayer =>
            LayerTabs.SelectedIndex == 1 ? LayerType.Showing : TransitionTabLayer;

        private readonly Dictionary<LayerType, StepTimeline> Timelines;
        private StepTimeline Timeline => Timelines[SelectedLayer];

        private ValueField? DurationField;
        private ValueField? DelayField;
        private StackPanel? ShowingAlternate;

        private bool ShowEasingCurve = false;

        /// <summary>Length of the transition's timelines (milliseconds).</summary>
        private float TimelineLength = 1;
        private float MinTimelineLength = 0;

        private LayerConfig? Layer
        {
            get => GetLayer(SelectedLayer);
            set
            {
                if (Selected is not { } transition)
                    return;
                switch (SelectedLayer)
                {
                    case LayerType.Incoming:
                        transition.Incoming = value;
                        break;
                    case LayerType.Outgoing:
                        transition.Outgoing = value;
                        break;
                    default:
                        transition.Showing = value;
                        break;
                }
            }
        }

        private LayerConfig? GetLayer(LayerType type) =>
            type switch
            {
                LayerType.Incoming => Selected?.Incoming,
                LayerType.Outgoing => Selected?.Outgoing,
                _ => Selected?.Showing,
            };

        public TransitionEditor(Config config, string? selectedId = null)
        {
            Config = config;
            InitializeComponent();
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            Timelines = new()
            {
                [LayerType.Incoming] = IncomingTimeline,
                [LayerType.Outgoing] = OutgoingTimeline,
                [LayerType.Showing] = ShowingTimeline,
            };
            foreach (var (type, timeline) in Timelines)
            {
                timeline.SelectionChanged += () => SelectLayer(type);
                timeline.StepMoved += () =>
                {
                    StepName.Text = Timeline.SelectedName;
                    UpdatePreview();
                };
                timeline.StepAdded += AddStep;
                timeline.StepDeleted += DeleteStep;
                timeline.RangeChanged += ChangeRange;
                timeline.RangeDragEnded += () =>
                {
                    MinTimelineLength = 0;
                    UpdateRanges();
                };
            }
            IncomingName.Checked += (s, e) => SelectLayer(LayerType.Incoming);
            OutgoingName.Checked += (s, e) => SelectLayer(LayerType.Outgoing);
            Preview.Rendered += UpdatePlayheads;
            Load(Transitions.Copy(Transitions.Get(config)));

            // Start with one that's being used
            TransitionList.SelectedItem = Items.FirstOrDefault(t => t.Id == selectedId)
                ?? Items.FirstOrDefault(t => config.SlideshowTransitions.Contains(t.Id))
                ?? Items.FirstOrDefault();
        }

        private void Load(List<TransitionConfig> transitions)
        {
            Items = [.. transitions];
            foreach (var transition in Items)
                Originals[transition] = Copy(transition);
            TransitionList.ItemsSource = Items;
            TransitionList.SelectedIndex = Items.Count > 0 ? 0 : -1;
            ShowTransition();
        }

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            List<TransitionConfig> transitions = [.. Items];
            Config.CustomTransitions = Transitions.AreDefaults(transitions) ? null : transitions;

            // Untick deleted ones
            var selected = Config.SlideshowTransitions.ToHashSet();
            Config.SlideshowTransitions =
            [
                .. Items.Where(t => selected.Contains(t.Id)).Select(t => t.Id),
            ];
            Config.OpenTransition = BlankIfDeleted(Config.OpenTransition);
            Config.CloseTransition = BlankIfDeleted(Config.CloseTransition);
            Config.NextImageTransition = BlankIfDeleted(Config.NextImageTransition);
            Config.PrevImageTransition = BlankIfDeleted(Config.PrevImageTransition);
            DialogResult = true;

            string BlankIfDeleted(string id) => Items.Any(t => t.Id == id) ? id : "";
        }

        #region Transitions

        private void TransitionList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            ShowTransition();

        private void Add_Click(object sender, RoutedEventArgs e) =>
            Add(
                new TransitionConfig
                {
                    Incoming = NewLayer(LayerType.Incoming),
                    Outgoing = NewLayer(LayerType.Outgoing),
                },
                Translations.Get("TransitionEditor.NewName")
            );

        private void Duplicate_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { } transition)
                Add(Copy(transition), transition.Name);
        }

        private static TransitionConfig Copy(TransitionConfig transition) =>
            Transitions.Copy([transition])[0];

        /// <summary>Undoes all the changes to the selected transition (since opening the editor).</summary>
        private void UndoChanges_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { } transition)
                RestoreSelected(Originals[transition]);
        }

        /// <summary>Resets the selected transition to the original preset.</summary>
        private void ResetPreset_Click(object sender, RoutedEventArgs e)
        {
            if (Selected is { } transition && Presets.TryGetValue(transition.Id, out var preset))
                RestoreSelected(preset);
        }

        private void RestoreSelected(TransitionConfig source)
        {
            if (Selected is not { } transition)
                return;
            Restore(transition, GetRestored(transition, source));
            TransitionList.Items.Refresh();
            ShowTransition();
        }

        /// <summary>What a transition would be after restoring it (it keeps its name if the original one has been taken).</summary>
        private TransitionConfig GetRestored(TransitionConfig transition, TransitionConfig source)
        {
            var restored = Copy(source);
            if (!IsNameFree(restored.Name, transition))
                restored.Name = transition.Name;
            return restored;
        }

        private bool IsChanged(TransitionConfig transition, TransitionConfig source) =>
            !Transitions.AreSame([transition], [GetRestored(transition, source)]);

        private void Restore(TransitionConfig transition, TransitionConfig restored)
        {
            transition.Name = restored.Name;
            transition.Incoming = restored.Incoming;
            transition.Outgoing = restored.Outgoing;
            transition.Showing = restored.Showing;
            transition.OutgoingOnTop = restored.OutgoingOnTop;
            transition.Alternate = restored.Alternate;
            foreach (var type in Timelines.Keys)
                DisabledLayers.Remove((transition, type));
        }

        /// <summary>Resets all the presets and adds back any missing ones (without changing the user's own transitions).</summary>
        private void ResetPresets_Click(object sender, RoutedEventArgs e)
        {
            // Free up the presets' names first (in case they were swapped around)
            foreach (var transition in Items)
            {
                if (Presets.ContainsKey(transition.Id))
                    transition.Name = "";
            }

            var index = 0;
            foreach (var preset in Presets.Values)
            {
                var transition = Items.FirstOrDefault(t => t.Id == preset.Id);
                var restored = Copy(preset);
                SetFreeName(restored, preset.Name);
                if (transition is null)
                {
                    transition = restored;
                    Originals[transition] = Copy(transition);
                    Items.Insert(index, transition);
                }
                else
                    Restore(transition, restored);
                index = Items.IndexOf(transition) + 1;
            }

            TransitionList.Items.Refresh();
            if (Selected is null)
                TransitionList.SelectedIndex = 0;
            ShowTransition();
        }

        /// <summary>Sets the name, with a number added to the end if it's taken.</summary>
        private void SetFreeName(TransitionConfig transition, string name)
        {
            transition.Name = name;
            for (int n = 2; !IsNameFree(transition.Name, transition); n++)
                transition.Name = $"{name} {n}";
        }

        /// <summary>Adds a transition after the selected one.</summary>
        private void Add(TransitionConfig transition, string name)
        {
            transition.Id = Guid.NewGuid().ToString("N");
            SetFreeName(transition, name);
            Originals[transition] = Copy(transition);
            Items.Insert(TransitionList.SelectedIndex + 1, transition);
            TransitionList.SelectedItem = transition;
            TransitionList.ScrollIntoView(transition);
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            var index = TransitionList.SelectedIndex;
            if (index < 0)
                return;
            Items.RemoveAt(index);
            TransitionList.SelectedIndex = Math.Min(index, Items.Count - 1);
        }

        private bool IsNameFree(string name, TransitionConfig transition) =>
            !Items.Any(t =>
                t != transition && name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)
            );

        private void ShowTransition()
        {
            Editor.Visibility = Selected is null ? Visibility.Hidden : Visibility.Visible;
            DuplicateButton.IsEnabled = DeleteButton.IsEnabled = Selected is not null;
            PlayPreview();

            NameHost.Children.Clear();
            if (Selected is { } transition)
            {
                var field = new ValueField(
                    Translations.Get("TransitionEditor.Name"),
                    260,
                    () => transition.Name,
                    text =>
                    {
                        if (text.Length == 0 || text.Contains(',') || !IsNameFree(text, transition))
                            return false;
                        transition.Name = text;
                        return true;
                    }
                );
                field.Changed += TransitionList.Items.Refresh;
                field.Changed += UpdateEnabled;
                NameHost.Children.Add(field);
            }
            foreach (var type in Timelines.Keys)
                ShowTimeline(type);
            ShowTransitionAlternateDropdown();
            ShowLayer();
        }

        #endregion

        #region Layers

        private void LayerTabs_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            ShowLayer();

        private void LayerEnabled_Changed(object sender, RoutedEventArgs e)
        {
            if (
                Selected is not { } transition
                || LayerEnabled.IsChecked == true == (Layer is not null)
            )
                return;
            var key = (transition, SelectedLayer);
            if (Layer is { } layer)
            {
                DisabledLayers[key] = layer;
                Layer = null;
            }
            else
                Layer = DisabledLayers.GetValueOrDefault(key) ?? NewLayer(SelectedLayer);
            ShowTimeline(SelectedLayer);
            ShowLayer();
            PlayPreview();
        }

        private static LayerConfig NewLayer(LayerType type) =>
            new()
            {
                Easing = type == LayerType.Showing ? "linear" : "ease-in-out",
                Alternate = type == LayerType.Showing ? AlternateMode.Reverse : AlternateMode.None,
                Keyframes =
                [
                    type switch
                    {
                        LayerType.Incoming => new() { Opacity = 0 },
                        LayerType.Outgoing => new() { At = 100, Opacity = 0 },
                        _ => new() { At = 100, Scale = 110 },
                    },
                ],
            };

        private void ShowLayer()
        {
            if (Timelines is null)
                return;

            var showing = SelectedLayer == LayerType.Showing;
            TransitionTimelines.Visibility = showing ? Visibility.Collapsed : Visibility.Visible;
            TransitionAlternate.Visibility = TransitionTimelines.Visibility;
            ShowingTimelines.Visibility = showing ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (type, timeline) in Timelines)
                timeline.IsActive = type == SelectedLayer;
            IncomingName.IsChecked = TransitionTabLayer == LayerType.Incoming;
            OutgoingName.IsChecked = TransitionTabLayer == LayerType.Outgoing;
            LayerName.Text = Timeline.Label;
            LayerDot.Fill = Timeline.Foreground;
            UpdateRanges();

            LayerFields.Children.Clear();
            EasingHost.Child = null;
            EasingHost.Visibility = Visibility.Collapsed;
            var layer = Layer;
            LayerEnabled.IsChecked = layer is not null;
            LayerFields.Visibility = StepCard.Visibility = layer is null
                ? Visibility.Collapsed
                : Visibility.Visible;
            TimelineCard.Visibility = TimelineHelp.Visibility =
                showing && layer is null ? Visibility.Collapsed : Visibility.Visible;
            if (layer is null)
                return;

            DurationField = AddField(
                LayerFields,
                "Duration",
                110,
                () => ValueField.Format(layer.Duration),
                text =>
                {
                    if (!ValueField.TryParse(text, 0, MaxTime, out int? value))
                        return false;
                    layer.Duration = value;
                    return true;
                },
                placeholder: showing
                    ? Translations.Get("TransitionEditor.Duration.Auto")
                    : ValueField.Format(LayerConfig.DefaultDuration)
            );
            DelayField = AddField(
                LayerFields,
                "Delay",
                110,
                () => ValueField.Format(layer.Delay),
                text =>
                {
                    if (!ValueField.TryParse(text, 0, MaxTime, out int? value))
                        return false;
                    layer.Delay = value ?? 0;
                    return true;
                }
            );
            AddEasingDropdown(layer);
            if (showing)
                AddShowingAlternateDropdown(layer);
            if (SelectedLayer == LayerType.Outgoing && Selected is { } transition)
            {
                AddCheckBox("OnTop", transition.OutgoingOnTop, value =>
                    transition.OutgoingOnTop = value
                );
            }

            DurationField.Changed += UpdateRanges;
            DelayField.Changed += UpdateRanges;
            ShowStep();
        }

        private void SelectLayer(LayerType type)
        {
            if (type != LayerType.Showing)
                TransitionTabLayer = type;
            ShowLayer();
        }

        private void ShowTimeline(LayerType type)
        {
            var layer = GetLayer(type);
            layer?.Keyframes ??= [];
            Timelines[type].Show(layer?.Keyframes);
        }

        private void UpdateRanges()
        {
            LayerType[] types = [LayerType.Incoming, LayerType.Outgoing];
            var ranges = types.Select(GetLayer).Select(GetRange).ToArray();
            TimelineLength = Math.Max(MinTimelineLength, ranges.Max(r => r.Delay + r.Duration));
            if (TimelineLength == 0)
                TimelineLength = LayerConfig.DefaultDuration;
            for (int i = 0; i < types.Length; i++)
                Timelines[types[i]].SetRange(ranges[i].Delay, ranges[i].Duration, TimelineLength);

            var both = Selected is { Incoming: not null, Outgoing: not null };
            IncomingTimeline.JoinPlayhead(above: false, below: both);
            OutgoingTimeline.JoinPlayhead(above: both, below: false);

            var format = Translations.Get("TransitionEditor.Milliseconds");
            StartTime.Text = string.Format(format, 0);
            EndTime.Text = string.Format(format, TimelineLength);

            static (int Delay, int Duration) GetRange(LayerConfig? layer) =>
                layer is null
                    ? default
                    : (layer.Delay, layer.Duration ?? LayerConfig.DefaultDuration);
        }

        private void ChangeRange(int delay, int duration)
        {
            if (Layer is not { } layer)
                return;
            if (MinTimelineLength == 0)
                MinTimelineLength = TimelineLength;
            layer.Delay = Math.Min(delay, MaxTime);
            if (duration != (layer.Duration ?? LayerConfig.DefaultDuration))
                layer.Duration = Math.Min(duration, MaxTime);
            DurationField?.UpdateText();
            DelayField?.UpdateText();
            UpdateRanges();
            UpdatePreview();
        }

        private void UpdatePlayheads()
        {
            ShowingTimeline.SetProgress(Preview.ShowingProgress, Preview.PreviousShowingProgress);
            var progress = Math.Min(1, Preview.TransitionTime / TimelineLength);
            IncomingTimeline.SetProgress(progress);
            OutgoingTimeline.SetProgress(progress);
        }

        #endregion

        #region Steps

        /// <summary>A value that a step can change.</summary>
        private sealed record StepValue(
            string TranslationKey,
            float Default,
            float Min,
            float Max,
            string Unit,
            Func<KeyframeConfig, float?> Get,
            Action<KeyframeConfig, float?> Set
        )
        {
            public bool LimitToRange { get; init; }

            /// <summary>What it's relative to (null if there isn't a choice).</summary>
            public Func<KeyframeConfig, LengthUnit>? GetUnit { get; init; }
            public Action<KeyframeConfig, LengthUnit>? SetUnit { get; init; }

            public CropSides? Crop { get; init; }

            public bool IsUsed(KeyframeConfig step) =>
                Get(step) is not null || Crop?.GetEnd(step) is not null;

            public void Add(KeyframeConfig step)
            {
                Set(step, Default);
                Crop?.SetEnd(step, Default);
            }

            public void Remove(KeyframeConfig step)
            {
                Set(step, null);
                Crop?.SetEnd(step, null);
                SetUnit?.Invoke(step, default);
            }
        }

        /// <param name="StartKey">Name of the left/top side's text in the language file.</param>
        /// <param name="EndKey">Same but for the right/bottom.</param>
        private sealed record CropSides(
            string StartKey,
            string EndKey,
            Func<KeyframeConfig, float?> GetEnd,
            Action<KeyframeConfig, float?> SetEnd
        );

        private static readonly StepValue[] StepValues =
        [
            new("Opacity", 100, 0, 100, "%", k => k.Opacity, (k, v) => k.Opacity = v)
            {
                LimitToRange = true,
            },
            new("X", 0, -100, 100, "%", k => k.X, (k, v) => k.X = v)
            {
                GetUnit = k => k.XUnit,
                SetUnit = (k, u) => k.XUnit = u,
            },
            new("Y", 0, -100, 100, "%", k => k.Y, (k, v) => k.Y = v)
            {
                GetUnit = k => k.YUnit,
                SetUnit = (k, u) => k.YUnit = u,
            },
            new("Scale", 100, 0, 200, "%", k => k.Scale, (k, v) => k.Scale = v),
            new("ScaleX", 100, -200, 200, "%", k => k.ScaleX, (k, v) => k.ScaleX = v),
            new("ScaleY", 100, -200, 200, "%", k => k.ScaleY, (k, v) => k.ScaleY = v),
            new("Rotate", 0, -180, 180, "°", k => k.Rotate, (k, v) => k.Rotate = v),
            new("CropX", 0, 0, 100, "%", k => k.CropLeft, (k, v) => k.CropLeft = v)
            {
                GetUnit = k => k.CropXUnit,
                SetUnit = (k, u) => k.CropXUnit = u,
                Crop = new("CropLeft", "CropRight", k => k.CropRight, (k, v) => k.CropRight = v),
            },
            new("CropY", 0, 0, 100, "%", k => k.CropTop, (k, v) => k.CropTop = v)
            {
                GetUnit = k => k.CropYUnit,
                SetUnit = (k, u) => k.CropYUnit = u,
                Crop = new("CropTop", "CropBottom", k => k.CropBottom, (k, v) => k.CropBottom = v),
            },
        ];

        /// <summary>Called after the transition has been changed.</summary>
        private void UpdatePreview()
        {
            Preview.Update(Selected);
            UpdateEnabled();
        }

        /// <summary>Same as UpdatePreview, but starts it again.</summary>
        private void PlayPreview()
        {
            Preview.Play(Selected);
            UpdateEnabled();
        }

        private void UpdateEnabled()
        {
            if (Selected is not { } transition)
                return;

            UndoChangesButton.IsEnabled = IsChanged(transition, Originals[transition]);

            // Only presets can be reset
            var preset = Presets.GetValueOrDefault(transition.Id);
            ResetPresetButton.Visibility = preset is null
                ? Visibility.Collapsed
                : Visibility.Visible;
            ResetPresetButton.IsEnabled = preset is not null && IsChanged(transition, preset);

            // Enable alternate dropdown for transition if it uses values that can be mirrored (movement, rotation and cropping)
            TransitionAlternate.IsEnabled = new[] { transition.Incoming, transition.Outgoing }
                .SelectMany(layer => layer?.Keyframes ?? [])
                .Any(k =>
                    new[]
                    {
                        k.X,
                        k.Y,
                        k.Rotate,
                        k.CropLeft,
                        k.CropRight,
                        k.CropTop,
                        k.CropBottom,
                    }.Any(value => (value ?? 0) != 0)
                );
            // Enable alternate dropdown for "showing" layer if it has any step values (since it can be set to reverse)
            ShowingAlternate?.IsEnabled =
                transition.Showing?.Keyframes?.Any(k => StepValues.Any(v => v.IsUsed(k))) == true;
        }

        private void ShowSteps(LayerConfig layer, KeyframeConfig? selected = null)
        {
            Timeline.Show(layer.Keyframes, selected);
            ShowStep();
        }

        private void AddStep(float at)
        {
            if (Layer is not { } layer)
                return;
            var step = layer.Keyframes.Find(k => k.At == at);
            if (step is null)
            {
                step = new KeyframeConfig { At = at };
                layer.Keyframes.Add(step);
            }
            ShowSteps(layer, step);
            UpdatePreview();
        }

        private void DeleteStep()
        {
            if (Layer is not { } layer)
                return;
            layer.Keyframes.Remove(Timeline.Selected);
            ShowSteps(layer);
            UpdatePreview();
        }

        private void DeleteStep_Click(object sender, RoutedEventArgs e) => DeleteStep();

        private void ShowStep()
        {
            StepFields.Children.Clear();
            if (Layer is not { } layer)
                return;
            StepName.Text = Timeline.SelectedName;
            var step = Timeline.Selected;
            var values = StepValues.Where(v => v.IsUsed(step)).ToList();
            foreach (var value in values)
            {
                if (value.Crop is { } crop)
                    AddStepCrop(step, value, crop);
                else
                    AddStepNumber(step, value);
            }

            var isStep = layer.Keyframes.Contains(step);
            StepText.Text = Translations.Get(
                isStep ? "TransitionEditor.Steps.Empty" : "TransitionEditor.Steps.Normal"
            );
            StepText.Visibility =
                StepFields.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DeleteStepButton.Visibility = isStep ? Visibility.Visible : Visibility.Collapsed;
            AddValueButton.IsEnabled = values.Count < StepValues.Length;
        }

        private void AddValue_Click(object sender, RoutedEventArgs e)
        {
            var step = Timeline.Selected;
            var menu = new System.Windows.Controls.ContextMenu
            {
                PlacementTarget = AddValueButton,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            };
            foreach (var value in StepValues.Where(v => !v.IsUsed(step)))
            {
                var item = new MenuItem
                {
                    Header = Translations.Get($"TransitionEditor.{value.TranslationKey}"),
                };
                item.Click += (s, e) =>
                {
                    if (Layer is not { } layer)
                        return;
                    value.Add(step);
                    if (!layer.Keyframes.Contains(step))
                        layer.Keyframes.Add(step);
                    ShowSteps(layer, step);
                    UpdatePreview();
                };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        private void AddStepNumber(KeyframeConfig step, StepValue value)
        {
            var name = Translations.Get($"TransitionEditor.{value.TranslationKey}");
            var field = CreateStepField(
                name,
                value.Unit,
                () => value.Get(step),
                number =>
                {
                    if (value.LimitToRange && (number < value.Min || number > value.Max))
                        return false;
                    value.Set(step, number);
                    return true;
                }
            );

            var slider = new Slider
            {
                Minimum = value.Min,
                Maximum = value.Max,
                Value = value.Get(step) ?? value.Default,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                LargeChange = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0),
            };
            System.Windows.Automation.AutomationProperties.SetName(slider, name);
            var updating = false;
            slider.ValueChanged += (s, e) =>
            {
                if (!updating)
                    field.SetText(ValueField.Format((float)slider.Value));
            };
            field.Changed += () =>
            {
                updating = true;
                slider.Value = value.Get(step) ?? value.Default;
                updating = false;
                UpdatePreview();
            };

            AddStepRow(step, value, slider, field);
        }

        /// <summary>Same as AddStepNumber but with an input for each side.</summary>
        private void AddStepCrop(KeyframeConfig step, StepValue value, CropSides crop)
        {
            var startName = Translations.Get($"TransitionEditor.{crop.StartKey}");
            var endName = Translations.Get($"TransitionEditor.{crop.EndKey}");
            var start = CreateSide(startName, value.Get, value.Set, crop.GetEnd);
            var end = CreateSide(endName, crop.GetEnd, crop.SetEnd, value.Get);

            var slider = new CropSlider(startName, endName)
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0),
            };
            slider.Changed += () =>
            {
                var (startValue, endValue) = (slider.Start, slider.End);
                start.SetText(ValueField.Format(startValue));
                end.SetText(ValueField.Format(endValue));
            };
            UpdateSlider();
            start.Changed += OnChanged;
            end.Changed += OnChanged;

            AddStepRow(step, value, slider, end, start);

            ValueField CreateSide(
                string name,
                Func<KeyframeConfig, float?> get,
                Action<KeyframeConfig, float?> set,
                Func<KeyframeConfig, float?> getOther
            ) =>
                CreateStepField(
                    name,
                    value.Unit,
                    () => get(step) ?? 0,
                    number =>
                    {
                        if (number < 0 || number > 100 - (getOther(step) ?? 0))
                            return false;
                        set(step, number);
                        return true;
                    }
                );

            void UpdateSlider() => slider.Set(value.Get(step) ?? 0, crop.GetEnd(step) ?? 0);

            void OnChanged()
            {
                UpdateSlider();
                UpdatePreview();
            }
        }

        private static ValueField CreateStepField(
            string name,
            string unit,
            Func<float?> get,
            Func<float, bool> trySet
        ) =>
            new(
                name,
                76,
                () => ValueField.Format(get()),
                text =>
                    ValueField.TryParse(text, -10000, 10000, out float? number)
                    && number is float n
                    && trySet(n),
                showLabel: false,
                suffix: unit
            )
            {
                Margin = default,
                VerticalAlignment = VerticalAlignment.Center,
            };

        /// <summary>Switches between percent of the image and percent of the screen.</summary>
        private Button CreateUnitButton(KeyframeConfig step, StepValue value)
        {
            var icon = new TextBlock { Style = (Style)FindResource("Glyph") };
            var button = new Button
            {
                Content = icon,
                Style = (Style)FindResource("SubtleButton"),
                Padding = new Thickness(0),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            button.Click += (s, e) =>
            {
                value.SetUnit?.Invoke(
                    step,
                    value.GetUnit?.Invoke(step) == LengthUnit.Screen
                        ? LengthUnit.Image
                        : LengthUnit.Screen
                );
                Update();
                UpdatePreview();
            };
            Update();
            return button;

            void Update()
            {
                var unit = value.GetUnit?.Invoke(step) ?? LengthUnit.Image;
                icon.Text = unit == LengthUnit.Screen ? "\uE7F4" : "\uE91B";
                var text = Translations.Get($"TransitionEditor.Unit.{unit}");
                button.ToolTip = text;
                System.Windows.Automation.AutomationProperties.SetName(button, text);
            }
        }

        private void AddStepRow(
            KeyframeConfig step,
            StepValue value,
            FrameworkElement slider,
            ValueField field,
            ValueField? startField = null
        )
        {
            var name = Translations.Get($"TransitionEditor.{value.TranslationKey}");
            var row = new Grid { MinHeight = 36, Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "Label" }
            );
            row.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 2; i++)
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new DockPanel();
            if (value.GetUnit is not null)
            {
                var unitButton = CreateUnitButton(step, value);
                DockPanel.SetDock(unitButton, Dock.Right);
                label.Children.Add(unitButton);
            }
            label.Children.Add(
                new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }
            );
            Add(0, label);
            var content = new DockPanel();
            if (startField is not null)
            {
                startField.Margin = new Thickness(12, 0, 0, 0);
                content.Children.Add(startField);
            }
            content.Children.Add(slider);
            Add(1, content);
            Add(2, field);

            var removeText = string.Format(Translations.Get("TransitionEditor.RemoveValue"), name);
            var removeButton = new Button
            {
                Content = new TextBlock { Text = "\uE711", Style = (Style)FindResource("Glyph") },
                Style = (Style)FindResource("SubtleButton"),
                ToolTip = removeText,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0),
            };
            System.Windows.Automation.AutomationProperties.SetName(removeButton, removeText);
            removeButton.Click += (s, e) =>
            {
                value.Remove(step);
                ShowStep();
                UpdatePreview();
            };
            Add(3, removeButton);
            StepFields.Children.Add(row);

            void Add(int column, UIElement element)
            {
                Grid.SetColumn(element, column);
                row.Children.Add(element);
            }
        }

        #endregion

        #region Fields

        private ValueField AddField(
            Panel panel,
            string translationKey,
            double width,
            Func<string> getText,
            Func<string, bool> trySetText,
            string? placeholder = null
        )
        {
            var field = new ValueField(
                Translations.Get($"TransitionEditor.{translationKey}"),
                width,
                getText,
                trySetText,
                placeholder: placeholder
            );
            field.Changed += PlayPreview;
            panel.Children.Add(field);
            return field;
        }

        /// <summary>Creates a dropdown for what to do for every other image.</summary>
        private static ComboBox CreateAlternate(
            IEnumerable<AlternateMode> modes,
            AlternateMode selected,
            Action<AlternateMode> set
        )
        {
            var dropdown = new ComboBox
            {
                Width = 150,
                ToolTip = Translations.Get("TransitionEditor.Alternate.ToolTip"),
            };
            ToolTipService.SetShowOnDisabled(dropdown, true);
            System.Windows.Automation.AutomationProperties.SetName(
                dropdown,
                Translations.Get("TransitionEditor.Alternate")
            );
            foreach (var mode in modes)
                dropdown.Items.Add(
                    new ComboBoxItem
                    {
                        Content = Translations.Get($"TransitionEditor.Alternate.{mode}"),
                        Tag = mode,
                        IsSelected = mode == selected,
                    }
                );
            dropdown.SelectionChanged += (s, e) =>
                set((AlternateMode)((ComboBoxItem)dropdown.SelectedItem).Tag);
            return dropdown;
        }

        private void AddShowingAlternateDropdown(LayerConfig layer)
        {
            var dropdown = CreateAlternate(Enum.GetValues<AlternateMode>(), layer.Alternate, mode =>
            {
                layer.Alternate = mode;
                PlayPreview();
            });
            ShowingAlternate = AddDropdown("Alternate", dropdown);
            UpdateEnabled();
        }

        /// <summary>Adds a dropdown to the layer's fields with a label above it.</summary>
        private StackPanel AddDropdown(
            string translationKey,
            ComboBox dropdown,
            UIElement? button = null
        )
        {
            dropdown.Margin = new Thickness(1);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { dropdown },
            };
            if (button is not null)
                row.Children.Add(button);
            var panel = new StackPanel
            {
                Margin = new Thickness(0, 0, 8, 8),
                Children =
                {
                    new TextBlock
                    {
                        Text = Translations.Get($"TransitionEditor.{translationKey}"),
                        Style = (Style)FindResource("FieldLabel"),
                        Margin = new Thickness(2, 0, 0, 2),
                    },
                    row,
                },
            };
            LayerFields.Children.Add(panel);
            return panel;
        }

        private void AddEasingDropdown(LayerConfig layer)
        {
            const string custom = "cubic-bezier";
            var dropdown = new ComboBox
            {
                Width = 150,
                ItemsSource = new List<string>([.. Easing.PresetNames, custom]),
                ToolTip = Translations.Get("TransitionEditor.Easing.ToolTip"),
            };
            System.Windows.Automation.AutomationProperties.SetName(
                dropdown,
                Translations.Get("TransitionEditor.Easing")
            );

            var easing = Easing.Parse(layer.Easing) is null ? Easing.DefaultName : layer.Easing;
            var preset = Easing.PresetNames.FirstOrDefault(name =>
                name.Equals(easing?.Trim(), StringComparison.OrdinalIgnoreCase)
            );
            dropdown.SelectedItem = preset ?? custom;

            var editText = Translations.Get("TransitionEditor.Easing.Edit");
            var button = new ToggleButton
            {
                Content = "\uE70F",
                FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"),
                ToolTip = editText,
                Margin = new Thickness(4, 1, 1, 1),
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, editText);
            UpdateEditor();
            button.Checked += OnToggled;
            button.Unchecked += OnToggled;

            dropdown.SelectionChanged += (s, e) =>
            {
                var name = (string)dropdown.SelectedItem;
                if (name == custom)
                {
                    layer.Easing = (Easing.Parse(layer.Easing) ?? Easing.Default).ToString();
                    ShowEasingCurve = true;
                }
                else
                    layer.Easing = name;
                UpdateEditor();
                PlayPreview();
            };
            AddDropdown("Easing", dropdown, button);

            bool IsCustom() => (string)dropdown.SelectedItem == custom;

            void OnToggled(object sender, RoutedEventArgs e)
            {
                var show = button.IsChecked == true;
                if (!IsCustom())
                {
                    // Switch to cubic-bezier
                    if (show)
                        dropdown.SelectedItem = custom;
                }
                else if (show != ShowEasingCurve)
                {
                    ShowEasingCurve = show;
                    // Switch back to the preset if the curve wasn't changed
                    if (!show && Easing.FindPreset(Easing.Parse(layer.Easing)) is { } unchanged)
                        dropdown.SelectedItem = unchanged;
                    else
                        UpdateEditor();
                }
            }

            void UpdateEditor()
            {
                var show = IsCustom() && ShowEasingCurve;
                button.IsChecked = show;
                EasingHost.Child = show ? CreateEasingEditor(layer) : null;
                EasingHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private EasingEditor CreateEasingEditor(LayerConfig layer)
        {
            var editor = new EasingEditor(
                Easing.Parse(layer.Easing) ?? Easing.Default,
                Timeline.Foreground
            );
            editor.Changed += () =>
            {
                layer.Easing = editor.Curve.ToString();
                UpdatePreview();
            };
            return editor;
        }

        private void ShowTransitionAlternateDropdown()
        {
            AlternateHost.Child = Selected is not { } transition
                ? null
                : CreateAlternate(
                    Enum.GetValues<AlternateMode>().Where(m => m != AlternateMode.Reverse),
                    transition.Alternate,
                    mode =>
                    {
                        transition.Alternate = mode;
                        PlayPreview();
                    }
                );
        }

        private void AddCheckBox(string key, bool isChecked, Action<bool> set)
        {
            var checkBox = new CheckBox
            {
                Content = Translations.Get($"TransitionEditor.{key}"),
                ToolTip = Translations.Get($"TransitionEditor.{key}.ToolTip"),
                IsChecked = isChecked,
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(4, 0, 8, 10),
            };
            checkBox.Checked += OnChanged;
            checkBox.Unchecked += OnChanged;
            LayerFields.Children.Add(checkBox);

            void OnChanged(object sender, RoutedEventArgs e)
            {
                set(checkBox.IsChecked == true);
                PlayPreview();
            }
        }

        #endregion
    }
}
