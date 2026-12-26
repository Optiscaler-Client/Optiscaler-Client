// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
                     "BoolToVisibilityConverter",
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
