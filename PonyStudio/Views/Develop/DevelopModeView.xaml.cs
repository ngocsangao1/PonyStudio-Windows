using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PonyStudio.Models;
using PonyStudio.Services;
using PonyStudio.State;

namespace PonyStudio.Views.Develop;

public partial class DevelopModeView : UserControl
{
    private bool _suppressUiEvents;

    private static readonly (string Name, Color Swatch)[] ChannelInfo =
    {
        ("Red", Color.FromRgb(239, 68, 68)),
        ("Orange", Color.FromRgb(249, 115, 22)),
        ("Yellow", Color.FromRgb(234, 179, 8)),
        ("Green", Color.FromRgb(34, 197, 94)),
        ("Aqua", Color.FromRgb(6, 182, 212)),
        ("Blue", Color.FromRgb(59, 130, 246)),
        ("Purple", Color.FromRgb(168, 85, 247)),
        ("Magenta", Color.FromRgb(236, 72, 153))
    };

    public DevelopModeView()
    {
        InitializeComponent();

        CropOverlay.CropChanged += (l, t, r, b) =>
        {
            if (State == null || _suppressUiEvents) return;
            State.DevelopDraftRecipe.CropLeft = l;
            State.DevelopDraftRecipe.CropTop = t;
            State.DevelopDraftRecipe.CropRight = r;
            State.DevelopDraftRecipe.CropBottom = b;
            SyncSlidersFromRecipe();
            State.NotifyDevelopRecipeEdited();
        };

        CropOverlay.StraightenDeltaRequested += delta =>
        {
            if (State == null) return;
            State.DevelopDraftRecipe.StraightenAngle = Math.Clamp(State.DevelopDraftRecipe.StraightenAngle + delta, -45, 45);
            SyncSlidersFromRecipe();
            State.NotifyDevelopRecipeEdited();
        };

        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is AppState oldSt)
            {
                oldSt.DevelopRecipeChanged -= SyncSlidersFromRecipe;
                oldSt.PropertyChanged -= OnStatePropertyChanged;
            }
            if (e.NewValue is AppState st)
            {
                st.DevelopRecipeChanged += SyncSlidersFromRecipe;
                st.PropertyChanged += OnStatePropertyChanged;
                SyncSlidersFromRecipe();
                UpdateDisplayedPreviewImage();
                RebuildColorEQSliders();
            }
        };
    }

    private AppState? State => DataContext as AppState;

    private void OnStatePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppState.DevelopPreviewImage) or nameof(AppState.DevelopOriginalImage) or nameof(AppState.DevelopShowOriginal))
        {
            UpdateDisplayedPreviewImage();
        }
        else if (e.PropertyName == nameof(AppState.DevelopCropMode))
        {
            UpdateCropOverlayVisibility();
        }
        else if (e.PropertyName == nameof(AppState.DevelopWBPickerMode))
        {
            UpdateEyedropperVisuals();
        }
    }

    private void UpdateDisplayedPreviewImage()
    {
        if (State == null) return;
        PreviewImage.Source = State.DevelopShowOriginal ? State.DevelopOriginalImage : State.DevelopPreviewImage;
        UpdateCropOverlayVisibility();
    }

    private void UpdateCropOverlayVisibility()
    {
        if (State == null) return;
        bool active = State.DevelopCropMode && !State.DevelopShowOriginal;
        CropOverlay.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        LiveStraightenRotate.Angle = active ? State.DevelopDraftRecipe.StraightenAngle : 0;
        BtnToggleCrop.Content = State.DevelopCropMode ? "Xong Crop ✓" : "Bật khung Crop";
        BtnToggleCrop.Style = (Style)FindResource(State.DevelopCropMode ? "AccentButtonStyle" : "DarkButtonStyle");
        if (active)
        {
            var r = State.DevelopDraftRecipe;
            CropOverlay.SetCrop(r.CropLeft, r.CropTop, r.CropRight, r.CropBottom);
        }
    }

    private void UpdateEyedropperVisuals()
    {
        if (State == null) return;
        BtnEyedropper.Style = (Style)FindResource(State.DevelopWBPickerMode ? "AccentButtonStyle" : "DarkButtonStyle");
        PreviewImage.Cursor = State.DevelopWBPickerMode ? Cursors.Cross : Cursors.Arrow;
        if (!State.DevelopWBPickerMode) WbLoupe.Visibility = Visibility.Collapsed;
    }

    private void SyncSlidersFromRecipe()
    {
        if (State == null) return;
        _suppressUiEvents = true;
        var r = State.DevelopDraftRecipe;

        SldStraighten.Value = r.StraightenAngle;
        TxtStraightenVal.Text = $"{r.StraightenAngle:0.0}°";
        LiveStraightenRotate.Angle = State.DevelopCropMode ? r.StraightenAngle : 0;

        SldCropL.Value = r.CropLeft;
        SldCropR.Value = r.CropRight;
        SldCropT.Value = r.CropTop;
        SldCropB.Value = r.CropBottom;
        CropOverlay.SetCrop(r.CropLeft, r.CropTop, r.CropRight, r.CropBottom);

        SldPerspV.Value = r.PerspectiveVertical;
        SldPerspH.Value = r.PerspectiveHorizontal;
        SldPerspVS.Value = r.PerspectiveVerticalShear;
        SldPerspHS.Value = r.PerspectiveHorizontalShear;

        SldWbTemp.Value = r.WbTemperature;
        TxtWbTemp.Text = $"{r.WbTemperature:+0;-0;0}";
        SldWbTint.Value = r.WbTint;
        TxtWbTint.Text = $"{r.WbTint:+0;-0;0}";
        SldWbStr.Value = r.WbStrength;
        TxtWbStr.Text = $"{r.WbStrength:0}%";

        var matchedPreset = WhiteBalancePresetHelper.Matching(r.WbTemperature, r.WbTint).ToString();
        foreach (ComboBoxItem item in CmbWbPreset.Items)
        {
            if (item.Tag as string == matchedPreset)
            {
                CmbWbPreset.SelectedItem = item;
                break;
            }
        }

        SldExposure.Value = r.Exposure;
        TxtExposure.Text = $"{r.Exposure:+0.00;-0.00;0.00}";
        SldHiRec.Value = r.HighlightRecovery;
        TxtHiRec.Text = $"{r.HighlightRecovery:0}";
        SldBright.Value = r.Brightness;
        TxtBright.Text = $"{r.Brightness:+0.00;-0.00;0.00}";
        SldContrast.Value = r.Contrast;
        TxtContrast.Text = $"{r.Contrast:0.00}";
        SldShadows.Value = r.Shadows;
        TxtShadows.Text = $"{r.Shadows:+0.00;-0.00;0.00}";
        SldHighlights.Value = r.Highlights;
        TxtHighlights.Text = $"{r.Highlights:+0.00;-0.00;0.00}";

        _suppressUiEvents = false;
        RebuildColorEQSliders();
    }

    private void RebuildColorEQSliders()
    {
        if (State == null) return;
        ColorEQSlidersHost.Children.Clear();
        var eq = State.DevelopDraftRecipe.ColorEQ;
        eq.EnsureLength();

        var tab = State.DevelopColorEQTab;
        BtnEqSat.Style = (Style)FindResource(tab == ColorEQTab.Saturation ? "AccentButtonStyle" : "DarkButtonStyle");
        BtnEqBri.Style = (Style)FindResource(tab == ColorEQTab.Brightness ? "AccentButtonStyle" : "DarkButtonStyle");
        BtnEqHue.Style = (Style)FindResource(tab == ColorEQTab.Hue ? "AccentButtonStyle" : "DarkButtonStyle");
        BtnEqCon.Style = (Style)FindResource(tab == ColorEQTab.Contrast ? "AccentButtonStyle" : "DarkButtonStyle");

        double[] values = tab switch
        {
            ColorEQTab.Saturation => eq.Saturation,
            ColorEQTab.Brightness => eq.Brightness,
            ColorEQTab.Hue => eq.Hue,
            ColorEQTab.Contrast => eq.Contrast,
            _ => eq.Saturation
        };

        for (int i = 0; i < 8; i++)
        {
            int idx = i;
            var (name, swatch) = ChannelInfo[i];

            var header = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            var valLabel = new TextBlock
            {
                Text = $"{values[idx]:+0;-0;0}",
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                FontSize = 10.5
            };
            DockPanel.SetDock(valLabel, Dock.Right);
            header.Children.Add(valLabel);

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, Cursor = Cursors.Hand };
            titleStack.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(swatch),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = name,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
                FontSize = 11
            });

            var slider = new Slider
            {
                Minimum = -100,
                Maximum = 100,
                Value = values[idx],
                Margin = new Thickness(0, 0, 0, 3)
            };
            slider.PreviewMouseWheel += BlockSliderWheel;
            slider.ValueChanged += (_, _) =>
            {
                if (_suppressUiEvents || State == null) return;
                values[idx] = Math.Round(slider.Value);
                valLabel.Text = $"{values[idx]:+0;-0;0}";
                State.NotifyDevelopRecipeEdited();
            };

            titleStack.MouseLeftButtonDown += (_, args) =>
            {
                if (args.ClickCount == 2)
                {
                    slider.Value = 0;
                }
            };

            header.Children.Add(titleStack);
            ColorEQSlidersHost.Children.Add(header);
            ColorEQSlidersHost.Children.Add(slider);

            if (tab == ColorEQTab.Contrast)
            {
                var balSlider = new Slider
                {
                    Minimum = -100,
                    Maximum = 100,
                    Value = eq.Balance[idx],
                    ToolTip = $"{name} Balance",
                    Margin = new Thickness(12, 0, 0, 4)
                };
                balSlider.PreviewMouseWheel += BlockSliderWheel;
                balSlider.ValueChanged += (_, _) =>
                {
                    if (_suppressUiEvents || State == null) return;
                    eq.Balance[idx] = Math.Round(balSlider.Value);
                    State.NotifyDevelopRecipeEdited();
                };
                ColorEQSlidersHost.Children.Add(balSlider);
            }
        }
    }

    // Prevent accidental scroll-wheel changes on sidebar sliders
    private void BlockSliderWheel(object sender, MouseWheelEventArgs e) => e.Handled = false;
    private void SidebarScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer sv)
        {
            sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta / 2.5);
            e.Handled = true;
        }
    }

    // Geometry handlers
    private void RotateLeft_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.RotationQuarterTurns = (State.DevelopDraftRecipe.RotationQuarterTurns + 3) % 4;
        State.NotifyDevelopRecipeEdited();
    }

    private void RotateRight_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.RotationQuarterTurns = (State.DevelopDraftRecipe.RotationQuarterTurns + 1) % 4;
        State.NotifyDevelopRecipeEdited();
    }

    private void FlipH_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.FlipHorizontal = !State.DevelopDraftRecipe.FlipHorizontal;
        State.NotifyDevelopRecipeEdited();
    }

    private void FlipV_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.FlipVertical = !State.DevelopDraftRecipe.FlipVertical;
        State.NotifyDevelopRecipeEdited();
    }

    private void Straighten_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || State == null) return;
        State.DevelopDraftRecipe.StraightenAngle = Math.Round(SldStraighten.Value, 1);
        TxtStraightenVal.Text = $"{State.DevelopDraftRecipe.StraightenAngle:0.0}°";
        LiveStraightenRotate.Angle = State.DevelopCropMode ? State.DevelopDraftRecipe.StraightenAngle : 0;
        State.NotifyDevelopRecipeEdited();
    }

    private void ResetStraighten_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) SldStraighten.Value = 0;
    }

    private void ToggleCrop_Click(object sender, RoutedEventArgs e)
    {
        if (State != null) State.DevelopCropMode = !State.DevelopCropMode;
    }

    private void ResetCrop_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.ResetCrop();
        CropOverlay.AspectRatioLock = null;
        State.NotifyDevelopRecipeEdited();
    }

    private void Aspect_Click(object sender, RoutedEventArgs e)
    {
        if (State == null || sender is not FrameworkElement fe || fe.Tag is not string tag) return;
        State.DevelopCropMode = true;
        CropOverlay.AspectRatioLock = tag switch
        {
            "4:3" => 4.0 / 3.0,
            "3:2" => 3.0 / 2.0,
            "1:1" => 1.0,
            "16:9" => 16.0 / 9.0,
            _ => null
        };
    }

    private void CropSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || State == null) return;
        State.DevelopDraftRecipe.CropLeft = SldCropL.Value;
        State.DevelopDraftRecipe.CropRight = SldCropR.Value;
        State.DevelopDraftRecipe.CropTop = SldCropT.Value;
        State.DevelopDraftRecipe.CropBottom = SldCropB.Value;
        CropOverlay.SetCrop(SldCropL.Value, SldCropT.Value, SldCropR.Value, SldCropB.Value);
        State.NotifyDevelopRecipeEdited();
    }

    private void Persp_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || State == null) return;
        State.DevelopDraftRecipe.PerspectiveVertical = SldPerspV.Value;
        State.DevelopDraftRecipe.PerspectiveHorizontal = SldPerspH.Value;
        State.DevelopDraftRecipe.PerspectiveVerticalShear = SldPerspVS.Value;
        State.DevelopDraftRecipe.PerspectiveHorizontalShear = SldPerspHS.Value;
        State.NotifyDevelopRecipeEdited();
    }

    private void ResetPerspective_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.ResetPerspective();
        State.NotifyDevelopRecipeEdited();
    }

    // White Balance & Eyedropper
    private void ToggleEyedropper_Click(object sender, RoutedEventArgs e)
    {
        if (State != null) State.DevelopWBPickerMode = !State.DevelopWBPickerMode;
    }

    private void WbPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents || State == null) return;
        if (CmbWbPreset.SelectedItem is ComboBoxItem item && item.Tag is string tag &&
            Enum.TryParse<WhiteBalancePreset>(tag, out var preset))
        {
            var vals = preset.Values();
            if (vals.HasValue)
            {
                State.DevelopDraftRecipe.WbTemperature = vals.Value.Temperature;
                State.DevelopDraftRecipe.WbTint = vals.Value.Tint;
                State.NotifyDevelopRecipeEdited();
            }
        }
    }

    private void Wb_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || State == null) return;
        State.DevelopDraftRecipe.WbTemperature = Math.Round(SldWbTemp.Value);
        State.DevelopDraftRecipe.WbTint = Math.Round(SldWbTint.Value);
        State.DevelopDraftRecipe.WbStrength = Math.Round(SldWbStr.Value);
        TxtWbTemp.Text = $"{State.DevelopDraftRecipe.WbTemperature:+0;-0;0}";
        TxtWbTint.Text = $"{State.DevelopDraftRecipe.WbTint:+0;-0;0}";
        TxtWbStr.Text = $"{State.DevelopDraftRecipe.WbStrength:0}%";
        State.NotifyDevelopRecipeEdited();
    }

    private void ResetWB_Click(object sender, RoutedEventArgs e) { State?.DevelopDraftRecipe.ResetWhiteBalance(); State?.NotifyDevelopRecipeEdited(); }
    private void ResetWbTemp_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldWbTemp.Value = 0; }
    private void ResetWbTint_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldWbTint.Value = 0; }
    private void ResetWbStr_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldWbStr.Value = 100; }

    private void PreviewImage_MouseMove(object sender, MouseEventArgs e)
    {
        if (State == null || !State.DevelopWBPickerMode || PreviewImage.ActualWidth <= 1 || PreviewImage.ActualHeight <= 1)
        {
            WbLoupe.Visibility = Visibility.Collapsed;
            return;
        }

        var pt = e.GetPosition(PreviewImage);
        double u = Math.Clamp(pt.X / PreviewImage.ActualWidth, 0, 1);
        double v = Math.Clamp(pt.Y / PreviewImage.ActualHeight, 0, 1);
        var rgb = State.SampleWhiteBalanceColor(u, v);
        if (!rgb.HasValue) return;

        WbSwatch.Background = new SolidColorBrush(Color.FromRgb((byte)rgb.Value.R, (byte)rgb.Value.G, (byte)rgb.Value.B));
        WbRgbText.Text = $"R:{rgb.Value.R} G:{rgb.Value.G} B:{rgb.Value.B}";

        var stagePt = e.GetPosition(PreviewStage);
        Canvas.SetLeft(WbLoupe, Math.Min(PreviewStage.ActualWidth - 155, stagePt.X + 16));
        Canvas.SetTop(WbLoupe, Math.Max(8, stagePt.Y - 36));
        WbLoupe.Visibility = Visibility.Visible;
    }

    private void PreviewImage_MouseLeave(object sender, MouseEventArgs e) => WbLoupe.Visibility = Visibility.Collapsed;

    private void PreviewImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (State == null || !State.DevelopWBPickerMode || PreviewImage.ActualWidth <= 1 || PreviewImage.ActualHeight <= 1) return;
        var pt = e.GetPosition(PreviewImage);
        double u = Math.Clamp(pt.X / PreviewImage.ActualWidth, 0, 1);
        double v = Math.Clamp(pt.Y / PreviewImage.ActualHeight, 0, 1);
        State.ApplyWhiteBalanceEyedropper(u, v);
        e.Handled = true;
    }

    // Light sliders
    private void Light_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || State == null) return;
        var r = State.DevelopDraftRecipe;
        r.Exposure = Math.Round(SldExposure.Value, 2);
        r.HighlightRecovery = Math.Round(SldHiRec.Value);
        r.Brightness = Math.Round(SldBright.Value, 2);
        r.Contrast = Math.Round(SldContrast.Value, 2);
        r.Shadows = Math.Round(SldShadows.Value, 2);
        r.Highlights = Math.Round(SldHighlights.Value, 2);

        TxtExposure.Text = $"{r.Exposure:+0.00;-0.00;0.00}";
        TxtHiRec.Text = $"{r.HighlightRecovery:0}";
        TxtBright.Text = $"{r.Brightness:+0.00;-0.00;0.00}";
        TxtContrast.Text = $"{r.Contrast:0.00}";
        TxtShadows.Text = $"{r.Shadows:+0.00;-0.00;0.00}";
        TxtHighlights.Text = $"{r.Highlights:+0.00;-0.00;0.00}";
        State.NotifyDevelopRecipeEdited();
    }

    private void ResetLight_Click(object sender, RoutedEventArgs e) { State?.DevelopDraftRecipe.ResetLight(); State?.NotifyDevelopRecipeEdited(); }
    private void ResetExposure_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldExposure.Value = 0; }
    private void ResetHiRec_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldHiRec.Value = 0; }
    private void ResetBright_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldBright.Value = 0; }
    private void ResetContrast_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldContrast.Value = 1.0; }
    private void ResetShadows_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldShadows.Value = 0; }
    private void ResetHighlights_DoubleClick(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) SldHighlights.Value = 0; }

    // Color EQ
    private void ToggleColorEQ_Click(object sender, RoutedEventArgs e) { if (State != null) State.DevelopColorEQExpanded = !State.DevelopColorEQExpanded; }

    private void ColorEQTab_Click(object sender, RoutedEventArgs e)
    {
        if (State != null && sender is FrameworkElement fe && fe.Tag is string tag &&
            Enum.TryParse<ColorEQTab>(tag, out var tab))
        {
            State.DevelopColorEQTab = tab;
            RebuildColorEQSliders();
        }
    }

    private void ResetColorEQ_Click(object sender, RoutedEventArgs e)
    {
        if (State == null) return;
        State.DevelopDraftRecipe.ColorEQ.ResetAll();
        State.NotifyDevelopRecipeEdited();
    }

    // Bottom Actions & Filmstrip
    private void BackToManage_Click(object sender, RoutedEventArgs e) { if (State != null) State.ActiveMode = AppMode.Manage; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => State?.CancelDevelopSession();
    private async void Save_Click(object sender, RoutedEventArgs e) { if (State != null) await State.SaveDevelopChangesAsync(); }
    private void CopyRecipe_Click(object sender, RoutedEventArgs e) => State?.CopyCurrentRecipe();
    private async void PasteRecipe_Click(object sender, RoutedEventArgs e) { if (State != null) await State.PasteCopiedRecipeAsync(); }
    private async void RevertOriginal_Click(object sender, RoutedEventArgs e) { if (State != null) await State.RevertCurrentDevelopToOriginalAsync(); }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (State?.SelectedPhoto == null) return;
        var dlg = new SaveFileDialog
        {
            Title = "Xuất bản ảnh đã chỉnh sửa",
            FileName = Path.GetFileNameWithoutExtension(State.SelectedPhoto.FileName) + "_edited.jpg",
            Filter = "JPEG Image (*.jpg)|*.jpg|PNG Image (*.png)|*.png"
        };
        if (dlg.ShowDialog() == true)
        {
            var fmt = Path.GetExtension(dlg.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? ExportFormat.Png
                : ExportFormat.Jpeg;
            var src = State.SelectedPhoto.FullPath;
            var rec = State.DevelopDraftRecipe.Clone();
            bool ok = await Task.Run(() => ImageEditorEngine.Shared.Export(src, dlg.FileName, rec, fmt, 94));
            State.ShowToast(ok ? "Đã xuất bản ảnh thành công!" : "Lỗi khi xuất ảnh.");
        }
    }

    private void FilmstripItem_Click(object sender, MouseButtonEventArgs e)
    {
        if (State != null && sender is FrameworkElement fe && fe.DataContext is PhotoItem item)
        {
            State.ClickPhoto(item, false, false);
        }
    }
}
