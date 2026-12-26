// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;

namespace OptiscalerClient
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);

            // The shipped JSON configs exist only as embedded Avalonia resources, never as loose
            // files beside the executable. Point the shared BCL-only loader at the compiled assets.
            Helpers.AssetConfigLoader.Instance.UseResourceReader(fileName =>
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(
                    new Uri($"avares://OptiscalerClient/assets/configs/{fileName}"));
                using var reader = new System.IO.StreamReader(stream);
                return reader.ReadToEnd();
            });

            // Composition root: wire the unified logger once, before any window (and therefore
            // any service) is constructed. Services log through this seam.
            Services.AppServices.UseDiagnostics(Services.AppLogger.Shared);

            // Ensure trace and console output go to Terminal
            System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Out));

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                Services.AppLogger.Shared.Error(
                    args.ExceptionObject?.ToString() ?? "Unknown unhandled exception", "Crash");
            };

            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                args.SetObserved();
                Services.AppLogger.Shared.Error(
                    args.Exception?.ToString() ?? "Unobserved task exception", "Crash");
            };
        }

        public override void OnFrameworkInitializationCompleted()
        {
            // App-wide: touch taps open tooltips ("?" help icons), which otherwise need a hover.
            Helpers.TouchToolTipHelper.Register();

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                // Before the window maps, so the shell can match it to its .desktop entry (app icon).
                if (OperatingSystem.IsLinux())
                    new Services.LinuxDesktopIntegrationService().EnsureRegistered();

                desktop.MainWindow = new Views.MainWindow();
            }

            base.OnFrameworkInitializationCompleted();
        }

        public static string AppVersion { get; } =
            Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0";

        public static string CurrentLanguage = "en";

        public static bool ChangeLanguage(string langCode)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(langCode)) return false;
                var uri = new Uri($"avares://OptiscalerClient/Languages/Strings.{langCode}.axaml");
                var include = new ResourceInclude(new Uri("avares://OptiscalerClient/App.axaml"))
                {
                    Source = uri
                };

                var dictionaries = Application.Current?.Resources.MergedDictionaries;
                if (dictionaries != null)
                {
                    // Replace only the existing Strings.*.axaml dictionary, wherever it sits,
                    // instead of assuming index 0 (which breaks if another dictionary is added).
                    var oldDict = dictionaries.OfType<ResourceInclude>().FirstOrDefault(d =>
                        d.Source != null &&
                        d.Source.AbsolutePath.Contains("/Languages/Strings.", StringComparison.OrdinalIgnoreCase));
                    if (oldDict != null)
                    {
                        var index = dictionaries.IndexOf(oldDict);
                        dictionaries.RemoveAt(index);
                        dictionaries.Insert(index, include);
                    }
                    else
                    {
                        dictionaries.Insert(0, include);
                    }
                }
                CurrentLanguage = langCode;
                return true;
            }
            catch (Exception ex)
            {
                Services.AppLogger.Shared.Warn($"Failed to change language to '{langCode}': {ex.Message}", "App");
                return false;
            }
        }
    }
}
