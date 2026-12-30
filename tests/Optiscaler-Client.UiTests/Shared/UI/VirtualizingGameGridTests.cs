using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using OptiscalerClient.Views.Controls;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class VirtualizingGameGridTests
{
    [AvaloniaFact]
    public void LargeLibrary_OnlyCreatesVisibleCards_AndCanScrollToAnyOther()
    {
        var list = new ListBox
        {
            ItemsSource = Enumerable.Range(0, 500).ToArray(),
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingGameGrid()),
            ItemTemplate = new FuncDataTemplate<int>((_, _) => new Border { Width = 205, Height = 330 })
        };
        ScrollViewer.SetVerticalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        var scroll = new ScrollViewer { Content = list };
        var window = new Window { Width = 850, Height = 500, Content = scroll };
        try
        {
            window.Show();
            Settle(window);
            list.ContainerFromIndex(0).Should().NotBeNull();
            list.ContainerFromIndex(400).Should().BeNull();
            CardCount(list).Should().BeInRange(1, 40);

            list.ScrollIntoView(400);
            Settle(window);
            list.ContainerFromIndex(400).Should().NotBeNull();
            scroll.Offset.Y.Should().BeGreaterThan(0);
            CardCount(list).Should().BeInRange(1, 40);

            // Back at the top the first cards must exist again and the last ones must be gone.
            scroll.Offset = default;
            Settle(window);
            list.ContainerFromIndex(0).Should().NotBeNull();
            list.ContainerFromIndex(400).Should().BeNull();
        }
        finally { window.Close(); }
    }

    /// <summary>Drag and drop measures every card, so organize mode must create them all.</summary>
    [AvaloniaFact]
    public void OrganizeMode_CreatesEveryCard_AndLeavingItVirtualizesAgain()
    {
        var window = new MainWindow(new FakeGpuDetectionService());
        try
        {
            window.Show();
            Settle(window);
            var games = (List<Game>)typeof(MainWindow)
                .GetField("_allGames", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            games.Clear();
            games.AddRange(Enumerable.Range(0, 120).Select(i => new Game { Name = $"Game {i}" }));
            var list = window.FindControl<ListBox>("LstGamesGrid")!;
            window.BtnViewGrid_Click(window, new());

            window.BtnEditMode_Click(null, new());
            Settle(window);
            list.ItemsPanelRoot.Should().BeOfType<WrapPanel>();
            CardCount(list).Should().Be(120);

            window.BtnEditModeDone_Click(null, new());
            Settle(window);
            list.ItemsPanelRoot.Should().BeOfType<VirtualizingGameGrid>();
            CardCount(list).Should().BeInRange(1, 60);
        }
        finally { window.Close(); }
    }

    private static void Settle(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    private static int CardCount(ListBox list) => list.GetVisualDescendants().OfType<ListBoxItem>().Count();
}
