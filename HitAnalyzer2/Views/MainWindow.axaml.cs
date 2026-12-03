using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.Styling;
using HitAnalyzer2.Models;
using HitAnalyzer2.ViewModels;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace HitAnalyzer2.Views
{
    public partial class MainWindow : Window
    {
        private static readonly Thickness PreviewMargin = new(12);
        private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
        private PixelSize? _previewPixelSize;
        private bool _stoppingCamera;
        private bool _cameraStopped;
        private bool _followHipConsole = true;
        private CameraSettingsViewModel? _cameraSettingsViewModel;
        private MainWindowViewModel? _previewViewModel;
        private Point? _zoomPointer;
        private (IPointer Pointer, Position Anchor, int OffsetX, int OffsetY)? _offsetDrag;

        public MainWindow()
        {
            InitializeComponent();
            App.ThemeChanged += UpdatePreviewTheme;
            CameraPreview.Margin = PreviewMargin;
            AudioTargetPreview.Margin = PreviewMargin;
            PreviewImage.PropertyChanged += OnPreviewImageChanged;
            CameraPreview.AddHandler(PointerMovedEvent, UpdateZoomPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
            CameraPreview.PointerPressed += StartOffsetDrag;
            CameraPreview.PointerMoved += UpdateOffsetDrag;
            CameraPreview.PointerReleased += (_, e) =>
            {
                if (_offsetDrag?.Pointer == e.Pointer)
                {
                    EndOffsetDrag();
                    UpdateWeaponOffsetCursor(e.GetPosition(PreviewImage));
                }
            };
            CameraPreview.PointerCaptureLost += (_, e) =>
            {
                if (_offsetDrag?.Pointer == e.Pointer)
                {
                    _offsetDrag = null;
                    CameraPreview.Cursor = null;
                }
            };
            CameraPreview.PointerExited += (_, _) =>
            {
                _zoomPointer = null;
                UpdateWeaponOffsetCursor(null);
                UpdateCalibrationZoom();
            };
            TargetSettings.ZoomSelector.SelectionChanged += (_, _) => UpdateCalibrationZoom();
            WeaponSettings.OffsetZoomSelector.SelectionChanged += (_, _) => UpdateWeaponOffsetZoom();
            TargetSettings.ResetCalibrationButton.Click += (_, _) => CalibrationOverlay.ResetToSquare();
            DataContextChanged += (_, _) =>
            {
                if (_cameraSettingsViewModel is { } previous)
                    previous.Calibration.CalibrationGeometryChanged -= InvalidateCalibrationOverlay;
                _cameraSettingsViewModel = (DataContext as MainWindowViewModel)?.CameraSettings;
                if (_cameraSettingsViewModel is { } current)
                    current.Calibration.CalibrationGeometryChanged += InvalidateCalibrationOverlay;
                SetPreviewViewModel(DataContext as MainWindowViewModel);
                UpdateCalibrationOverlay();
                UpdatePreviewTheme();
            };
            ScalingChanged += (_, _) => FitWindowToPreview();
            PositionChanged += (_, _) => UpdateMinimumWindowSize();
            PropertyChanged += (_, e) =>
            {
                if (e.Property == ActualThemeVariantProperty)
                    UpdatePreviewTheme();
                if (e.Property == WindowStateProperty && WindowState == WindowState.Normal)
                    FitWindowToPreview();
            };
            Opened += async (_, _) =>
            {
                UpdateMinimumWindowSize();
                if (DataContext is MainWindowViewModel viewModel)
                    await viewModel.RefreshCamerasAsync();
            };
            Closing += StopCameraBeforeClosing;
            Closed += (_, _) =>
            {
                App.ThemeChanged -= UpdatePreviewTheme;
                _previewViewModel?.AudioSettings.Dispose();
                SetPreviewViewModel(null);
                AudioPreview.IsVisible = false;
                UpdateAudioTargetPreview();
            };
            AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None)
                {
                    ShowHelp(this, e);
                    e.Handled = true;
                }
            }, RoutingStrategies.Tunnel);
        }

        private void UpdateMinimumWindowSize()
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            var frame = FrameSize ?? ClientSize;
            double frameWidth = Math.Max(0, frame.Width - ClientSize.Width);
            double frameHeight = Math.Max(0, frame.Height - ClientSize.Height);
            MinWidth = screen is null ? 850
                : Math.Min(850, Math.Max(1, screen.WorkingArea.Width / DesktopScaling - frameWidth));
            MinHeight = screen is null ? 600
                : Math.Min(600, Math.Max(1, screen.WorkingArea.Height / DesktopScaling - frameHeight));
        }

        private void ShowShootingSettings(object? sender, RoutedEventArgs e) => ShowSettings(ShootingSettings);

        private void UpdatePreviewTheme()
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.IsDarkTheme = ActualThemeVariant == ThemeVariant.Dark;
                UpdateAudioTargetPreview();
                if (viewModel.ShootingSettings.IsSessionComplete)
                    viewModel.RefreshSessionResults();
            }
        }

        private void ShowCameraSettings(object? sender, RoutedEventArgs e) => ShowSettings(CameraSettings);

        private void ShowAudioSettings(object? sender, RoutedEventArgs e) => ShowSettings(AudioSettings);

        private void OnAudioSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AudioSettingsViewModel.SelectedEffect))
                UpdateAudioTargetPreview();
        }

        private void SetPreviewViewModel(MainWindowViewModel? viewModel)
        {
            if (_previewViewModel is { } previous)
            {
                previous.AudioSettings.PropertyChanged -= OnAudioSettingsChanged;
                previous.RecordedHitsChanged -= OnRecordedHitsChanged;
            }

            _previewViewModel = viewModel;
            if (viewModel is not null)
            {
                viewModel.AudioSettings.PropertyChanged += OnAudioSettingsChanged;
                viewModel.RecordedHitsChanged += OnRecordedHitsChanged;
            }
        }

        private void OnRecordedHitsChanged() => Dispatcher.UIThread.Post(() =>
        {
            if (AudioPreview.IsVisible)
                UpdateAudioTargetPreview();
        }, DispatcherPriority.Background);

        private void UpdateAudioTargetPreview()
        {
            var previous = AudioTargetPreview.Source as Bitmap;
            AudioTargetPreview.Source = AudioPreview.IsVisible && DataContext is MainWindowViewModel viewModel
                ? viewModel.CreateAudioTargetPreview()
                : null;
            previous?.Dispose();
        }

        private void ShowDetectionSettings(object? sender, RoutedEventArgs e) => ShowSettings(DetectionSettings);

        private void ShowAppLink(object? sender, RoutedEventArgs e) => ShowSettings(AppLink);

        private void OnHipConsoleScrollChanged(object? sender, ScrollChangedEventArgs e)
        {
            if (sender is not ScrollViewer scroll || !scroll.IsEffectivelyVisible)
                return;

            if (e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
            {
                if (scroll.Extent.Height <= scroll.Viewport.Height)
                    _followHipConsole = true;
                if (_followHipConsole)
                    scroll.ScrollToEnd();
            }
            else if (e.OffsetDelta.Y != 0)
            {
                _followHipConsole = scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y <= 1;
            }
        }

        private void ShowTargetSettings(object? sender, RoutedEventArgs e) =>
            ShowSettings(TargetSettings);

        private void ShowWeaponSettings(object? sender, RoutedEventArgs e) =>
            ShowSettings(WeaponSettings);

        private void ShowGeneral(object? sender, RoutedEventArgs e)
        {
            if (!ShowSettings(GeneralSettings))
                return;
            GeneralContent.IsVisible = true;
            HelpContent.IsVisible = false;
        }

        private void ShowHelp(object? sender, RoutedEventArgs e)
        {
            if (!ShowSettings(GeneralSettings))
                return;
            GeneralContent.IsVisible = false;
            HelpContent.IsVisible = true;
        }

        private void ShowHtmlHelp(object? sender, RoutedEventArgs e)
        {
            string helpPath = Path.Combine(AppContext.BaseDirectory, "Data", "Help", "index.html");
            if (Services.Localization.LocalizationService.Current.SelectedLanguage.Code == "cs")
            {
                string translatedHelp = Path.Combine(AppContext.BaseDirectory, "Data", "Help", "cs", "index.html");
                if (File.Exists(translatedHelp))
                    helpPath = translatedHelp;
            }
            try
            {
                if (!File.Exists(helpPath))
                    throw new FileNotFoundException("The HTML help file is missing.", helpPath);

                using var browser = Process.Start(new ProcessStartInfo(helpPath) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
            {
                if (DataContext is MainWindowViewModel viewModel)
                    viewModel.ConfigurationMessage = $"Could not open HTML help. {ex.Message}";
            }
        }

        private bool ShowSettings(Control view)
        {
            if (view != ShootingSettings &&
                DataContext is MainWindowViewModel { ShootingSettings.IsTabSwitchingEnabled: false })
                return false;

			ShootingSettings.IsVisible = view == ShootingSettings;
            bool showWeaponPreview = view == WeaponSettings;
            if (!showWeaponPreview)
                EndOffsetDrag();
            bool showTargetPreview = view == ShootingSettings || showWeaponPreview;
            PreviewImage.StretchDirection = showTargetPreview ? StretchDirection.Both : StretchDirection.DownOnly;
            SessionElapsed.IsVisible = showTargetPreview;
            SessionStartOverlay.IsVisible = showTargetPreview;
            HitCounter.IsVisible = showTargetPreview;
            RecordedScore.IsVisible = !showWeaponPreview;
            WeaponPreviewScore.IsVisible = showWeaponPreview;
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.IsWeaponPreviewActive = showWeaponPreview;
                viewModel.IsTargetPreviewActive = showTargetPreview;
            }
			CameraSettings.IsVisible = view == CameraSettings;
            DetectionSettings.IsVisible = view == DetectionSettings;
            AppLink.IsVisible = view == AppLink;
            WeaponSettings.IsVisible = view == WeaponSettings;
            
            TargetSettings.IsVisible = view == TargetSettings;
            AudioSettings.IsVisible = view == AudioSettings;
            GeneralSettings.IsVisible = view == GeneralSettings;
            InformationPanel.IsVisible = GeneralSettings.IsVisible;
            AudioPreview.IsVisible = AudioSettings.IsVisible;
            CameraPreview.IsVisible = !GeneralSettings.IsVisible && !AppLink.IsVisible && !AudioSettings.IsVisible;
            UpdateAudioTargetPreview();
            UpdateMinimumWindowSize();
            _zoomPointer = null;
            UpdateWeaponOffsetCursor(null);
            UpdateCalibrationZoom();
            UpdateWeaponOffsetZoom();
            UpdateCalibrationOverlay();
            FitWindowToPreview();
            return true;
        }

        private void InvalidateCalibrationOverlay()
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                CalibrationOverlay.InvalidateVisual();
                UpdateCalibrationZoom();
            }
            else
                Dispatcher.UIThread.Post(InvalidateCalibrationOverlay);
        }

        private void UpdateZoomPointer(object? sender, PointerEventArgs e)
        {
            _zoomPointer = e.GetPosition(PreviewImage);
            UpdateWeaponOffsetCursor(_zoomPointer);
            UpdateCalibrationZoom();
        }

        private void StartOffsetDrag(object? sender, PointerPressedEventArgs e)
        {
            if (_offsetDrag is not null ||
                e.GetCurrentPoint(PreviewImage).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
                DataContext is not MainWindowViewModel vm ||
                GetWeaponDragAnchor(vm, e.GetPosition(PreviewImage)) is not { } anchor)
                return;

            _offsetDrag = (e.Pointer, anchor, vm.WeaponSettings.OffsetX, vm.WeaponSettings.OffsetY);
            CameraPreview.Cursor = HandCursor;
            e.Pointer.Capture(CameraPreview);
            e.Handled = true;
        }

        private Position? GetWeaponDragAnchor(MainWindowViewModel vm, Point pointer)
        {
            if (!WeaponSettings.IsVisible || vm.ShootingSettings.IsSessionComplete ||
                vm.CameraPreview.WeaponPreviewHit is not { } hit ||
                !TryGetTargetPoint(pointer, out var target, out double diameter))
                return null;

            const double hitTolerance = 12;
            double dx = (target.X - hit.X) * diameter;
            double dy = (target.Y - hit.Y) * diameter;
            return dx * dx + dy * dy <= hitTolerance * hitTolerance
                ? vm.CameraSettings.Calibration.MapTargetToCameraPixels(target.X, target.Y)
                : null;
        }

        private void UpdateWeaponOffsetCursor(Point? pointer)
        {
            CameraPreview.Cursor = _offsetDrag is not null ||
                (pointer is { } point && DataContext is MainWindowViewModel vm && GetWeaponDragAnchor(vm, point) is not null)
                ? HandCursor : null;
        }

        private void UpdateOffsetDrag(object? sender, PointerEventArgs e)
        {
            if (_offsetDrag is not { } drag || drag.Pointer != e.Pointer ||
                DataContext is not MainWindowViewModel vm || !TryGetTargetPoint(e.GetPosition(PreviewImage), out var target, out _) ||
                vm.CameraSettings.Calibration.MapTargetToCameraPixels(target.X, target.Y) is not { } cursor)
                return;

            var weapon = vm.WeaponSettings;
            int offsetX = (int)Math.Clamp(Math.Round(drag.OffsetX + cursor.X - drag.Anchor.X),
                weapon.MinimumOffset, weapon.MaximumOffset);
            int offsetY = (int)Math.Clamp(Math.Round(drag.OffsetY + cursor.Y - drag.Anchor.Y),
                weapon.MinimumOffset, weapon.MaximumOffset);
            weapon.SetOffset(offsetX, offsetY);
            e.Handled = true;
        }

        private void EndOffsetDrag()
        {
            var pointer = _offsetDrag?.Pointer;
            _offsetDrag = null;
            pointer?.Capture(null);
            CameraPreview.Cursor = null;
        }

        private bool TryGetTargetPoint(Point cursor, out Point target, out double diameter)
        {
            target = default;
            diameter = 0;
            if (PreviewImage.Source is not Bitmap bitmap)
                return false;

            var bounds = PreviewImage.Bounds.Size;
            var size = Stretch.Uniform.CalculateSize(bounds, bitmap.Size, PreviewImage.StretchDirection);
            int bitmapSide = Math.Min(bitmap.PixelSize.Width, bitmap.PixelSize.Height);
            diameter = TargetPreviewModel.GetPreviewDiameterPixels(bitmapSide) *
                Math.Min(size.Width, size.Height) / bitmapSide;
            if (diameter <= 0)
                return false;

            target = new Point((cursor.X - (bounds.Width - size.Width) / 2) / diameter - TargetPreviewModel.PreviewMargin,
                (cursor.Y - (bounds.Height - size.Height) / 2) / diameter - TargetPreviewModel.PreviewMargin);
            return true;
        }

        private void UpdateCalibrationZoom()
        {
            Bitmap? source = null;
            Point imagePoint = default;
            if (TargetSettings.IsVisible && _zoomPointer is { } pointer &&
                PreviewImage.Source is Bitmap bitmap)
            {
                var bounds = PreviewImage.Bounds;
                var size = Stretch.Uniform.CalculateSize(bounds.Size, bitmap.Size, StretchDirection.DownOnly);
                var imageBounds = new Rect((bounds.Width - size.Width) / 2,
                    (bounds.Height - size.Height) / 2, size.Width, size.Height);
                if (size.Width > 0 && size.Height > 0 && imageBounds.Contains(pointer))
                {
                    source = bitmap;
                    imagePoint = new Point((pointer.X - imageBounds.X) * bitmap.Size.Width / size.Width,
                        (pointer.Y - imageBounds.Y) * bitmap.Size.Height / size.Height);
                }
            }

            TargetSettings.ZoomPreview.Update(source, imagePoint, 2 << Math.Clamp(TargetSettings.ZoomSelector.SelectedIndex, 0, 2),
                source is null ? null : _cameraSettingsViewModel);
        }

        private void UpdateCalibrationOverlay()
        {
            if (!TargetSettings.IsVisible || PreviewImage.Source is not Bitmap bitmap)
            {
                CalibrationOverlay.Update(null, default);
                TargetSettings.ResetCalibrationButton.IsEnabled = false;
                return;
            }

            var bounds = PreviewImage.Bounds;
            var size = Stretch.Uniform.CalculateSize(bounds.Size, bitmap.Size, StretchDirection.DownOnly);
            var imageBounds = new Rect(bounds.X + (bounds.Width - size.Width) / 2,
                bounds.Y + (bounds.Height - size.Height) / 2, size.Width, size.Height);
            CalibrationOverlay.Update(_cameraSettingsViewModel, imageBounds);
            TargetSettings.ResetCalibrationButton.IsEnabled = CalibrationOverlay.IsVisible;
        }

        private void UpdateWeaponOffsetZoom()
        {
            Bitmap? source = null;
            Point center = default;
            if (WeaponSettings.IsVisible && PreviewImage.Source is Bitmap bitmap &&
                DataContext is MainWindowViewModel vm && vm.CameraPreview.WeaponPreviewHit is { } hit)
            {
                source = bitmap;
                int side = Math.Min(bitmap.PixelSize.Width, bitmap.PixelSize.Height);
                double diameter = TargetPreviewModel.GetPreviewDiameterPixels(side);
                center = new Point((hit.X + TargetPreviewModel.PreviewMargin) * diameter * bitmap.Size.Width / bitmap.PixelSize.Width,
                    (hit.Y + TargetPreviewModel.PreviewMargin) * diameter * bitmap.Size.Height / bitmap.PixelSize.Height);
            }
            WeaponSettings.OffsetZoomPreview.Update(source, center,
                2 << Math.Clamp(WeaponSettings.OffsetZoomSelector.SelectedIndex, 0, 2), null);
        }

        private void OnPreviewImageChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == BoundsProperty)
            {
                UpdateWeaponOffsetCursor(_zoomPointer);
                UpdateCalibrationOverlay();
                UpdateSessionStartCountdownSize();
                UpdateCalibrationZoom();
                return;
            }

            if (e.Property != Image.SourceProperty)
                return;

            UpdateWeaponOffsetCursor(_zoomPointer);
            UpdateCalibrationZoom();
            UpdateWeaponOffsetZoom();
            var pixelSize = (PreviewImage.Source as Bitmap)?.PixelSize;
            if (pixelSize == _previewPixelSize)
                return;

            _previewPixelSize = pixelSize;
            UpdateCalibrationOverlay();
            UpdateSessionStartCountdownSize();
            FitWindowToPreview();
        }

        private void UpdateSessionStartCountdownSize()
        {
            var size = PreviewImage.Source is Bitmap bitmap
                ? Stretch.Uniform.CalculateSize(PreviewImage.Bounds.Size, bitmap.Size, PreviewImage.StretchDirection)
                : default;
            double side = Math.Min(size.Width, size.Height);
            SessionStartCountdown.Width = SessionStartCountdown.Height = side > 0 ? side : double.NaN;
        }

        private void FitWindowToPreview()
        {
            UpdateMinimumWindowSize();
            if (!CameraPreview.IsVisible || _previewPixelSize is not { } pixels ||
                WindowState != WindowState.Normal || _stoppingCamera)
                return;

            var imageSize = new Size(pixels.Width / RenderScaling, pixels.Height / RenderScaling);
            double horizontalSpace = PreviewMargin.Left + PreviewMargin.Right + SettingsPanel.Width;
            double verticalMargin = PreviewMargin.Top + PreviewMargin.Bottom;
            var frame = FrameSize ?? ClientSize;
            double frameWidth = Math.Max(0, frame.Width - ClientSize.Width);
            double frameHeight = Math.Max(0, frame.Height - ClientSize.Height);
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            double maxWidth = screen is null ? double.PositiveInfinity
                : Math.Max(1, screen.WorkingArea.Width / DesktopScaling - frameWidth);
            double maxHeight = screen is null ? double.PositiveInfinity
                : Math.Max(1, screen.WorkingArea.Height / DesktopScaling - frameHeight);

            SettingsMenu.Measure(Size.Infinity);
            HitCounter.Measure(Size.Infinity);
            SessionElapsed.Measure(Size.Infinity);
            double verticalSpace = verticalMargin + SettingsMenu.DesiredSize.Height +
                SessionElapsed.DesiredSize.Height + HitCounter.DesiredSize.Height;
            double scale = Math.Clamp(Math.Min(
                (maxWidth - horizontalSpace) / imageSize.Width,
                (maxHeight - verticalSpace) / imageSize.Height), 0, 1);

            double previewWidth = Math.Ceiling(imageSize.Width * scale + horizontalSpace);
            Width = Math.Min(maxWidth, Math.Max(MinWidth, previewWidth));
            Height = Math.Min(maxHeight, Math.Max(MinHeight, Math.Ceiling(imageSize.Height * scale + verticalSpace)));

            if (screen is { } currentScreen)
            {
                var work = currentScreen.WorkingArea;
                int outerWidth = (int)Math.Ceiling((Width + frameWidth) * DesktopScaling);
                int outerHeight = (int)Math.Ceiling((Height + frameHeight) * DesktopScaling);
                var position = new PixelPoint(
                    Math.Clamp(Position.X, work.X, Math.Max(work.X, work.Right - outerWidth)),
                    Math.Clamp(Position.Y, work.Y, Math.Max(work.Y, work.Bottom - outerHeight)));
                if (position != Position)
                    Position = position;
            }
        }

        private async void StopCameraBeforeClosing(object? sender, WindowClosingEventArgs e)
        {
            if (_cameraStopped || DataContext is not MainWindowViewModel viewModel)
                return;

            e.Cancel = true;
            if (_stoppingCamera)
                return;

            _stoppingCamera = true;
            await viewModel.StopCameraAsync();
            _cameraStopped = true;
            Dispatcher.UIThread.Post(Close);
        }
    }
}
