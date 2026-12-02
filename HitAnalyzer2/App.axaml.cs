using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using HitAnalyzer2.Services.Detection;
using HitAnalyzer2.Repository;
using HitAnalyzer2.Services.Recording;
using HitAnalyzer2.Services.Shooting;
using HitAnalyzer2.Services.Target;
using HitAnalyzer2.ViewModels;
using HitAnalyzer2.Views;
using System;
using System.IO;

namespace HitAnalyzer2
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
            Services.Theming.ThemeService.Initialize(this);
            Services.Rendering.PreviewPalette.Initialize(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var weaponsDirectory = Path.Combine(AppContext.BaseDirectory, "Data", "Weapons");
                var weaponProfiles = new WeaponFileRepository(weaponsDirectory);
                var settings = new SettingsService(GetSettingsPath(AppContext.BaseDirectory), weaponProfiles);
                Services.Localization.LocalizationService.Current.Initialize(settings);
                ApplyTheme(settings.Current.Theme);
                var detection = settings.Current.Detection;
                ILaserDetector CreateDetector(DetectionMethod method, int sensitivity)
                {
                    int threshold = BrightPixelFilter.ThresholdFromSensitivity(sensitivity);
                    return method == DetectionMethod.Simple
                        ? new LaserDetectorSimple(threshold)
                        : new LaserDetectorBlob(threshold, detection.MinimumHitAreaPixels ?? 1);
                }

                var aimPositionHandler = new AimPositionHandler(settings.Current.Shooting);
                var weaponHandler = new WeaponHandler(settings.InitialWeapon);
                var cameraCalibration = new TargetCalibrationService(settings.Current.Target.Calibration);
                var targetFiles = new TargetFileRepository(Path.Combine(AppContext.BaseDirectory, "Data", "Targets"));
                var targetSettings = new TargetSettingsViewModel(targetFiles, cameraCalibration,
                    settings.Current.Target.SelectedTargetFileName, settings.Current.Target);
                var recording = new RecordingService(cameraCalibration);
                var shootingSession = new ShootingSessionService(
                    CreateDetector(detection.Method, detection.DetectionSensitivity), aimPositionHandler, weaponHandler,
                    settings.Current.Shooting, detection, cameraCalibration, recording, Program.StartedAt);
                var detectionSettings = new DetectionSettingsViewModel(settings,
                    (method, sensitivity) => shootingSession.SetLaserDetector(CreateDetector(method, sensitivity)));
                var weaponSettings = new WeaponSettingsViewModel(settings, shootingSession, weaponHandler, weaponProfiles,
                    cameraCalibration);
                var viewModel = new MainWindowViewModel(settings, detectionSettings, weaponSettings,
                    targetSettings, shootingSession, cameraCalibration, recording);
                var mainWindow = new MainWindow
                {
                    DataContext = viewModel,
                };
                _ = new ExternalTriggerHandler(mainWindow, viewModel.AppLink.SimulateTrigger);
                mainWindow.Opened += (_, _) =>
                    viewModel.AppLink.ConfigureListener(settings.Current.AppLink ?? new AppLinkSettings());
                mainWindow.Closed += (_, _) => viewModel.AppLink.StopListening();
                desktop.MainWindow = mainWindow;
            }

            base.OnFrameworkInitializationCompleted();
        }

        internal static event Action? ThemeChanged;

        internal static void ApplyTheme(string theme)
        {
            if (Current is { } application)
            {
                var variant = Services.Theming.ThemeService.Initialize(application, theme);
                Services.Rendering.PreviewPalette.Initialize(application,
                    variant == ThemeVariant.Default ? application.ActualThemeVariant : variant);
                application.RequestedThemeVariant = variant;
                ThemeChanged?.Invoke();
            }
        }

        private static string GetSettingsPath(string baseDirectory)
        {
            for (DirectoryInfo? directory = new(baseDirectory); directory is not null; directory = directory.Parent)
            {
                // The publish profiles put their output under bin/.../publish.
                if (directory.Name.Equals("publish", StringComparison.OrdinalIgnoreCase))
                    break;

                if (File.Exists(Path.Combine(directory.FullName, "HitAnalyzer2.csproj")))
                    return Path.Combine(directory.FullName, "settings.json");
            }

            return Path.Combine(baseDirectory, "settings.json");
        }
    }
}
