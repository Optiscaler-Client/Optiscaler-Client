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

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAssertions;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class ThemeAndAccessibilityTests
{
    [AvaloniaFact]
    public void SharedConverters_AreRegisteredInApplicationResources()
    {
        var app = Application.Current;
        app.Should().NotBeNull();
        var application = app!;

        foreach (var key in new[]
                 {
                     "NullToVisibilityConverter",
                     "BoolToVisibilityConverter",
                     "InverseBoolToVisibilityConverter",
                     "BitmapValueConverter",
                     "MultiplyConverter",
                 })
        {
            application.TryFindResource(key, out var resource).Should().BeTrue($"converter '{key}' must be shared from App.axaml");
            resource.Should().BeAssignableTo<IValueConverter>();
        }

        application.TryFindResource("BoolToVisibilityConverter", out var boolRes).Should().BeTrue();
        var boolConverter = (IValueConverter)boolRes!;
        boolConverter.Convert(true, typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(true);
        boolConverter.Convert(false, typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(false);

        application.TryFindResource("InverseBoolToVisibilityConverter", out var inverseRes).Should().BeTrue();
        var inverseConverter = (IValueConverter)inverseRes!;
        inverseConverter.Convert(true, typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(false);
        inverseConverter.Convert(false, typeof(bool), null, CultureInfo.InvariantCulture).Should().Be(true);
    }

    [AvaloniaFact]
    public void SharedCardStyle_AppliesInteractiveOptionBehaviour()
    {
        using var isolated = new IsolatedComponentService();
        var window = new ProxySettingsWindow(null!, isolated.Service);
        window.Show();
        try
        {
            var card = window.GetLogicalDescendants()
                .OfType<Border>()
                .FirstOrDefault(b => b.Classes.Contains("CardOption"));

            card.Should().NotBeNull("ProxySettingsWindow uses the shared InteractiveOption/CardOption classes");
            card!.Classes.Should().Contain("InteractiveOption");
            card.Focusable.Should().BeTrue("Border.InteractiveOption from Views/Styles/Cards.axaml makes rows gamepad-focusable");

            var expectedBrush = window.FindResource("BrBgCard") as IBrush;
            expectedBrush.Should().NotBeNull();
            card.Background.Should().BeSameAs(expectedBrush);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void IconOnlyButtons_ExposeAutomationNameAndTooltip()
    {
        var window = new MainWindow(new FakeGpuDetectionService());
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();

            var minimize = window.FindControl<Button>("BtnWindowMinimize");
            var maximize = window.FindControl<Button>("BtnWindowMaximize");
            var close = window.FindControl<Button>("BtnWindowClose");

            foreach (var button in new[] { minimize, maximize, close })
            {
                button.Should().NotBeNull();
                var control = button!;
                AutomationProperties.GetName(control).Should().NotBeNullOrWhiteSpace();
                ToolTip.GetTip(control).Should().NotBeNull();
            }

            // Shared Button.WindowBtn style moved to Views/Styles/Buttons.axaml must still apply.
            minimize!.Width.Should().Be(40);
            minimize.Height.Should().Be(30);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ConfirmDialog_CopyButton_HasAccessibleName()
    {
        var dialog = new ConfirmDialog(null, "Title", "Message", copyableText: "copy me");
        dialog.Show();
        try
        {
            var copy = dialog.FindControl<Button>("BtnCopy");
            copy.Should().NotBeNull();
            AutomationProperties.GetName(copy!).Should().NotBeNullOrWhiteSpace();
            ToolTip.GetTip(copy!).Should().NotBeNull();
        }
        finally
        {
            dialog.Close();
        }
    }
}
